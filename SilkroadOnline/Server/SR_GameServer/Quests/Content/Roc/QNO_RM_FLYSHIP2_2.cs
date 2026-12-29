using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_FLYSHIP2_2 (QNO_RM_FLYSHIP2_2.cpp; object g_QNO_RM_FLYSHIP2_2 0xD369B0, dynamic
/// initializer sub_89D5E0, template Q001; C137): after QNO_RM_FLYSHIP2_1 (level 70, party level 80,
/// a party quest) at NPC_RM_FLYSHIP2: every counted kill of MOB_RM_WINGTRIBE (kind 2) turns one
/// ITEM_QNO_RM_FLYSHIP2_1_01 into one ITEM_QNO_RM_FLYSHIP2_2_01 (100 needed, kind 10); the NPC
/// takes 100 _1_01 (kind 4).
/// </summary>
public sealed class QNO_RM_FLYSHIP2_2() : BasicQuest("QNO_RM_FLYSHIP2_2")
{
    private const string Flyship1Item = "ITEM_QNO_RM_FLYSHIP2_1_01";
    private const string Flyship2Item = "ITEM_QNO_RM_FLYSHIP2_2_01";

    /// <summary>
    /// vf55 (0x89D650): the stores in the binary's order: the change mission (kind 10: 100 _2_01
    /// from _1_01), the NPC mission (kind 4, bit 1: 100 _1_01 at NPC_RM_FLYSHIP2), the kill mission
    /// (kind 2, bit 2: MOB_RM_WINGTRIBE, +149 100), the texts and the reward (slot 95 with 1).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP2_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_FLYSHIP2_1");
        cond.Flags |= 1;
        cond.PartyLevel = 80;
        cond.MinLevel = 70;
        cond.Flags |= 0x10000;
        DivideType = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_RM_FLYSHIP2";
        Npcs2.Add("NPC_RM_FLYSHIP2");
        RewardChoices = 3;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_RM_FLYSHIP2_2",
            Item2CodeName = Flyship1Item,
            Item2Count = 100,
            ItemCodeName = Flyship2Item,
        };
        Missions.Add(change);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_RM_FLYSHIP2_2",
            NpcCodeName = "NPC_RM_FLYSHIP2",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = Flyship1Item;
        bring.Dw19[1] = 100;
        Missions.Add(bring);
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 2,
            Contents = "SN_CON_QNO_RM_FLYSHIP2_2",
            MonsterCount = 1,
            Dw109 = 1,
            Dw149 = 100,
            Dw14E = 0,
        };
        kill.Monsters[0] = "MOB_RM_WINGTRIBE";
        kill.B10D[0] = 1;
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_RM_FLYSHIP2_QS";
        TalkProgress = "SN_TALK_QNO_RM_FLYSHIP2_2_01";
        TalkAccept = "SN_TALK_QNO_RM_FLYSHIP2_2_02";
        TalkNoReward = "SN_TALK_QNO_RM_FLYSHIP2_2_03";
        TalkCannot = "SN_TALK_QNO_RM_FLYSHIP2_2_04";
        TalkFail = "SN_TALK_QNO_RM_FLYSHIP2_2_05";
        TalkParty = "SN_TALK_QNO_RM_FLYSHIP2_2_06";
        TalkReward = "SN_TALK_QNO_RM_FLYSHIP2_2_07";
        ChatComplete = "SN_TALK_QNO_RM_FLYSHIP2_2_08";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// sub_89D9F0 (CQNO_RM_FLYSHIP2_2::ExchangeKillItem; the player in esi, the quest pushed): with
    /// quest data and status 7 / 8, below 100 _2_01 and holding _1_01: one _1_01 of its first stack
    /// deleted as a test (DelItem_EXT with 1), one _2_01 given, then the _1_01 deleted (the same
    /// slot); slot 69 (0, 0) and 1. A failed test or deletion asserts (0); a failed give returns 0.
    /// </summary>
    public int ExchangeKillItem(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) == null || (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8))
            return 0;
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Flyship2Item, 2, -1)) >= 100 ||
            QuestScriptUtil.InquireItem(game, pc, Flyship1Item, 2, -1) == 0)
            return 0;
        int nSlot = QuestScriptUtil.InquireItem(game, pc, Flyship1Item, 0, -1);
        pc.DelItemExt(game, 0, unchecked((byte)nSlot), 1, out ushort wResult, 0, 1);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP2_2::ExchangeKillItem: test deletion");
            return 0;
        }
        pc.AddItemExt(game, 0, Flyship2Item, 1, out wResult, 0, 0, 0, 0, true);
        if (wResult != 1)
            return 0;
        pc.DelItemExt(game, 0, unchecked((byte)nSlot), 1, out wResult, 0, 0);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP2_2::ExchangeKillItem: deletion");
            return 0;
        }
        CheckComplete(game, pc, 0, 0, null, 0);
        return 1;
    }

    /// <summary>
    /// Slot 24 (vf24 0x89DB40; the player, event, kind, the monster): the event result info reset
    /// (no quest data test), the party condition (slot 90; 0 when it fails); then every kill
    /// mission (kind 2) whose handler counts the kill: the item exchange (0 ends the slot with 0)
    /// and the mission result (slot 88: 4, the bit, 1).
    /// </summary>
    /// <remarks>The original returns the handler vector's address at the end (1 here). Without a player: 0.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            if (Missions[nMission].Kind != QuestMissionKind.KillMonster)
                continue;
            QuestMission mission = Missions[nMission];
            if (MissionHandlerList[nMission].OnEvent(game, mission, obj, nEvent, nKind, other) == 0)
                continue;
            if (ExchangeKillItem(game, pc) == 0)
                return 0;
            UpdateMissionResult(game, pc, 4, mission.Index, 1);
        }
        return 1;
    }
}
