using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_THIEF_2 (QNO_CA_THIEF_2.cpp, C131 rest; dynamic initializer sub_8C4B70, template Q001):
/// after QNO_CA_THIEF_1, level 21 (party level 31) at NPC_CA_HUNTER; five dialog missions (kind
/// 6) with the warehouse keeper, the smith, the armor and potion merchants and the merchant. The
/// dialog count is kept in the quest data's m_w0C; the fifth dialog gives ITEM_QNO_CA_THIEF_2_01,
/// the proof shown to the hunter.
/// </summary>
/// <remarks>
/// <see cref="OnMissionTalk"/> swaps the talk texts of the quest object's shared mission around
/// the mission handler's call, as the original does.
/// </remarks>
public sealed class QNO_CA_THIEF_2() : BasicQuest("QNO_CA_THIEF_2")
{
    private const string Item = "ITEM_QNO_CA_THIEF_2_01";

    private static readonly string[] DialogNpcs =
        ["NPC_CA_WAREHOUSE", "NPC_CA_SMITH", "NPC_CA_ARMOR", "NPC_CA_POTION", "NPC_CA_MERCHANT"];

    private static readonly string[] MissionContents =
    [
        "SN_CON_QNO_CA_THIEF_2_01", "SN_CON_QNO_CA_THIEF_2_02", "SN_CON_QNO_CA_THIEF_2_03",
        "SN_CON_QNO_CA_THIEF_2_04", "SN_CON_QNO_CA_THIEF_2_05",
    ];

    private static readonly string[] FirstTalks =
    [
        "SN_TALK_QNO_CA_THIEF_2_05", "SN_TALK_QNO_CA_THIEF_2_10", "SN_TALK_QNO_CA_THIEF_2_12",
        "SN_TALK_QNO_CA_THIEF_2_14", "SN_TALK_QNO_CA_THIEF_2_16",
    ];

    private static readonly string[] NextTalks =
    [
        "SN_TALK_QNO_CA_THIEF_2_06", "SN_TALK_QNO_CA_THIEF_2_11", "SN_TALK_QNO_CA_THIEF_2_13",
        "SN_TALK_QNO_CA_THIEF_2_15", "SN_TALK_QNO_CA_THIEF_2_17",
    ];

