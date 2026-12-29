using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_GORIA_2 (QNO_CA_GORIA_2.cpp, C138; object g_QNO_CA_GORIA_2 0xD46540, dynamic
/// initializer sub_8C0470, template Q001): after QNO_CA_GORIA_1 (level 29, party level 39) at
/// NPC_CA_HUNTER: every counted kill of MOB_CA_GOLEM_CLON (kind 2) gives one
/// ITEM_QNO_CA_GORIA_2_02 for one ITEM_QNO_CA_GORIA_2_01 (70 needed, kind 10); the NPC takes 70
/// _01 (kind 4).
/// </summary>
public sealed class QNO_CA_GORIA_2() : BasicQuest("QNO_CA_GORIA_2")
{
    private const string Item1 = "ITEM_QNO_CA_GORIA_2_01";
    private const string Item2 = "ITEM_QNO_CA_GORIA_2_02";

    /// <summary>
    /// vf55 (0x8C04E0): the stores in the binary's order: the change mission (kind 10: 70 _02 from
    /// _01), the NPC mission (kind 4, bit 1: 70 _01 at NPC_CA_HUNTER), the kill mission (kind 2,
    /// bit 2: MOB_CA_GOLEM_CLON, +149 100), the texts and the reward (slot 95 with 1): 1 when it
    /// loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_GORIA_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_GORIA_1");
        cond.Flags |= 1;
        cond.PartyLevel = 39;
        cond.MinLevel = 29;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CA_HUNTER";
        Npcs2.Add("NPC_CA_HUNTER");
        RewardChoices = 3;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_CA_GORIA_2",
            Item2CodeName = Item1,
            Item2Count = 70,
            ItemCodeName = Item2,
        };
        Missions.Add(change);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_CA_GORIA_2",
        };
        bring.Dw19[0] = 1;
        bring.NpcCodeName = "NPC_CA_HUNTER";
        bring.Items[0] = Item1;
        bring.Dw19[1] = 70;
        bring.Dw6D = 0;
        Missions.Add(bring);
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 2,
            Contents = "SN_CON_QNO_CA_GORIA_2",
            MonsterCount = 1,
        };
        kill.Monsters[0] = "MOB_CA_GOLEM_CLON";
        kill.Dw149 = 100;
        kill.Dw14E = 0;
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_CA_HUNTER_QS";
        TalkProgress = "SN_TALK_QNO_CA_GORIA_2_01";
        TalkAccept = "SN_TALK_QNO_CA_GORIA_2_02";
        TalkNoReward = "SN_TALK_QNO_CA_GORIA_2_03";
        TalkCannot = "SN_TALK_QNO_CA_GORIA_2_04";
        TalkFail = "SN_TALK_QNO_CA_GORIA_2_05";
        TalkReward = "SN_TALK_QNO_CA_GORIA_2_06";
        ChatComplete = "SN_TALK_QNO_CA_GORIA_2_07";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// sub_8C0860 (the quest in edi, the player in esi): with quest data and status 7 / 8: no free
    /// slot "_08" and 0; 100 _02 or more: 0. Else one _02 given (a failure: 0), then one _01 of its
    /// first stack deleted (no test deletion first); slot 69 (0, 0) and 1, a failed deletion
    /// asserts (0).
    /// </summary>
    public int ExchangeKillItem(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) == null || (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8))
            return 0;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_GORIA_2_08");
            return 0;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item2, 2, -1)) >= 100)
            return 0;
        pc.AddItemExt(game, 0, Item2, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult != 1)
            return 0;
        int nSlot = QuestScriptUtil.InquireItem(game, pc, Item1, 0, -1);
        InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), 1, out wResult, 0, 0);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQNO_CA_GORIA_2::ExchangeKillItem: the deletion of " + Item1);
            return 0;
        }
        CheckComplete(game, pc, 0, 0, null, 0);
        return 1;
    }

    /// <summary>
    /// vf24 (0x8C0980; the player, event, kind, the monster): no party test, no event result
    /// reset: every kill mission (kind 2) whose handler counts the kill runs the item exchange
    /// (<see cref="ExchangeKillItem"/>; 0 ends the slot with 0; no mission result).
    /// </summary>
    /// <remarks>The original returns the handler vector's address at the end (1 here). Without a player: 0.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            QuestMission mission = Missions[nMission];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            if (MissionHandlerList[nMission].OnEvent(game, mission, obj, nEvent, nKind, other) == 0)
                continue;
            if (ExchangeKillItem(game, pc) == 0)
                return 0;
        }
        return 1;
    }
}
