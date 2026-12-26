using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice c step 2a: the target block, the action IDs and the cast of the skill engine
// (0x7070, CGCharSkillBlock::OnRequest / PreEngage, the handlers of kind 0).
internal static partial class GameServerTests
{
    public static void SkillTargetsAndIds()
    {
        // sub_5AA480: the skill, the flag, the target (flag 1) and the place (flag 2).
        Msg msg = new(0x7070);
        msg.WriteUInt32(1234).WriteByte(3).WriteUInt32(77).WriteUInt16(25000).WriteInt32(10).WriteInt32(-2).WriteInt32(30);
        msg.ReadPos = Msg.HeaderSize;
        SkillTargetBlock block = new();
        block.Read(msg, false);
        Check(block.SkillID == 1234 && block.Flag == 3 && block.TargetID == 77 && block.MainTargetID == 77, "skill, flag, target");
        Check(block.Targets.Single() is { GameID: 77, By04: 0, By05: 100 }, "the target entry");
        Check(block.Positions.Single() is { RegionID: 25000, X: 10, Y: -2, Z: 30 }, "the place");
        Msg written = new(0x7070);
        block.Write(written);
        Check(written.Data.AsSpan(Msg.HeaderSize, written.WritePos - Msg.HeaderSize).SequenceEqual(msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize)), "the block writes back");

        SkillTargetBlock init = new();
        init.Init(9, 55, SkillTargetFlags.Target);
        Check(init.SkillID == 9 && init.TargetID == 0 && init.MainTargetID == 0 && init.Targets.Single().GameID == 55, "Init: the target entry only");