    /// <summary>
    /// vf55 (0x8C4BE0): the stores in the binary's order; the five dialog missions (sub_872110,
    /// kind 6) by the binary's switch on the index (+1E the first talk, +22 / +26 the shared texts);
    /// the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_THIEF_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_THIEF_1");
        cond.Flags |= 1;
        cond.PartyLevel = 31;
        cond.MinLevel = 21;
        npcList.Flags |= 1;
        npcList.Count = 6;
        npcList.Npcs[0] = "NPC_CA_HUNTER";
        npcList.Npcs[1] = "NPC_CA_WAREHOUSE";
        npcList.Npcs[2] = "NPC_CA_SMITH";
        npcList.Npcs[3] = "NPC_CA_ARMOR";
        npcList.Npcs[4] = "NPC_CA_POTION";
        npcList.Npcs[5] = "NPC_CA_MERCHANT";
        MissionNpcs.Add("NPC_CA_WAREHOUSE");
        MissionNpcs.Add("NPC_CA_SMITH");
        MissionNpcs.Add("NPC_CA_ARMOR");
        MissionNpcs.Add("NPC_CA_POTION");
        MissionNpcs.Add("NPC_CA_MERCHANT");
        Npcs2.Add("NPC_CA_HUNTER");
        RewardChoices = 5;
        for (int i = 0; i < (int)RewardChoices; ++i)
        {
            QuestMission6 mission = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
            };
            if (i < 5)
            {
                mission.NpcCodeName = DialogNpcs[i];
                mission.Contents = MissionContents[i];
                mission.Talks[0] = FirstTalks[i];
                mission.Talks[1] = "SN_TALK_QNO_CA_THIEF_2_07";
                mission.Talks[2] = "SN_TALK_QNO_CA_THIEF_2_09";
            }
            Missions.Add(mission);
        }
        TalkMenuTitles[0] = "SN_NPC_CA_HUNTER_QS";
        TalkMenuTitles[1] = "SN_NPC_CA_WAREHOUSE_QS";
        TalkMenuTitles[2] = "SN_NPC_CA_SMITH_QS";
        TalkMenuTitles[3] = "SN_NPC_CA_ARMOR_QS";
        TalkMenuTitles[4] = "SN_NPC_CA_POTION_QS";
        TalkMenuTitles[5] = "SN_NPC_CA_MERCHANT_QS";
        TalkProgress = "SN_TALK_QNO_CA_THIEF_2_01";
        TalkAccept = "SN_TALK_QNO_CA_THIEF_2_02";
        TalkNoReward = "SN_TALK_QNO_CA_THIEF_2_03";
        TalkCannot = "SN_TALK_QNO_CA_THIEF_2_04";
        TalkReward = "SN_TALK_QNO_CA_THIEF_2_18";
        ChatComplete = "SN_TALK_QNO_CA_THIEF_2_19";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf85 (0x8C50F0; the NPC, event, kind, the player). No quest data: 1. The first dialog mission
    /// of the NPC (CompareText of +15 with the NPC's code name; none: 1): a page 150 closes the menu
    /// and updates the spots first; at the dialog count 4 the first talk (+1E) is the mission's
    /// "next" text of the table, at 5 the second (+22) "_08" (both put back after the call); the
    /// mission's handler (+19 the NPC's handler) runs. Counted: the count + 1, started; at 5 a free
    /// slot gets _01 (the WORD result 1, else the count 4, Started and the mission mask put back,
    /// saved, the contents updated, page 150 with "_09"; 0); then saved, the menu closed, the spots
    /// and at 5 slot 69. Not counted: pages 10 / 9 / 40 keep the menu, else closed and the spots.
    /// 0 then.
    /// </summary>
    public override int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        if (pc == null || pc.GetQuestData(ID) is not { } entry)
            return 1;
        QuestMenuContext menu = pc.Menu;
        string npcCode = CodeNameOf(npc) ?? string.Empty;
        int nMission = 0;
        QuestMission6? mission = null;
        for (; ; ++nMission)
        {
            if (nMission >= MissionHandlerList.Count)
                return 1;
            if (Missions[nMission].Kind != QuestMissionKind.Dialog || Missions[nMission] is not QuestMission6 m6)
                continue;
            mission = m6;
            if (QuestServer.CompareText(m6.NpcCodeName ?? string.Empty, npcCode) == 0)
                break;
        }
        MissionHandler handler = MissionHandlerList[nMission];
        if (menu.Page == 150)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
        }
        BasicQuestData data = new(entry.Data);
        string? oldTalk = null;
        string? oldSecond = null;
        if (data.W0C == 4)
        {
            oldTalk = mission.Talks[0];
            mission.Talks[0] = NextTalks[mission.Index];
        }
        else if (data.W0C == 5)
        {
            oldSecond = mission.Talks[1];
            mission.Talks[1] = "SN_TALK_QNO_CA_THIEF_2_08";
        }
        QuestEventRegistration? npcHandler = NpcHandlers01[mission.Index + 1];
        mission.NpcHandler = npcHandler;
        byte byStarted = data.Started;
        byte byMask = data.MissionMask;
        int nDone = handler.OnEvent(game, mission, npc, nEvent, nKind, pc);
        if (oldTalk != null)
            mission.Talks[0] = oldTalk;
        if (oldSecond != null)
            mission.Talks[1] = oldSecond;
        if (nDone == 0)
        {
            uint dwPage = menu.Page;
            if (dwPage == 10 || dwPage == 9 || dwPage == 40)
                return 0;
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
            return 0;
        }
        data = new BasicQuestData(entry.Data);
        ++data.W0C;
        data.Started = 1;
        if (data.W0C == 5)
        {
            ushort wResult = 0;
            if (pc.FindEmptySlotNum(0, out _) != 0)
                pc.AddItemExt(game, 0, Item, 1, out wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
            {
                // OnEvent cleared and saved the pending dialog bit.
                data.W0C = 4;
                data.Started = byStarted;
                data.MissionMask = byMask;
                pc.SaveQuestNow(game, ID);
                handler.UpdateContents(game, mission, pc, 0, false, 0);
                menu.Page = 150;
                QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_THIEF_2_09", 0, 1, npcHandler);
                return 0;
            }
        }
        pc.SaveQuestNow(game, ID);
        pc.TerminateMenu(game);
        UpdateSpots(game, pc, npc);
        if (data.W0C == 5)
            CheckComplete(game, pc, 0, 0, null, 0);
        return 0;
    }

    /// <summary>vf22 (0x8C5480; the NPC, event, the answer kind, the player): QuestScript::DialogChainTalk with the proof _01.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.DialogChainTalk(game, this, obj, nEvent, nKind, pc, Item, 0) : 0;

    /// <summary>vf103 (0x8C5980; group Q080 with CQNO_EU_IVY_1's 0x8BA920; retn 4, this is not read): every _01 removed. True (1).</summary>
    public bool TakeQuestItems(Game game, PlayerCharacter pc)
    {
        QuestTemplates.RemoveItems(game, pc, Item);
        return true;
    }

    /// <summary>vf29 (0x8C59A0, event 8; group Q069 with CQNO_RM_OLDWOMAN_6's 0x8A42F0): QuestScript::ResetDialogQuest with _01.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, Item) : 0;
}
