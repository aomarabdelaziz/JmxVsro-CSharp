using JmxVsro.BSNet;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The skill / mastery withdrawals with the restoration items (0x7202, 0x7203) and the relays to
// the shard manager (0x702F, 0x7031, 0x711A, 0x751C) with the call NPC check (0x7518).
internal static partial class GameServerTests
{
    private const int WithdrawPotionRef = 7301;
    private const uint WithdrawSkill1 = 7310, WithdrawSkill2 = 7311, WithdrawSkill3 = 7312, WithdrawOther = 7320;
    private const uint WithdrawMastery = 7330;

    public static void SkillWithdrawAndRelays()
    {
        Check(SkillWithdrawCommands.GetRestoreKind("ITEM_QSP_ALL_POTION_1_01") == 3
              && SkillWithdrawCommands.GetRestoreKind("item_mall_skill_restoration_potion") == 6
              && SkillWithdrawCommands.GetRestoreKind("ITEM_QNO_RM_OLDWOMAN_2_02") == 6
              && SkillWithdrawCommands.GetRestoreKind("ITEM_ETC_HP_POTION_01") == 0, "the restore kinds");
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, db, _, _) = TradeGame(() => 100000);
        ReferenceData refData = services.RefData;
        refData.AddRefObj(new RefObjItem { ID = WithdrawPotionRef, CodeName128 = "ITEM_MALL_SKILL_RESTORATION_POTION", TypeID = RefTypeID.Pack(1, 0, 3, 3, 13, 1), MaxStack = 50 });
        refData.AddSkill(new RefSkill { ID = (int)WithdrawSkill1, GroupID = 7300, BasicLevel = 1, ReqLearnSP = 10, BasicActivity = 1, BasicCode = "SKILL_TEST_WD_01", ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddSkill(new RefSkill { ID = (int)WithdrawSkill2, GroupID = 7300, BasicLevel = 2, ReqLearnSP = 20, BasicActivity = 1, BasicCode = "SKILL_TEST_WD_02", ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddSkill(new RefSkill { ID = (int)WithdrawSkill3, GroupID = 7300, BasicLevel = 3, ReqLearnSP = 30, BasicActivity = 1, BasicCode = "SKILL_TEST_WD_03", ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddSkill(new RefSkill { ID = (int)WithdrawOther, GroupID = 7301, BasicLevel = 1, ReqLearnSP = 5, BasicActivity = 1, BasicCode = "SKILL_TEST_WD_OTHER",
                                        ReqLearnSkill1 = 7300, ReqLearnSkillLevel1 = 2, ReqCommonMastery1 = (int)WithdrawMastery, ReqCommonMasteryLevel1 = 2,
                                        ReqCastWeapon1 = 0xFF, ReqCastWeapon2 = 0xFF });
        refData.AddSkillMastery(new RefSkillMastery { ID = (int)WithdrawMastery, Code = "MASTERY_TEST_WD" });
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        game.SkillEngine.SkillJobPoster = job =>
        {
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };

        TradePlayer who = TradeEnter(game, services, 1, "Withdraw", 1000f, 0, (9001, WithdrawPotionRef, 5, 13));
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        Check(pc.Skills.Load([new InstanceSkill { SkillID = (int)WithdrawSkill3 }, new InstanceSkill { SkillID = (int)WithdrawOther }],
                             [new InstanceSkillMastery { MasteryID = (int)WithdrawMastery, Level = 5 }],
                             refData, game.SkillLevels, 0, pc.CharID), "learned");
        pc.Record.RemainSkillPoint = 100;
        TradeClient(who);

        // A request for an object that is no restoration item is ignored.
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestoreReq, [.. BitConverter.GetBytes(TradePotionRef), .. BitConverter.GetBytes(WithdrawSkill3), 1]);
        Check(TradeClient(who).Count == 0, "no answer for another item");

        // Level 1 is required by the other skill (level 2 of the group): 0x7806.
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestoreReq, [.. BitConverter.GetBytes(WithdrawPotionRef), .. BitConverter.GetBytes(WithdrawSkill3), 1]);
        byte[] ack = Only(TradeClient(who), SkillEngine.MsgWithdrawSkillAck, "the refusal");
        Check(ack.Length == 3 && ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == PlayerSkills.WithdrawResult.Required, "0xB202 {2, 0x7806} " + Convert.ToHexString(ack));
        // Not below the current level: 0x7802.
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestoreReq, [.. BitConverter.GetBytes(WithdrawPotionRef), .. BitConverter.GetBytes(WithdrawSkill3), 3]);
        ack = Only(TradeClient(who), SkillEngine.MsgWithdrawSkillAck, "the level refusal");
        Check(ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == PlayerSkills.WithdrawResult.Level, "0xB202 {2, 0x7802}");

        // Level 3 down to 2 (kind 6: one item, every SP of level 3).
        db.Statements.Clear();
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestoreReq, [.. BitConverter.GetBytes(WithdrawPotionRef), .. BitConverter.GetBytes(WithdrawSkill3), 2]);
        Check(pc.Skills.FindLearned(WithdrawSkill3) == null && pc.Skills.FindLearned(WithdrawSkill2) != null, "level 2 replaces level 3");
        Check(pc.Skills.FindLearned(WithdrawSkill2)!.Record!.SkillID == (int)WithdrawSkill2 && pc.Skills.FindLearned(WithdrawSkill2)!.Record!.Enable == 1, "the new record");
        Check(pc.Record.RemainSkillPoint == 130, "30 SP back: " + pc.Record.RemainSkillPoint);
        Check(pc.Inventory[13]?.Record.Data == 4, "one potion used");
        Check(db.Statements.Contains($"EXEC exec _skill_manage 2, {(int)pc.CharID}, {WithdrawSkill3}, {WithdrawSkill2}"), "the job: " + string.Join(" | ", db.Statements));
        ack = Only(TradeClient(who), SkillEngine.MsgWithdrawSkillAck, "the answer");
        Check(ack.Length == 5 && ack[0] == 1 && BitConverter.ToUInt32(ack, 1) == WithdrawSkill2, "0xB202 {1, kept level} " + Convert.ToHexString(ack));
        Check(pc.Skills.SkillList.Contains(WithdrawSkill2) && !pc.Skills.SkillList.Contains(WithdrawSkill3), "the lists rebuilt");

        // The mastery: level 1 is required (level 2) by the other skill; 5 down to 3 takes two items.
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestore2Req, [.. BitConverter.GetBytes(WithdrawPotionRef), .. BitConverter.GetBytes(WithdrawMastery), 1]);
        ack = Only(TradeClient(who), SkillEngine.MsgWithdrawMasteryAck, "the mastery refusal");
        Check(ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == PlayerSkills.WithdrawResult.Required, "0xB203 {2, 0x7806}");
        int nMasterySP = game.Formulae.SumLevelDataValue(5, 3, true);
        int nSPBefore = pc.Record.RemainSkillPoint;
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestore2Req, [.. BitConverter.GetBytes(WithdrawPotionRef), .. BitConverter.GetBytes(WithdrawMastery), 3]);
        var answers = TradeClient(who);
        if (nMasterySP == 0)
        {
            ack = Only(answers, SkillEngine.MsgWithdrawMasteryAck, "no mastery SP");
            Check(ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == PlayerSkills.WithdrawResult.Failed && pc.Skills.GetMasteryLevel(WithdrawMastery) == 5, "0x7803 without SP");
        }
        else
        {
            ack = Only(answers, SkillEngine.MsgWithdrawMasteryAck, "the mastery answer");
            Check(ack.Length == 6 && ack[0] == 1 && BitConverter.ToUInt32(ack, 1) == WithdrawMastery && ack[5] == 3, "0xB203 {1, mastery, 3} " + Convert.ToHexString(ack));
            Check(pc.Skills.GetMasteryLevel(WithdrawMastery) == 3 && pc.Record.RemainSkillPoint == nSPBefore + nMasterySP, "level 3, the SP back");
            Check(pc.Inventory[13]?.Record.Data == 2, "two potions used");
        }
        // Too few items: 0x7805.
        TradeSend(game, who, SkillWithdrawCommands.MsgSkillRestore2Req, [.. BitConverter.GetBytes(WithdrawPotionRef), .. BitConverter.GetBytes(WithdrawMastery), 0]);
        Check(Only(TradeClient(who), SkillEngine.MsgWithdrawMasteryAck, "items")[0] == 2, "a refusal");

