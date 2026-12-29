using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_5 (QNO_EU_EASTEU_5.cpp, C126; object g_QNO_EU_EASTEU_5 0xD3E778, dynamic
/// initializer sub_8ABDF0, template Q001): the catch quest after QNO_EU_EASTEU_4 (level 2, party
/// level 12) at NPC_EU_WITCH, the European variant of CQNO_RM_FLYSHIP1_3: using the item
/// ITEM_QNO_EU_EASTEU_5_01 on a selected MOB_EU_DOWB within 300 of the player catches it as the
/// COS MOB_QT_01_DOWB_COS (20 seconds). The catch item can be fetched from the NPC once a game day
/// (m_w0C the game day of the last fetch; m_byMissionMask a second countdown).
/// </summary>
public sealed class QNO_EU_EASTEU_5() : BasicQuest("QNO_EU_EASTEU_5")
{
    /// <summary>The catch item.</summary>
    private const string Item = "ITEM_QNO_EU_EASTEU_5_01";

    /// <summary>The monster caught.</summary>
    private const string Mob = "MOB_EU_DOWB";

    /// <summary>The COS of the catch.</summary>
    private const string Cos = "MOB_QT_01_DOWB_COS";

    /// <summary>EASTEU5_CATCH_SECONDS: the seconds of the catch (m_byRemainTime).</summary>
    private const byte CatchSeconds = 20;

    /// <summary>The answer of the fetch page (20).</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_EU_EASTEU_5_16"];

    /// <summary>
    /// vf55 (0x8ABE60): the stores in the binary's order (one catch mission, kind 8); the reward,
    /// then the catch monster (slot 91 with 15): 1 when both loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_EASTEU_4");
        cond.Flags |= 1;
        cond.PartyLevel = 12;
        cond.MinLevel = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        BlockOperation = 0;
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission8 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_EASTEU_5",
            Dw6D = 50,
        };
        mission.Dw19[0] = 1;
        mission.Dw19[1] = 5;
        mission.Items[0] = Item;
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_5_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_5_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_5_03";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_5_06";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_5_04";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_5_08";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_5_11";
        int nResult = LoadReward(game, ID, 0);
        if (nResult == 0)
            return nResult;
        return SetCatchMonster(game, Cos, 15) != 0 ? 1 : 0;
    }

    /// <summary>vf32 (0x8AC110, event 14): QuestScript::CatchTimerTick ("_12" / "_19" / "_20"; the time limit cleared at 0).</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchTimerTick(game, this, pc, "SN_TALK_QNO_EU_EASTEU_5_12", "SN_TALK_QNO_EU_EASTEU_5_19",
                                             "SN_TALK_QNO_EU_EASTEU_5_20", true)
            : 0;

    /// <summary>
    /// vf39 (0x8AC2B0, event 25): QuestScript::CatchOnEvent25 (the COS MOB_QT_01_DOWB_COS; the hand-in
    /// text "_13", the lost text "_14"; the lost path clears the time too).
    /// </summary>
    /// <remarks>
    /// The original sends the hand-in text with the arguments (0, 1) (the C# message takes the text
    /// only) and clears the time before m_w0A on the lost path (two plain stores).
    /// </remarks>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchOnEvent25(game, this, pc, other as GameObject, Cos, "SN_TALK_QNO_EU_EASTEU_5_13",
                                             "SN_TALK_QNO_EU_EASTEU_5_14", true)
            : 0;

    /// <summary>
    /// vf22 (0x8AC470; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page (1); status 2 m_pszTalkReward with the OK answer (page 3); running
    /// (1 / 7 / 8): with a reward pay step 1, saved, without a free slot "_07" (page 0), else the
    /// reward window (page 3); holding the catch item m_pszTalkCannot (page 0); fetched today "_15"
    /// (page 0); else the fetch page "_05" (answer "_16", page 20), the game day stamped and saved.
    /// Kind 1: the spots. Kind 2, status 4: page 1 the catch accept, page 2 closes. Kind 2, another
    /// status: pages 0 / 2 close, 3 pays (the COS deleted), 10 fetches the item, 20 shows "_17"
    /// (page 10); then the close.
    /// </summary>
    /// <remarks>The original writes the pay step and the fetch day through the data read at the start without a test (skipped without data here).</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (pc.GetQuestStatus(ID) == 2)
            {
                menu.Page = 3;
                return QuestScriptUtil.ShowMenu(pc, this, TalkReward, 5, 1, handler);
            }
            if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 8)
                    return byStatus;
            }
            QuestEntry? entry = pc.GetQuestData(ID);
            if (HasReward(game, pc) != 0)
            {
                if (entry != null)
                    new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (pc.FindEmptySlotNum(0, out _) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_5_07", 0, 1, handler);
                }
                int nResult = HelpersEAST.RewardWindow(pc, this, handler);
                menu.Page = 3;
                return nResult;
            }
            if (QuestScriptUtil.InquireItem(game, pc, Item, 2, -1) != 0)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
            }
            ushort wDay = HelpersEAST.GameDay(game);
            if (entry != null && new BasicQuestData(entry.Data).W0C == wDay)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_5_15", 0, 1, handler);
            }
            menu.Page = 20;
            QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_EASTEU_5_05", FetchAnswer, 1, handler);
            if (entry != null)
                new BasicQuestData(entry.Data).W0C = wDay;
            return pc.SaveQuestNow(game, ID) ? 1 : 0;
        }
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)(menu.Page - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            return HelpersEAST.CatchAcceptPage(game, this, pc, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
                bPaid = HelpersEAST.CatchPayPage(game, this, pc, obj, out int? nReturn);
                if (nReturn is { } nStays)
                    return nStays;
                break;
            case 10:
                HelpersEAST.FetchPage(game, this, pc, obj, handler);
                break;
            case 20:
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_5_17", 0, 1, handler);
        }
        return HelpersEAST.CloseTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>Slot 23 (sub_8AEC40, QNO_EU_EASTEU_12.cpp by address): <see cref="SharedEAST.SaveGameDayEvent05"/>.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        SharedEAST.SaveGameDayEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 42 (sub_8E1450, QNO_TQ_BAEKRYOUNG_4.cpp by address): the COS spawned again, then the time left resent.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? Taklamakan.SharedTQB.RespawnCatchCOS(game, this, pc) : 0;

    /// <summary>
    /// vf01 (0x8ACAD0; the player, the item): the catch item ITEM_QNO_EU_EASTEU_5_01 used on a
    /// selected catchable MOB_EU_DOWB within 300 (texts "_21" held, "_23" not catchable, "_22"
    /// missed; 20 seconds). True after a try.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) =>
        HelpersEAST.CatchRaise(game, this, pc, item, Item, Mob, "SN_TALK_QNO_EU_EASTEU_5_21",
                               "SN_TALK_QNO_EU_EASTEU_5_23", "SN_TALK_QNO_EU_EASTEU_5_22", CatchSeconds, false) != 0;
}
