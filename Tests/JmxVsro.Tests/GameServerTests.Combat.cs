using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items.Consumables;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The Phase 1 .. 4 leftovers of the combat group: the stat points 0x7050 / 0x7051, the berserk
// 0x70A7, the skill learning 0x70A1 and the masteries 0x70A2 (the skill-manage job), and the
// potions (UsePotion, the cooldown flags, the recovery over time).
internal static partial class GameServerTests
{
    private const int CombatPotionRef = 7201, CombatHwanRef = 7202;
    private const int CombatMasteryID = 257, CombatSkill1 = 9201, CombatSkill2 = 9202, CombatGroup = 920;

    private static Msg CombatRequest(ushort wOpcode, Action<Msg>? write = null)
    {
        Msg msg = new(wOpcode, true);
        write?.Invoke(msg);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    public static void CombatLeftovers()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem potion = UseRef(CombatPotionRef, "ITEM_ETC_HP_PERCENT_TEST", 1, 1, 0, (0, ""), (50, ""));
        RefObjItem hwan = UseRef(CombatHwanRef, "ITEM_ETC_HWAN_TEST", 1, 8);
        var (game, services, db, player, source, client, _) = StorageFixture(
            920, "Fighter", [(301, CombatPotionRef, 5, 13), (302, CombatHwanRef, 2, 14)], potion, hwan);

        List<(ushort Opcode, byte[] Payload)> Answers()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }
        byte[] Answer(Msg request, ushort wAck)
        {
            source.Push(request);
            game.PumpCommands(player);
            var all = Answers();
            var answers = all.Where(a => a.Opcode == wAck).ToList();
            Check(answers.Count == 1, $"one 0x{wAck:X4}: " + string.Join(",", all.Select(a => a.Opcode.ToString("X4")))
                                      + " | " + string.Join(" | ", diag.Logs.TakeLast(5)) + " | " + string.Join(" | ", diag.Asserts));
            return answers.Count == 1 ? answers[0].Payload : [];
        }

        // The stat points: one point into the strength ({1}, log 24), none left: {2, 0x7406}.
        player.Record.RemainStatPoint = 1;
        short sStrength = player.Record.Strength;
        Check(Answer(CombatRequest(0x7050), CombatCommands.MsgStrPointAck).SequenceEqual(Bytes((byte)1))
              && player.Record.Strength == sStrength + 1 && player.Record.RemainStatPoint == 0, "strength point: {1}");
        Check(Answer(CombatRequest(0x7051), CombatCommands.MsgIntPointAck).SequenceEqual(Bytes((byte)2, CombatCommands.StatPointErrorNoneLeft)),
              "intellect point without points: {2, 0x7406}");

        // The Hwan potion fills the gauge; the berserk then takes it (body mode 1), and a second
        // berserk in body mode 1 is refused with 3.
        byte[] Use(byte bySlot, ushort wTypeID)
        {
            Msg msg = UseRequest(bySlot, wTypeID);
            return Answer(msg, UseItemCommands.MsgUseItemAck);
        }
        player.Record.RemainHwanCount = 0;
        Check(Use(14, hwan.TypeID)[0] == 1 && player.Record.RemainHwanCount == PlayerCharacter.HwanCountMax, "Hwan potion: gauge 5");
        Check(Answer(CombatRequest(0x70A7, m => m.WriteByte(0)), CombatCommands.MsgBerserkAck).SequenceEqual(Bytes((byte)2, (ushort)3)),
              "berserk kind 0: 3");
        Check(Answer(CombatRequest(0x70A7, m => m.WriteByte(2)), CombatCommands.MsgBerserkAck).SequenceEqual(Bytes((byte)2, (ushort)3))
              && player.BodyMode == 0 && player.Record.RemainHwanCount == PlayerCharacter.HwanCountMax, "berserk kind 2: 3, nothing taken");
        player.Params.Set(CombatCommands.ParamBerserkTime, ParamCategory.Base, 0, 30f);
        source.Push(CombatRequest(0x70A7, m => m.WriteByte(1)));
        game.PumpCommands(player);
        Check(player.BodyMode == 1 && player.Record.RemainHwanCount == 0, "berserk: body mode 1, the gauge taken");
        Answers();
        player.Record.RemainHwanCount = PlayerCharacter.HwanCountMax;
        Check(Answer(CombatRequest(0x70A7, m => m.WriteByte(1)), CombatCommands.MsgBerserkAck).SequenceEqual(Bytes((byte)2, (ushort)3)),
              "berserk in body mode 1: 3");

