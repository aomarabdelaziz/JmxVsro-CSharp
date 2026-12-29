using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// The code the talks (slot 22) of the QNO_EU_EASTEU_* quests repeat (each .cpp has its copy in the
/// binary; the blocks are kept here once, in the copies' order of effects).
/// </summary>
internal static class HelpersEAST
{
    /// <summary>"SN_TALK_COMMON_END": the event message after a pay (m_dw48C).</summary>
    public const string CommonEnd = "SN_TALK_COMMON_END";

    /// <summary>"fail pay quest. because don`t have QuestData : %s[%d] - >%s" (0x2000000); the log's result.</summary>
    public static int LogNoQuestData(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");

    /// <summary>"fail pay quest : %s[%d] -> %s" (0x2000000).</summary>
    public static int LogPayFailed(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{unchecked((int)quest.ID)}] -> {pc.Name}");

    /// <summary>"fail pay quest. because don`t have Catch Mob : %s[%d] - >%s" (0x2000000); the log's result.</summary>
    public static int LogNoCatchMob(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have Catch Mob : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");

    /// <summary>"fail Delete quest item : %s[%d] -> %s" (0x2000000).</summary>
    public static int LogDeleteFailed(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail Delete quest item : {quest.CodeName}[{unchecked((int)quest.ID)}] -> {pc.Name}");

    /// <summary>IGObj::ShowRewardWindow of the quest (4, m_pszTalkReward, the NPC handler).</summary>
    public static int RewardWindow(PlayerCharacter pc, BasicQuest quest, QuestEventRegistration? handler) =>
        pc.ShowRewardWindow(quest.ID, 4, quest.TalkReward ?? string.Empty, handler);

    /// <summary>The game day as the WORD the quest data keeps ((WORD)GetGameDay()).</summary>
    public static ushort GameDay(Game game) => unchecked((ushort)game.Quests.Server.GetGameDay());

    /// <summary>
    /// The accept page (kind 2, status 4, page 1) of the simple talks: page 2 first; another answer
    /// than 5 shows m_pszTalkNoReward; else, when PrepareQuestData gives 1, the quest starts (slot 61)
    /// and m_pszTalkAccept is shown; then m_pszChatDeliver as an event message either way (its result).
    /// </summary>
    public static int AcceptPage(Game game, BasicQuest quest, PlayerCharacter pc, QuestEventRegistration? handler)
    {
        QuestMenuContext menu = pc.Menu;
        uint dwResponse = menu.Response;
        menu.Page = 2;
        if (dwResponse != 5)
            return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, handler);
        if (pc.PrepareQuestData(game, quest.ID) == 1)
        {
            quest.StartQuest(game, pc);
            QuestScriptUtil.ShowMenu(pc, quest, quest.TalkAccept, 0, 1, handler);
        }
        return pc.SendQuestEventMessage(quest.ChatDeliver) ? 1 : 0;
    }

    /// <summary>
    /// The accept page of the catch talks (CQNO_EU_EASTEU_5 / 11_1 / 14_1 / 17_1): page 2 first;
    /// another answer than 5 shows m_pszTalkNoReward; the catch mission's items first (kind 8; 2
    /// stops), PrepareQuestData (another result than 1 is returned), the start (slot 61),
    /// m_pszTalkAccept, then the game day into m_w0C of the new quest data and the save (its result;
    /// 0 without the data).
    /// </summary>
    public static int CatchAcceptPage(Game game, BasicQuest quest, PlayerCharacter pc, QuestEventRegistration? handler)
    {
        QuestMenuContext menu = pc.Menu;
        uint dwResponse = menu.Response;
        menu.Page = 2;
        if (dwResponse != 5)
            return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, handler);
        byte byKinds = quest.GetMissionKinds(pc);
        if ((byKinds & 8) != 0 && quest.GiveMissionItems(game, pc, handler, byKinds) == 2)
            return 2;
        int nPrepared = pc.PrepareQuestData(game, quest.ID);
        if (nPrepared != 1)
            return nPrepared;
        quest.StartQuest(game, pc);
        QuestScriptUtil.ShowMenu(pc, quest, quest.TalkAccept, 0, 1, handler);
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        new BasicQuestData(entry.Data).W0C = GameDay(game);
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// The pay page (3) of the simple talks: without quest data the "don`t have QuestData" log; else
    /// pay step 1, saved, slot 65 with 1 (a failure logs "fail pay quest"). True when it paid.
    /// </summary>
    public static bool PayPage(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
        {
            LogNoQuestData(game, quest, pc);
            return false;
        }
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, quest.ID);
        if (quest.PayQuest(game, pc, npc, 1) != 0)
            return true;
        LogPayFailed(game, quest, pc);
        return false;
    }

    /// <summary>
    /// The end of the kind 2 talks of the other statuses: the menu closed, "SN_TALK_COMMON_END"
    /// after a pay (m_dw48C), then the spots (slot 70; its result).
    /// </summary>
    public static int CloseTalk(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc, bool bPaid)
    {
        pc.TerminateMenu(game);
        if (bPaid && quest.Dw48C != 0)
            pc.SendQuestEventMessage(CommonEnd);
        return quest.UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// The kind 2 talk of the simple quests for the other statuses: pages 0 / 2 close the menu and
    /// update the spots first, page 3 pays (<see cref="PayPage"/>); then <see cref="CloseTalk"/>.
    /// </summary>
    public static int SimplePayTalk(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc)
    {
        bool bPaid = false;
        uint dwPage = pc.Menu.Page;
        if (dwPage == 0 || dwPage == 2)
        {
            pc.TerminateMenu(game);
            quest.UpdateSpots(game, pc, npc);
        }
        else if (dwPage == 3)
        {
            bPaid = PayPage(game, quest, pc, npc);
        }
        return CloseTalk(game, quest, pc, npc, bPaid);
    }

    /// <summary>
    /// The running kind 0 talk with a reward: pay step 1, saved, then (slot 66) the reward window
    /// (page 3) or m_pszTalkFail (page 0).
    /// </summary>
    public static int RewardOrFail(Game game, BasicQuest quest, PlayerCharacter pc, QuestEventRegistration? handler)
    {
        if (pc.GetQuestData(quest.ID) is { } entry)
            new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, quest.ID);
        if (quest.CanPayQuest(game, pc) == 0)
        {
            pc.Menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
        }
        int nResult = RewardWindow(pc, quest, handler);
        pc.Menu.Page = 3;
        return nResult;
    }

    /// <summary>
    /// The pay page (3) of the catch talks with a COS (CQNO_EU_EASTEU_5 / 11_1 / 17_1): without quest
    /// data the "don`t have QuestData" log (then the close); without the caught COS the "don`t have
    /// Catch Mob" log and its result returned at once (the menu stays: <paramref name="nReturn"/>);
    /// else pay step 1, saved, slot 65 with 1: the COS deleted (paid) or the "fail pay quest" log.
    /// True when it paid.
    /// </summary>
    public static bool CatchPayPage(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc, out int? nReturn)
    {
        nReturn = null;
        if (pc.GetQuestData(quest.ID) is not { } entry)
        {
            LogNoQuestData(game, quest, pc);
            return false;
        }
        uint dwRefObjID = quest.CatchMonster?.RefObjID ?? 0;
        if (!pc.SearchHaveCatchMob(dwRefObjID))
        {
            nReturn = LogNoCatchMob(game, quest, pc);
            return false;
        }
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, quest.ID);
        if (quest.PayQuest(game, pc, npc, 1) != 0)
        {
            pc.DeleteCatchCos(game, dwRefObjID);
            return true;
        }
        LogPayFailed(game, quest, pc);
        return false;
    }

