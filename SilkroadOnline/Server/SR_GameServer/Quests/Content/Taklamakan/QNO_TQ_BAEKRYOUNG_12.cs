using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_12 (QNO_TQ_BAEKRYOUNG_16.cpp, C138; object g_QNO_TQ_BAEKRYOUNG_12 0xD54AF0,
/// dynamic initializer sub_8E4A80, template Q001): after QNO_TQ_BAEKRYOUNG_11 (level 89, party
/// level 99) at NPC_CH_GENARAL_SP: every counted kill of MOB_TQ_SNAKEMAN (kind 2) turns one
/// ITEM_QNO_TQ_BAEKRYEONG_11_03 into one ITEM_QNO_TQ_BAEKRYEONG_12_01 (100 needed, kind 10); the
/// NPC takes 100 _11_03 (kind 4).
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_12() : BasicQuest("QNO_TQ_BAEKRYOUNG_12")
{
    private const string Baek11Item = "ITEM_QNO_TQ_BAEKRYEONG_11_03";
    private const string Baek12Item = "ITEM_QNO_TQ_BAEKRYEONG_12_01";

    /// <summary>
    /// vf55 (0x8E4AF0; C138). The stores in the binary's order: the change mission (kind 10: 100
    /// _12_01 from _11_03), the NPC mission (kind 4, bit 1: 100 _11_03 at NPC_CH_GENARAL_SP), the
    /// kill mission (kind 2, bit 2: MOB_TQ_SNAKEMAN, +149 100), the texts and the reward (slot 95
    /// with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_11");
        cond.Flags |= 1;
        cond.PartyLevel = 99;
        cond.MinLevel = 89;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        Npcs2.Add("NPC_CH_GENARAL_SP");
        RewardChoices = 3;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_12_01",
            Item2CodeName = Baek11Item,
            Item2Count = 100,
            ItemCodeName = Baek12Item,
        };
        Missions.Add(change);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_12_01",
            NpcCodeName = "NPC_CH_GENARAL_SP",
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = Baek11Item;
        bring.Dw19[1] = 100;
        bring.Dw6D = 0;
        Missions.Add(bring);
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 2,
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_12_01",
            MonsterCount = 1,
            Dw149 = 100,
            Dw14E = 0,
        };
        kill.Monsters[0] = "MOB_TQ_SNAKEMAN";
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_CH_GENARAL_SP_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_12_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_12_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_12_03";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_12_04";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_12_05";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_12_06";
        ChatComplete = "SN_TALK_QNO_TQ_BAEKRYEONG_12_07";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// sub_8E4E70 (C138; CQNO_RM_FLYSHIP2_2::ExchangeKillItem's code, diffed): with quest data and
    /// status 7 / 8, below 100 _12_01 and holding _11_03: one _11_03 of its first stack deleted as a
    /// test (DelItem_EXT with 1), one _12_01 given, then the _11_03 deleted (the same slot); slot 69
    /// (0, 0) and 1. A failed test or deletion asserts (0); a failed give returns 0.
    /// </summary>
    public int ExchangeKillItem(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) == null || (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8))
            return 0;
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Baek12Item, 2, -1)) >= 100 ||
            QuestScriptUtil.InquireItem(game, pc, Baek11Item, 2, -1) == 0)
            return 0;
        int nSlot = QuestScriptUtil.InquireItem(game, pc, Baek11Item, 0, -1);
        InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), 1, out ushort wResult, 0, 1);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQNO_TQ_BAEKRYOUNG_12::ExchangeKillItem: test deletion");
            return 0;
        }
        pc.AddItemExt(game, 0, Baek12Item, 1, out wResult, 0, 0, 0, 0, true);
        if (wResult != 1)
            return 0;
        InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), 1, out wResult, 0, 0);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQNO_TQ_BAEKRYOUNG_12::ExchangeKillItem: deletion");
            return 0;
        }
        CheckComplete(game, pc, 0, 0, null, 0);
        return 1;
    }

    /// <summary>
    /// vf24 (0x8E4FC0; C138; the player, the event, the kind, the monster): the party condition
    /// (slot 90; its 0 returned), then CQNO_CA_GORIA_2::OnEvent04's loop (diffed): every kill
    /// mission whose handler counts the kill runs the item exchange (0 ends the slot with 0; no
    /// mission result).
    /// </summary>
    /// <remarks>The original returns the address of the handler vector at the end (1 here). Without a player: 0.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        int nResult = CheckParty(game, pc);
        if (nResult == 0)
            return nResult;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            QuestMission mission = Missions[nMission];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            if (MissionHandlerList[nMission].OnEvent(game, mission, pc, nEvent, nKind, other) == 0)
                continue;
            if (ExchangeKillItem(game, pc) == 0)
                return 0;
        }
        return 1;
    }
}