        // The HP potion of 50 %: used at once, then the cooldown refuses the next (0x185B) until
        // the state change clears it.
        player.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 100000);
        player.Params.Set(ParamID.MaxMP, ParamCategory.Base, 0, 100000);
        byte[] used = Use(13, potion.TypeID);
        Check(used.Length > 0 && used[0] == 1 && player.Inventory[13]?.StockCount == 4, "HP potion: used " + Convert.ToHexString(used));
        Check(Use(13, potion.TypeID).SequenceEqual(Bytes((byte)2, (ushort)0x185B)), "HP potion: cooldown 0x185B");
        Check(!player.CheckItemCooldown(player.Inventory[13]!, out int nCoolID) && nCoolID == 1, "the cooldown bit 1");
        player.UpdateStateChanges(1000);
        player.UpdateStateChanges(1000 + 5000);
        Check(player.CheckItemCooldown(player.Inventory[13]!, out _), "the cooldown cleared after 4.1 s");

        // The potion recovery over time: a fifth at once, then four ticks of it; an amount at
        // once keeps the queue that does not overflow.
        player.Potions.Clear();
        player.SetCurHP(100);
        player.SetCurMP(100);
        player.Potions.Add(player, true, 500, 0);
        Check(player.CurHP == 200 && player.Potions.IsActive, "over time: a fifth at once (" + player.CurHP + ", max " + player.MaxHP + ")");
        for (int i = 0; i < 4; ++i)
            player.Potions.Tick(player);
        Check(player.CurHP == 600 && !player.Potions.IsActive, "four ticks of 100: 600, the queue empty (" + player.CurHP + ")");
        player.Potions.Add(player, true, 500, 0);
        player.Potions.Add(player, false, 0, 50);
        Check(player.CurMP == 150 && player.Potions.IsActive, "at once: MP 150, the HP queue stays");
        player.Potions.Clear();
        Check(!player.Potions.IsActive, "cleared");

        // The skill learning: a level 1 skill of the mastery, then its level 2 replaces it; the
        // skill-manage job answers 0xB0A1 {1, skill}.
        services.RefData.AddSkillMastery(new RefSkillMastery { ID = CombatMasteryID });
        services.RefData.AddSkill(new RefSkill { ID = CombatSkill1, BasicCode = "SKILL_TEST_LEARN_1", GroupID = CombatGroup, BasicLevel = 1, BasicActivity = 1,
                                                 ReqLearnSP = 10, ReqCommonMastery1 = CombatMasteryID, ReqCommonMasteryLevel1 = 1, ReqLearnRace = 3 });
        services.RefData.AddSkill(new RefSkill { ID = CombatSkill2, BasicCode = "SKILL_TEST_LEARN_2", GroupID = CombatGroup, BasicLevel = 2, BasicActivity = 1,
                                                 ReqLearnSP = 20, ReqCommonMastery1 = CombatMasteryID, ReqCommonMasteryLevel1 = 1, ReqLearnRace = 3 });
        game.ResetSkillLevelsForTests();
        game.IndexObject(player);
        Check(player.Skills.Load([], [new InstanceSkillMastery { MasteryID = CombatMasteryID, Level = 1 }], services.RefData,
                                 game.SkillLevels, 0, player.Record.CharID), "the mastery");
        game.SkillEngine.SkillJobPoster = job =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };
        player.Record.RemainSkillPoint = 100;
        db.Statements.Clear();
        Check(Answer(CombatRequest(0x70A1, m => m.WriteUInt32(CombatSkill1)), SkillEngine.MsgLearnSkillAck).SequenceEqual(Bytes((byte)1, (uint)CombatSkill1))
              && player.Record.RemainSkillPoint == 90 && player.Skills.FindLearned(CombatSkill1) != null, "learn level 1: {1, skill}, 10 SP");
        Check(db.Statements.Contains($"EXEC exec _skill_manage 0, {player.Record.CharID}, 0, {CombatSkill1}"), "the skill-manage statement: " + string.Join(" | ", db.Statements));
        Check(Answer(CombatRequest(0x70A1, m => m.WriteUInt32(CombatSkill2)), SkillEngine.MsgLearnSkillAck).SequenceEqual(Bytes((byte)1, (uint)CombatSkill2))
              && player.Record.RemainSkillPoint == 70 && player.Skills.FindLearned(CombatSkill1) == null && player.Skills.FindLearned(CombatSkill2) != null,
              "learn level 2: the level 1 replaced, 20 SP");
        Check(Answer(CombatRequest(0x70A1, m => m.WriteUInt32(CombatSkill2)), SkillEngine.MsgLearnSkillAck).SequenceEqual(Bytes((byte)2, SkillEngine.LearnResult.Level)),
              "learn the same level again: 0x3406");

        // The mastery: an amount other than 1 is 0x3801; above the character level 0x3804.
        Check(Answer(CombatRequest(0x70A2, m => m.WriteUInt32(CombatMasteryID).WriteByte(2)), SkillEngine.MsgRaiseMasteryAck)
              .SequenceEqual(Bytes((byte)2, SkillEngine.MasteryError.Invalid)), "mastery amount 2: 0x3801");
        player.Params.Set(ParamID.Level, ParamCategory.Base, 0, 1);
        Check(Answer(CombatRequest(0x70A2, m => m.WriteUInt32(CombatMasteryID).WriteByte(1)), SkillEngine.MsgRaiseMasteryAck)
              .SequenceEqual(Bytes((byte)2, SkillEngine.MasteryError.Level)), "mastery above the level: 0x3804");
        player.Params.Set(ParamID.Level, ParamCategory.Base, 0, 5);
        if (services.RefData.GetLevelData(1) == null)
            services.RefData.AddLevel(new RefLevel { Lvl = 1, Exp_M = 30 });
        int nCost = services.RefData.GetLevelData(1)!.Exp_M;
        int nSP = player.Record.RemainSkillPoint;
        byte[] raised = Answer(CombatRequest(0x70A2, m => m.WriteUInt32(CombatMasteryID).WriteByte(1)), SkillEngine.MsgRaiseMasteryAck);
        if (nCost <= nSP)
            Check(raised.SequenceEqual(Bytes((byte)1, (uint)CombatMasteryID, (byte)2)) && player.Skills.GetMasteryLevel(CombatMasteryID) == 2
                  && player.Record.RemainSkillPoint == nSP - nCost, "mastery raised: {1, mastery, 2}, the cost of level 1 (" + nCost + ")");
        else
            Check(raised.SequenceEqual(Bytes((byte)2, SkillEngine.MasteryError.SkillPoints)), "mastery without the SP: 0x3802");

        Check(!diag.Asserts.Any(a => a.Contains("SkillBlock") || a.Contains("Skill")), "no skill asserts: " + string.Join(" | ", diag.Asserts));
    }
}