        // The relays: 0x702F / 0x751C as 0xBC00 {first, JID, opcode, rest}.
        relayed.Clear();
        TradeSend(game, who, RelayCommands.MsgRelayB02EReq, [1, 2, 3, 4, 9, 9, 9, 9, 0xAA, 0xBB]);
        Check(relayed.Count == 1 && relayed[0].Opcode == 0xBC00, "0xBC00 for 0x702F");
        byte[] relay = Payload(relayed[0]);
        Check(relay.Length == 12 && BitConverter.ToUInt32(relay, 0) == 0x04030201 && BitConverter.ToUInt32(relay, 4) == pc.JID
              && BitConverter.ToUInt16(relay, 8) == RelayCommands.RelayOpcodeB02E && relay[10] == 0xAA && relay[11] == 0xBB, "the relay " + Convert.ToHexString(relay));
        relayed.Clear();
        TradeSend(game, who, RelayCommands.MsgRelayB51AReq, [1, 0, 0, 0, 9, 9, 9, 9]);
        Check(relayed.Count == 1 && BitConverter.ToUInt16(Payload(relayed[0]), 8) == RelayCommands.RelayOpcodeB51A, "0xB51A relay");

        // 0x7031: relayed and 0xB031 {1}; refused {2, 0x18C1} under the quest block.
        relayed.Clear();
        TradeClient(who);
        TradeSend(game, who, RelayCommands.MsgRelayB030Req, [1, 0, 0, 0, 9, 9, 9, 9, 7]);
        ack = Only(TradeClient(who), RelayCommands.MsgRelayB030Ack, "0xB031");
        Check(ack.Length == 1 && ack[0] == 1 && relayed.Count == 1 && BitConverter.ToUInt16(Payload(relayed[0]), 8) == RelayCommands.RelayOpcodeB030, "relayed with {1}");
        relayed.Clear();
        pc.QuestBlocks = RelayCommands.QuestBlockRelayB030;
        TradeSend(game, who, RelayCommands.MsgRelayB030Req, [1, 0, 0, 0, 9, 9, 9, 9, 7]);
        ack = Only(TradeClient(who), RelayCommands.MsgRelayB030Ack, "0xB031 refusal");
        Check(ack.Length == 3 && ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == RelayCommands.ErrorRelayB030 && relayed.Count == 0, "{2, 0x18C1}, nothing relayed");
        pc.QuestBlocks = 0;

        // 0x711A: 0x711B {JID, game ID, the two bytes}.
        relayed.Clear();
        TradeSend(game, who, RelayCommands.MsgRelay711BReq, [5, 6]);
        Check(relayed.Count == 1 && relayed[0].Opcode == RelayCommands.MsgShard711B, "0x711B");
        relay = Payload(relayed[0]);
        Check(relay.Length == 10 && BitConverter.ToUInt32(relay, 0) == pc.JID && BitConverter.ToUInt32(relay, 4) == pc.GameID && relay[8] == 5 && relay[9] == 6, "0x711B payload");

        // 0x7518 without a call NPC: 0xB518 {2, 3}.
        TradeSend(game, who, RelayCommands.MsgCallUserNpcReq, [.. BitConverter.GetBytes(0x7FFFFFF0u)]);
        ack = Only(TradeClient(who), RelayCommands.MsgCallUserNpcAck, "0xB518");
        Check(ack.Length == 3 && ack[0] == 2 && BitConverter.ToUInt16(ack, 1) == 3, "{2, 3}");
    }
}
