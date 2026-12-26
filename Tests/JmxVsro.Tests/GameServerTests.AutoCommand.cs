using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice c step 2b: the automatic commands of 0x7074 (CGCharAutoCommandActor) and the
// navigator (CGCharAutoNavigator) that walks the player with 0x7021 commands of its own source.
internal static partial class GameServerTests
{
    private const int AutoSkillID = 9101;

    public static void SkillAutoCommands()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        services.RefData.AddSkill(new RefSkill { ID = AutoSkillID, BasicCode = "SKILL_TEST_AUTO", BasicActivity = 1, ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        TradePlayer who = TradeEnter(game, services, 1, "Auto", 100f, 0);
        TradePlayer bob = TradeEnter(game, services, 2, "Traced", 400f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        Check(pc.Skills.Load([new InstanceSkill { SkillID = AutoSkillID }], [], services.RefData, game.SkillLevels, 0, 1), "learned skill");
        pc.Record.HP = 500;
        pc.Record.MP = 500;
        pc.Params.Set(141, GameServer.Objects.Params.ParamCategory.Base, 0, 100f);
        pc.Params.Set(GameServer.Objects.Params.ParamID.MaxHP, GameServer.Objects.Params.ParamCategory.Base, 0, 800f);
        pc.Params.Set(GameServer.Objects.Params.ParamID.MaxMP, GameServer.Objects.Params.ParamCategory.Base, 0, 800f);
        pc.Params.Update();
        TradeBlocks(blocks);
        TradeClient(who);
        TradeClient(bob);

        byte[] LastResult()
        {
            var answers = TradeClient(who).Where(m => m.Opcode == AutoCommandActor.MsgResult).ToList();
            Check(answers.Count != 0, "an answer 0xB074");
            return answers[^1].Payload;
        }

        // A cancel with nothing queued: {2, 0}.
        TradeSend(game, who, AutoCommandActor.MsgRequest, [2]);
        Check(LastResult().SequenceEqual(new byte[] { 2, 0 }), "cancel of nothing");

        // An instant skill (activity 1) runs at once: the 0x7070 cast goes to the player's own command
        // source, the answer is {1, 0} (nothing queued).
        TradeSend(game, who, AutoCommandActor.MsgRequest, Concat([1, 4], Bytes((uint)AutoSkillID), [0]));
        Check(LastResult().SequenceEqual(new byte[] { 1, 0 }), "the instant skill is accepted");
        Check(pc.AutoCommands.Commands.Count == 0, "nothing queued");
        bool bCastQueued = who.Source.Count == 1 && who.Source.TryPop(out Msg? cast) && cast.Opcode == 0x7070;
        bool bCastDone = who.Source.Count == 0 && TradeBlocks(blocks).Any(m => m.Opcode == SkillEngine.MsgCast);
        Check(bCastQueued || bCastDone, "the cast went through the command source");
        TradeBlocks(blocks);
        TradeClient(who);

        // A trace of a player 300 away: queued {1, 1}; the update approaches (the navigator follows
        // the target, the target learns its chaser) and the navigator pushes a 0x7021 move by
        // destination and the run 0x704F {3} to the player's command source.
        byte[] trace = Concat([1, 3, 1], Id(bob.Pc));
        TradeSend(game, who, AutoCommandActor.MsgRequest, trace);
        Check(LastResult().SequenceEqual(new byte[] { 1, 1 }), "the trace is queued");
        Check(pc.AutoCommands.Commands.Single() is { Type: AutoCommandType.Trace, State: AutoCommandState.New }, "a new trace");
        dwNow += 50;
        pc.AutoCommands.Update(game, out ushort wError);
        Check(wError == 0 && pc.AutoCommands.Commands.Single().State == AutoCommandState.Approach, "approaching");
        Check(pc.Navigator.TargetID == bob.Pc.GameID && bob.Pc.Navigator.ChaserID == pc.GameID, "the navigator follows");
        Check(pc.Navigator.MinRange >= 50 && pc.Navigator.MaxRange >= 80, "the trace ranges");
        pc.Navigator.Update(game);
        List<Msg> pushed = [];
        while (who.Source.TryPop(out Msg? m))
            pushed.Add(m);
        Check(pushed.Count >= 1 && pushed[0].Opcode == 0x7021 && pushed[0].Data[Msg.HeaderSize] == 1, "a move by destination");
        Check(pushed.Count == 1 || pushed[1].Opcode == 0x704F && pushed[1].Data[Msg.HeaderSize] == 3, "the run");
        pc.Navigator.Update(game);
        Check(who.Source.Count == 0, "the navigator waits 100 ms");

        // A cancel of the only command: the trace ends, the navigator lets go.
        TradeSend(game, who, AutoCommandActor.MsgRequest, [2]);
        Check(LastResult().SequenceEqual(new byte[] { 2, 0 }), "the cancel");
        Check(pc.AutoCommands.Commands.Count == 0 && pc.Navigator.TargetID == 0 && bob.Pc.Navigator.ChaserID == 0, "all stopped");

        // StopActions stops the commands and the navigator too.
        TradeSend(game, who, AutoCommandActor.MsgRequest, trace);
        dwNow += 50;
        pc.AutoCommands.Update(game, out _);
        Check(pc.Navigator.TargetID == bob.Pc.GameID, "following before the stop");
        pc.StopActions(game.SkillEngine);
        Check(pc.AutoCommands.Commands.Count == 0 && pc.Navigator.TargetID == 0, "StopActions");
        while (who.Source.TryPop(out _))
        {
        }
        TradeClient(who);

        // Sitting down (0x704F {4}) ends the commands.
        TradeSend(game, who, AutoCommandActor.MsgRequest, trace);
        Check(pc.AutoCommands.Commands.Count == 1, "traced again");
        TradeSend(game, who, 0x704F, [4]);
        Check(pc.AutoCommands.Commands.Count == 0, "sitting ends the trace");
        TradeClient(who);

        // The motion filter refuses 0x7074 while the player sits down: {3, 0, 0x4004}, nothing queued.
        TradeSend(game, who, AutoCommandActor.MsgRequest, trace);
        Check(LastResult().SequenceEqual(Concat([3, 0], Bytes((ushort)0x4004))) && pc.AutoCommands.Commands.Count == 0, "refused while sitting");
        dwNow += 2000;
        pc.UpdateStateChanges(dwNow);
        pc.ChangeMotion(4);
        dwNow += 2000;
        pc.UpdateStateChanges(dwNow);
        Check(pc.MotionState == 0, "standing again");
        TradeClient(who);

        // An unknown skill: {3, 0, 0x4004}; the target block left unread cuts the player off (the
        // suspect message of OnAutoCommandRequest, Disconnect(4)).
        TradeSend(game, who, AutoCommandActor.MsgRequest, Concat([1, 4], Bytes(4242u), [0]));
        Check(LastResult().SequenceEqual(Concat([3, 0], Bytes((ushort)0x4004))), "unknown skill refused");
        Check(pc.LifeState == 3, "the leftover data cuts the player off");
    }
}