        // g_SkillActionIDPool: IDs from 1, a returned ID is used again.
        SkillActionIdPool ids = new();
        uint a = ids.Pop(), b = ids.Pop();
        Check(a != 0 && b != 0 && a != b, "two IDs");
        int nFree = ids.FreeCount;
        ids.Push(a);
        Check(ids.FreeCount == nFree + 1, "an ID goes back");
        Check(SkillActionIdPool.CreateInitialized().FreeCount >= 50000, "the initialised pool");
    }

    private const int CastSkillID = 9001, CastTimedSkillID = 9002, CastWeaponSkillID = 9003, CastCostlySkillID = 9004;

    public static void SkillCastRequest()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        services.RefData.AddSkill(new RefSkill { ID = CastSkillID, BasicCode = "SKILL_TEST_CAST", BasicActivity = 1, ConsumeMP = 10, ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        services.RefData.AddSkill(new RefSkill { ID = CastTimedSkillID, BasicCode = "SKILL_TEST_TIMED", BasicActivity = 1, ActionCastingTime = 500, ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        services.RefData.AddSkill(new RefSkill { ID = CastWeaponSkillID, BasicCode = "SKILL_TEST_SWORD", BasicActivity = 1, ReqCastWeapon1 = 2, ReqCastWeapon2 = 0xFF });
        services.RefData.AddSkill(new RefSkill { ID = CastCostlySkillID, BasicCode = "SKILL_TEST_COSTLY", BasicActivity = 1, ConsumeMP = 30000, ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        TradePlayer who = TradeEnter(game, services, 1, "Caster", 100f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        List<InstanceSkill> learned = [.. new[] { CastSkillID, CastTimedSkillID, CastWeaponSkillID, CastCostlySkillID }.Select(id => new InstanceSkill { SkillID = id })];
        Check(pc.Skills.Load(learned, [], services.RefData, game.SkillLevels, 0, 1), "learned skills");
        pc.Record.HP = 500;
        pc.Record.MP = 500;
        pc.Params.Set(141, GameServer.Objects.Params.ParamCategory.Base, 0, 100f);
        pc.Params.Set(GameServer.Objects.Params.ParamID.MaxHP, GameServer.Objects.Params.ParamCategory.Base, 0, 800f);
        pc.Params.Set(GameServer.Objects.Params.ParamID.MaxMP, GameServer.Objects.Params.ParamCategory.Base, 0, 800f);
        pc.Params.Update();
        TradeBlocks(blocks);
        TradeClient(who);

        static byte[] Request(int nSkillID) => Concat(Bytes((uint)nSkillID), [0]);

        // An unknown skill: 0xB070 {2, 0x3003} to the player.
        TradeSend(game, who, 0x7070, Request(4242));
        Check(Only(TradeClient(who), SkillEngine.MsgCast, "unknown").SequenceEqual(Concat([2], Bytes((ushort)0x3003))), "0x3003");

        // The weapon of the row (a sword without one): 0x300D.
        TradeSend(game, who, 0x7070, Request(CastWeaponSkillID));
        Check(Only(TradeClient(who), SkillEngine.MsgCast, "weapon").SequenceEqual(Concat([2], Bytes((ushort)0x300D))), "0x300D");

        // Not enough MP: 0x3004.
        TradeSend(game, who, 0x7070, Request(CastCostlySkillID));
        Check(Only(TradeClient(who), SkillEngine.MsgCast, "MP").SequenceEqual(Concat([2], Bytes((ushort)0x3004))), "0x3004");
        Check(TradeBlocks(blocks).Count == 0, "nothing to the region for a refused cast");

        // A cast without casting time: 0xB070 {1, 0x3002, skill, caster, action, 0, 0} to the region,
        // the MP spent (parameter 141), the action gone, the next action ID different.
        uint dwRate = (uint)pc.GetParam(141);
        TradeSend(game, who, 0x7070, Request(CastSkillID));
        var region = TradeBlocks(blocks).Where(m => m.Opcode == SkillEngine.MsgCast).ToList();
        Check(region.Count == 1, "one cast start");
        byte[] cast = region[0].Payload;
        Check(cast.Length == 1 + 2 + 4 + 4 + 4 + 4 + 1 && cast[0] == 1 && BitConverter.ToUInt16(cast, 1) == 0x3002
              && BitConverter.ToUInt32(cast, 3) == CastSkillID && BitConverter.ToUInt32(cast, 7) == pc.GameID
              && BitConverter.ToUInt32(cast, 15) == 0 && cast[19] == 0, "the cast start");
        uint dwAction = BitConverter.ToUInt32(cast, 11);
        Check(dwAction != 0, "an action ID");
        Check(pc.CurMP == 500 - (int)(dwRate / 100.0 * 10), "the MP cost");
        Check(pc.SkillBlock.Actions.Count == 0 && pc.SkillBlock.Casting == null, "the instant cast is done");
        Check(pc.State13 == 0, "state byte 13 cleared");

        // A cast with casting time stays as the cast until the time is over; then 0xB071 {1, action,
        // main target 0, flags 0} and the action leaves the block.
        TradeSend(game, who, 0x7070, Request(CastTimedSkillID));
        cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "timed");
        uint dwTimed = BitConverter.ToUInt32(cast, 11);
        Check(dwTimed != dwAction, "a new action ID");
        Check(pc.SkillBlock.Casting != null && pc.SkillBlock.Actions.Count == 1 && pc.IsCasting, "casting");
        dwNow += 400;
        game.SkillEngine.Update(pc);
        Check(pc.SkillBlock.Casting != null && TradeBlocks(blocks).Count == 0, "still casting");
        dwNow += 200;
        game.SkillEngine.Update(pc);
        byte[] result = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgActionResult, "result");
        Check(result.SequenceEqual(Concat([1], Bytes(dwTimed), Bytes(0u), [0])), "the result of the cast");
        Check(pc.SkillBlock.Casting == null && pc.SkillBlock.Actions.Count == 0, "the cast is done");

        // A stop of a cast: 0xB071 {2, 0, action} and 0xB072 is not sent (event 6 gives 2).
        TradeSend(game, who, 0x7070, Request(CastTimedSkillID));
        cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "timed 2");
        uint dwStopped = BitConverter.ToUInt32(cast, 11);
        game.SkillEngine.Stop(pc, false);
        var stop = TradeBlocks(blocks);
        Check(stop.Count == 1 && stop[0].Opcode == SkillEngine.MsgActionResult
              && stop[0].Payload.SequenceEqual(Concat([2], Bytes((ushort)0), Bytes(dwStopped))), "the cancel");
        Check(pc.SkillBlock.Actions.Count == 0 && pc.SkillBlock.Casting == null, "nothing left");
    }

    public static void SkillChecks()
    {
        // Skill_IsValidTarget and RefSkill::IsOverlappedBy without a game.
        SkillData overlap29 = new(new RefSkill { ID = 1, ActionOverlap = 29 });
        SkillData overlap35 = new(new RefSkill { ID = 2, ActionOverlap = 35 });
        SkillData none = new(new RefSkill { ID = 3, ActionOverlap = 7 });
        Check(SkillEngine.IsOverlappedBy(overlap29, overlap29) && SkillEngine.IsOverlappedBy(overlap29, overlap35)
              && SkillEngine.IsOverlappedBy(overlap35, overlap35) && !SkillEngine.IsOverlappedBy(overlap35, overlap29)
              && !SkillEngine.IsOverlappedBy(none, overlap29) && !SkillEngine.IsOverlappedBy(overlap29, null), "overlaps 29 / 35");

        // GetCastDelay: the reuse delay, or (cast + action) * parameter 140 / 100 for activity 2.
        SkillData kind0 = new(SkillWithParams(5, 0));
        Check(SkillEngine.KindOf(kind0) == 0 && SkillEngine.KindOf(new SkillData(SkillWithParams(6, 4))) == 4, "the action kind");
    }
}
