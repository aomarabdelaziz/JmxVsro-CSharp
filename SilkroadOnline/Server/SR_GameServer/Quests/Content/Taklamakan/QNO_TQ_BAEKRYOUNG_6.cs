using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_6 (QNO_TQ_BAEKRYOUNG_6.cpp, C131 rest; object g_QNO_TQ_BAEKRYOUNG_6
/// 0xD53510, dynamic initializer sub_8E1E70, template Q001): after QNO_TQ_BAEKRYOUNG_5 (level 88,
/// party level 98) at NPC_CH_BEGGARBOY; six dialog missions (kind 6) with NPC_CH_KISAENG1 .. 6.
/// The dialog count is kept in the quest data's m_w0C (the texts are spelt BAEKRYEONG).
/// </summary>
/// <remarks>
/// <see cref="OnMissionTalk"/> swaps the talk texts of the quest object's shared mission around
/// the mission handler's call, as the original does.
/// </remarks>
public sealed class QNO_TQ_BAEKRYOUNG_6() : BasicQuest("QNO_TQ_BAEKRYOUNG_6")
{
    /// <summary>s_apszNPC: the NPCs of the six dialog missions.</summary>
    private static readonly string[] KisaengNpcs =
    [
        "NPC_CH_KISAENG1", "NPC_CH_KISAENG2", "NPC_CH_KISAENG3", "NPC_CH_KISAENG4",
        "NPC_CH_KISAENG5", "NPC_CH_KISAENG6",
    ];

    /// <summary>s_apszContents: the contents texts of the missions.</summary>
    private static readonly string[] MissionContents =
    [
        "SN_CON_QNO_TQ_BAEKRYOUNG_6_01", "SN_CON_QNO_TQ_BAEKRYOUNG_6_02",
        "SN_CON_QNO_TQ_BAEKRYOUNG_6_03", "SN_CON_QNO_TQ_BAEKRYOUNG_6_04",
        "SN_CON_QNO_TQ_BAEKRYOUNG_6_05", "SN_CON_QNO_TQ_BAEKRYOUNG_6_06",
    ];

    /// <summary>s_apszTalk: the first talks of the missions.</summary>
    private static readonly string[] FirstTalks =
    [
        "SN_TALK_QNO_TQ_BAEKRYEONG_6_05", "SN_TALK_QNO_TQ_BAEKRYEONG_6_09",
        "SN_TALK_QNO_TQ_BAEKRYEONG_6_13", "SN_TALK_QNO_TQ_BAEKRYEONG_6_15",
        "SN_TALK_QNO_TQ_BAEKRYEONG_6_17", "SN_TALK_QNO_TQ_BAEKRYEONG_6_19",
    ];

    /// <summary>vf85's apszNext: the first talk at the dialog count 5, by the mission index.</summary>
    private static readonly string[] NextTalks =
    [
        "SN_TALK_QNO_TQ_BAEKRYEONG_6_06", "SN_TALK_QNO_TQ_BAEKRYEONG_6_10",
        "SN_TALK_QNO_TQ_BAEKRYEONG_6_14", "SN_TALK_QNO_TQ_BAEKRYEONG_6_16",
        "SN_TALK_QNO_TQ_BAEKRYEONG_6_18", "SN_TALK_QNO_TQ_BAEKRYEONG_6_20",
    ];

    /// <summary>
    /// vf55 (0x8E1EE0). The stores in the binary's order; the six dialog missions (sub_872110,
    /// kind 6) by the binary's switch on the index (mission 1 has its own second text); the
    /// reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_5");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        npcList.Flags |= 1;
        npcList.Count = 7;
        npcList.Npcs[0] = "NPC_CH_BEGGARBOY";
        for (int n = 0; n < 6; ++n)
            npcList.Npcs[n + 1] = KisaengNpcs[n];
        for (int n = 0; n < 6; ++n)
            MissionNpcs.Add(KisaengNpcs[n]);
        Npcs2.Add("NPC_CH_BEGGARBOY");
        RewardChoices = 6;
        for (int i = 0; i < (int)RewardChoices; ++i)
        {
            QuestMission6 mission = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
            };
            if (i < 6)
            {
                mission.NpcCodeName = KisaengNpcs[i];
                mission.Contents = MissionContents[i];
                mission.Talks[0] = FirstTalks[i];
                mission.Talks[1] = i == 1 ? "SN_TALK_QNO_TQ_BAEKRYEONG_6_11" : "SN_TALK_QNO_TQ_BAEKRYEONG_6_07";
            }
            Missions.Add(mission);
        }
        TalkMenuTitles[0] = "SN_NPC_CH_BEGGARBOY_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_KISAENG1_QS";
        TalkMenuTitles[2] = "SN_NPC_CH_KISAENG2_QS";
        TalkMenuTitles[3] = "SN_NPC_CH_KISAENG3_QS";
        TalkMenuTitles[4] = "SN_NPC_CH_KISAENG4_QS";
        TalkMenuTitles[5] = "SN_NPC_CH_KISAENG5_QS";
        TalkMenuTitles[6] = "SN_NPC_CH_KISAENG6_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_6_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_6_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_6_03";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_6_04";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_6_21";
        ChatComplete = "SN_TALK_QNO_TQ_BAEKRYEONG_6_22";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf85 (0x8E2470; the NPC, event, kind, the player): CQNO_CA_THIEF_2::OnMissionTalk's search
    /// and call with other text swaps and no item. No quest data: 1. The first dialog mission of
    /// the NPC (CompareText of +15 with the NPC's code name; none: 1): a page 150 closes the menu
    /// and updates the spots first; at the dialog count 5 the first talk (+1E) is the mission's
    /// "next" text of the table, at 6 the second (+22) "_12" at mission 1, else "_08" (both put
    /// back after the call); the mission's handler (+19 the NPC's handler) runs. Counted: the count
    /// + 1, started, saved, the menu closed, the spots and slot 69. Not counted: pages 10 / 9 / 40
    /// keep the menu, else closed and the spots. 0 then.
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
        if (data.W0C == 5)
        {
            oldTalk = mission.Talks[0];
            mission.Talks[0] = NextTalks[mission.Index];
        }
        else if (data.W0C == 6)
        {
            oldSecond = mission.Talks[1];
            mission.Talks[1] = mission.Index == 1 ? "SN_TALK_QNO_TQ_BAEKRYEONG_6_12" : "SN_TALK_QNO_TQ_BAEKRYEONG_6_08";
        }
        mission.NpcHandler = NpcHandlers01[mission.Index + 1];
        int nDone = handler.OnEvent(game, mission, npc, nEvent, nKind, pc);
        if (oldTalk != null)
            mission.Talks[0] = oldTalk;
        if (oldSecond != null)
            mission.Talks[1] = oldSecond;
        if (nDone != 0)
        {
            data = new BasicQuestData(entry.Data);
            ++data.W0C;
            data.Started = 1;
            pc.SaveQuestNow(game, ID);
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
            CheckComplete(game, pc, 0, 0, null, 0);
            return 0;
        }
        uint dwPage = menu.Page;
        if (dwPage != 10 && dwPage != 9 && dwPage != 40)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, npc);
        }
        return 0;
    }

    /// <summary>vf22 (0x8E2740): QuestScript::DialogChainTalk without a proof item, the dialog count 6. Without a player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.DialogChainTalk(game, this, obj, nEvent, nKind, pc, null, 6) : 0;

    /// <summary>Slot 29 (sub_8FA980, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::ResetDialogQuest without an item.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, null) : 0;
}