    /// <summary>
    /// The fetch page (10) of the catch talks: the catch mission's items (kind 8) given again; 2
    /// keeps the menu (page 0); else the game day into m_w0C, saved, the menu closed and the spots.
    /// </summary>
    public static void FetchPage(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc, QuestEventRegistration? handler)
    {
        if (quest.GiveMissionItems(game, pc, handler, 8) == 2)
        {
            pc.Menu.Page = 0;
            return;
        }
        if (pc.GetQuestData(quest.ID) is { } entry)
            new BasicQuestData(entry.Data).W0C = GameDay(game);
        pc.SaveQuestNow(game, quest.ID);
        pc.TerminateMenu(game);
        quest.UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// Slot 30 of the catch quests with the COS spawned again (sub_8E1450 / vf42 0x8AEAB0 of
    /// CQNO_EU_EASTEU_11_1): event 30 of a running quest (1 / 7 / 8) while caught (m_w0A 10) without
    /// the COS: it is spawned again at the player (2, the catch monster's AI, radius 5) and the time
    /// left resent. <paramref name="bVolatile"/>: the volatile quest data is required too (0 without).
    /// </summary>
    /// <remarks>
    /// The original returns the third status read when not running, the data's or volatile data's
    /// address (1 here) for another step, and BSAssertFail's result while the COS is still there (0).
    /// The catch monster's m_byArg is not passed (the C# SpawnCatchCosForCatchQuest takes the COS only).
    /// </remarks>
    public static int RespawnCatchCos(Game game, BasicQuest quest, PlayerCharacter pc, bool bVolatile)
    {
        uint dwID = quest.ID;
        if (pc.GetQuestStatus(dwID) != 1 && pc.GetQuestStatus(dwID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(dwID) is not { } entry)
            return 0;
        if (bVolatile && pc.GetVolatileQuestData(dwID) == null)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.W0A != 10)
            return 1;
        QuestCatchMonster? pCatch = quest.CatchMonster;
        if (pc.SearchHaveCatchMob(pCatch?.RefObjID ?? 0))
        {
            Util.Diagnostics.AssertFail(quest.CodeName + "::OnEvent30: the COS is still there");
            return 0;
        }
        NavMesh.NavPlace place = QuestScriptUtil.ClearPlace();
        quest.GetObjPlace(game, pc, ref place);
        NpcObject? cos = game.Quests.Server.SpawnMonster(WorldInstanceOf(pc), 2, unchecked((int)(pCatch?.RefObjID ?? 0)),
                                                          pCatch?.AI ?? 0, place, 0, 5.0f, pc, 0);
        if (cos == null)
            return 0;
        if (!pc.SpawnCatchCosForCatchQuest(cos))
            return 0;
        byte byRemain = new BasicQuestData(entry.Data).RemainTime;
        return pc.UpdateQuestTimeLimit(game, dwID, (uint)(byRemain / 60), (uint)(byRemain % 60), 0) ? 1 : 0;
    }

    /// <summary>The world / layer DWORD of IGObj::GetWorldID (the world ID low, the layer high).</summary>
    public static uint WorldInstanceOf(GameObject obj) => obj.WorldID | ((uint)obj.LayerID << 16);

    /// <summary>
    /// The catch item use of CQNO_EU_EASTEU_5 (vf01 0x8ACAD0) and CQNO_EU_EASTEU_11_1 (vf01
    /// 0x8AE6C0; <paramref name="bVolatile"/>: the volatile quest data required): the item
    /// <paramref name="itemCode"/> with quest data; the reference monster <paramref name="mobCode"/>
    /// (missing: assert, 0); a held COS sends <paramref name="heldText"/>; no selected target
    /// UIIT_SKILL_USE_FAIL_NONESELECTETARGET, one beyond 300 UIIT_MSG_QUEST_ERR_TOO_FAR_FROM_CATCH_MONSTER,
    /// one that is not catchable <paramref name="notCatchableText"/>. Status 7 or 1: 50 % plus 3 % per
    /// level the catch monster is below the player; a hit traps the target, spawns the COS there and
    /// gives <paramref name="bySeconds"/> (m_w0A 10, saved, the time limit, slot 69); a miss sends
    /// <paramref name="missedText"/>. Then SendQuestCatchMobResult (1 / 2): 1. A failing trap /
    /// spawn: 0.
    /// </summary>
    /// <remarks>
    /// The trap is REH_OnTrapped of a monster (another target fails it). The catch monster's m_byArg is
    /// not passed to the COS spawn (the C# slot takes the COS only).
    /// </remarks>
    public static int CatchRaise(Game game, BasicQuest quest, PlayerCharacter pc, object? item, string itemCode,
                                 string mobCode, string heldText, string notCatchableText, string missedText,
                                 byte bySeconds, bool bVolatile)
    {
        if (Engine.QuestServer.CompareText(itemCode, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0)
            return 0;
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        if (bVolatile && pc.GetVolatileQuestData(quest.ID) == null)
            return 0;
        if (game.RefData.FindRefObjByCodeName(mobCode) == null)
        {
            Util.Diagnostics.AssertFail(quest.CodeName + "::CheckRaise: no " + mobCode);
            return 0;
        }
        QuestCatchMonster? pCatch = quest.CatchMonster;
        if (pc.SearchHaveCatchMob(pCatch?.RefObjID ?? 0))
        {
            pc.SendQuestEventMessage(heldText);
            return 0;
        }
        if (pc.Relations.FirstTarget is not { } target)
        {
            pc.SendQuestEventMessage("UIIT_SKILL_USE_FAIL_NONESELECTETARGET");
            return 0;
        }
        NavMesh.NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        NavMesh.NavPlace placeTarget = QuestScriptUtil.ClearPlace();
        quest.GetObjPlace(game, pc, ref placePlayer);
        quest.GetObjPlace(game, target, ref placeTarget);
        if (!Engine.QuestServer.IsInRange(placePlayer, placeTarget, 300))
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_TOO_FAR_FROM_CATCH_MONSTER");
            return 0;
        }
        if (!pc.IsCatchMob(mobCode))
        {
            pc.SendQuestEventMessage(notCatchableText);
            return 0;
        }
        if (pc.GetQuestStatus(quest.ID) != 7 && pc.GetQuestStatus(quest.ID) != 1)
            return 0;
        int nRoll = game.Quests.Server.Rand() % 101;
        int nLevelDiff = (pCatch?.Level ?? 0) - pc.Level;
        bool bHit = nLevelDiff < 0 ? nRoll < 50 - 3 * nLevelDiff : nRoll < 50;
        byte byResult;
        if (bHit)
        {
            byResult = 1;
            if (pc.Relations.FirstTarget is not { } trapped)
                return 0;
            if (trapped is not MonsterObject mob || mob.REH_OnTrapped(0, out NavMesh.NavPlace place, out _) != 1)
                return 0;
            NpcObject? cos = game.Quests.Server.SpawnMonster(WorldInstanceOf(pc), 2, unchecked((int)(pCatch?.RefObjID ?? 0)),
                                                              pCatch?.AI ?? 0, place, 0, 0.0f, pc, 0);
            if (cos == null)
                return 0;
            if (!pc.SpawnCatchCosForCatchQuest(cos))
                return 0;
            BasicQuestData data = new(entry.Data);
            data.RemainTime = bySeconds;
            data.W0A = 10;
            pc.SaveQuestNow(game, quest.ID);
            pc.UpdateQuestTimeLimit(game, quest.ID, 0, bySeconds, 0);
            quest.CheckComplete(game, pc, 0, 0, null, 0);
        }
        else
        {
            pc.SendQuestEventMessage(missedText);
            byResult = 2;
        }
        pc.SendQuestCatchMobResult(quest.ID, byResult);
        return 1;
    }

    /// <summary>
    /// The talk (slot 22) of CQNO_EU_EASTEU_11_1 (vf22 0x8AE040) and CQNO_EU_EASTEU_17_1 (vf22
    /// 0x8B15A0; C131: the same body with its texts, and FindEmptySlotNum in place of CanPayQuest
    /// before the reward window: <paramref name="bSlotCheck"/>). One NPC (handler 0). Kind 0: status
    /// 4 the progress page (1); running: with a reward pay step 1, saved, then the reward window
    /// (page 3) or <paramref name="noRewardText"/> (page 0); holding <paramref name="itemCode"/>
    /// m_pszTalkCannot (page 0); fetched today <paramref name="todayText"/> (page 0); else
    /// <paramref name="fetchText"/> with <paramref name="fetchAnswer"/> (page 20); status 2 the reward
    /// window. Kind 1: the spots. Kind 2, status 4: page 1 the catch accept, page 2 closes. Kind 2,
    /// another status: pages 0 / 2 close, 3 pays (the COS deleted), 10 fetches the item, 20 gives
    /// the item (no free slot: <paramref name="noRewardText"/>, page 2) with the game day stamped;
    /// then the close.
    /// </summary>
    /// <remarks>The original writes the pay step and the fetch day through the data read at the start without a test (skipped without data here).</remarks>
    public static int WitchCatchTalk(Game game, BasicQuest quest, GameObject? npc, int nKind, PlayerCharacter pc,
                                     string itemCode, bool bSlotCheck, string noRewardText, string todayText,
                                     string fetchText, IReadOnlyList<string> fetchAnswer)
    {
        if (quest.Ready == 0)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        Objects.Player.QuestEntry? entry = pc.GetQuestData(dwID);
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, dwID))
            {
                if (quest.HasReward(game, pc) != 0)
                {
                    if (entry != null)
                        new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, dwID);
                    bool bCanPay = bSlotCheck ? pc.FindEmptySlotNum(0, out _) != 0 : quest.CanPayQuest(game, pc) != 0;
                    if (bCanPay)
                    {
                        int nResult = RewardWindow(pc, quest, handler);
                        menu.Page = 3;
                        return nResult;
                    }
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, quest, noRewardText, 0, 1, handler);
                }
                if (QuestScriptUtil.InquireItem(game, pc, itemCode, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkCannot, 0, 1, handler);
                }
                if (entry != null && new BasicQuestData(entry.Data).W0C == GameDay(game))
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, quest, todayText, 0, 1, handler);
                }
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, dwID, fetchText, fetchAnswer, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return RewardWindow(pc, quest, handler);
        }
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(dwID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)(menu.Page - 2));
                pc.TerminateMenu(game);
                return quest.UpdateSpots(game, pc, npc);
            }
            return CatchAcceptPage(game, quest, pc, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                quest.UpdateSpots(game, pc, npc);
                break;
            case 3:
                bPaid = CatchPayPage(game, quest, pc, npc, out int? nReturn);
                if (nReturn is { } nStays)
                    return nStays;
                break;
            case 10:
                FetchPage(game, quest, pc, npc, handler);
                break;
            case 20:
                if (pc.FindEmptySlotNum(0, out _) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, quest, noRewardText, 0, 1, handler);
                }
                quest.GiveMissionItems(game, pc, handler, 8);
                if (entry != null)
                    new BasicQuestData(entry.Data).W0C = GameDay(game);
                pc.SaveQuestNow(game, dwID);
                pc.TerminateMenu(game);
                return quest.UpdateSpots(game, pc, npc);
        }
        return CloseTalk(game, quest, pc, npc, bPaid);
    }
}
