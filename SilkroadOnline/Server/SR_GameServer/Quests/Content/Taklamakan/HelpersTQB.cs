using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// The handler set of the TQ general instance quests (C138 / C139: the RTTI namespaces
/// QNO_TQ_GENERALORDER_4, QNO_TQ_ORNAMENT_4 and QNO_TQ_STONEBOARD_4; one copy per .obj in the
/// binary, only the generals, the texts, the radius, the return point and the notify order
/// differ): OnSetupQuest QUEST_ON_SETUP_INSTANCE, OnEnterWorld QUEST_ON_ENTER_WORLD_INSTANCE_TQ,
/// OnLeaveWorld QUEST_ON_LEAVE_WORLD_TIMER_TQ, OnPartyStatusChanged QUEST_ON_PARTY_STATUS_CHANGED
/// with QUEST_PARTY_LEAVE_BAN (sub_8D7270), OnInstanceInvitaionAnswered
/// QUEST_ON_INSTANCE_INVITATION_ANSWERED_PARTY (Q011), OnAfterActivated QUEST_ON_AFTER_ACTIVATED
/// (Q007), OnUpdate QUEST_ON_UPDATE_TQ, OnDeadForGeneral1 .. 3 QUEST_ON_DEAD_FOR_GENERAL (Q006),
/// OnDeadForGeneral4 QUEST_ON_DEAD_FOR_GENERAL4, OnEventZoneEntered COnEventZoneEntered.
/// </summary>
/// <param name="name">The namespace (the quest's code name).</param>
/// <param name="mobs">Mob0 .. Mob3 of QUEST_ON_UPDATE_TQ (the four generals; Mob0 .. 2 are the Mob of OnDeadForGeneral1 .. 3, Mob3 that of OnDeadForGeneral4).</param>
/// <param name="radius">RadiusSetup of QUEST_ON_UPDATE_TQ.</param>
/// <param name="talk0">Talk00 .. Talk03 of QUEST_ON_UPDATE_TQ.</param>
/// <param name="msg1">Msg1.</param>
/// <param name="msg20">Msg20.</param>
/// <param name="msg21">Msg21.</param>
/// <param name="talk2">Talk20 .. Talk23 of QUEST_ON_UPDATE_TQ.</param>
/// <param name="bNotifyFirst">bNotifyFirst of QUEST_ON_UPDATE_TQ.</param>
/// <param name="deadTalks">The Talk of OnDeadForGeneral1 .. 3 (Q006).</param>
/// <param name="dead4Talk">The Talk of OnDeadForGeneral4 (QUEST_ON_DEAD_FOR_GENERAL4).</param>
/// <param name="point">The PointSetup of QUEST_ON_DEAD_FOR_GENERAL4.</param>
internal sealed class TqGeneralNamespace(string name, string[] mobs, QuestTqRadius radius, string[] talk0, string msg1,
                                         string msg20, string msg21, string[] talk2, bool bNotifyFirst,
                                         string[] deadTalks, string dead4Talk, QuestTqPoint point) : QuestNamespace(name)
{
    /// <inheritdoc/>
    public override GameEventHandler? NewOnEnterWorld(Game game) => new OnEnterWorldInstanceHandler(game, this, true);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldTimerTqHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredPartyHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnPartyStatusChanged(Game game) => new OnPartyStatusChangedHandler(game, this, QuestPartyLeave.Ban);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnAfterActivated(Game game) => new OnAfterActivatedHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnUpdate(Game game) =>
        new OnUpdateTqHandler(game, this, mobs, radius, talk0, msg1, msg20, msg21, talk2, bNotifyFirst);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnDeadForGeneral(Game game, int nGeneral) => nGeneral switch
    {
        >= 1 and <= 3 => new OnDeadForGeneralHandler(game, this, mobs[nGeneral - 1], deadTalks[nGeneral - 1]),
        4 => new OnDeadForGeneral4Handler(game, this, mobs[3], dead4Talk, point),
        _ => Missing("OnDeadForGeneral" + nGeneral),
    };
}

/// <summary>The shared pieces of the TQB quests (QNO_TQ_*.cpp other than BAEKRYOUNG_16).</summary>
internal static class HelpersTQB
{
    /// <summary>The single answer "SN_TALK_COMMON_DENY" of the two-answer pages.</summary>
    public const string CommonDeny = "SN_TALK_COMMON_DENY";

    /// <summary>
    /// The instance world part of the instance quests' set-ups: CReferenceData::FindGameWorldByCodeName
    /// of the world; null when it is missing or (<paramref name="bTypeTest"/>) not of type 1.
    /// </summary>
    public static RefGameWorld? FindInstanceWorld(Game game, string codeName, bool bTypeTest)
    {
        RefGameWorld? world = game.RefData.FindGameWorldByCodeName(codeName);
        if (world == null || (bTypeTest && world.Type != 1))
            return null;
        return world;
    }

    /// <summary>
    /// The instance world stores of the set-ups: m_570 {the world ID, 1}, the OnSetupQuest handler
    /// (<paramref name="setup"/>) added before event 17 with the quest's handler links, then
    /// NS::g_InstanceWorld {the world ID, 1}.
    /// </summary>
    public static void RegisterInstance(Game game, BasicQuest quest, QuestNamespace ns, RefGameWorld world, GameEventHandler setup)
    {
        quest.Value570 = unchecked((ushort)world.ID);
        quest.Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, setup, quest.HandlerLinks);
        ns.InstanceWorldID = unchecked((ushort)world.ID);
        ns.InstanceRegionID = 1;
    }

    /// <summary>The "no set-up blocks" assert of the set-ups (slot 17 makes them before SetupConfig).</summary>
    public static int NoSetupBlocks(BasicQuest quest)
    {
        Diagnostics.AssertFail(quest.CodeName + "::SetupConfig: no set-up blocks");
        return 0;
    }

    /// <summary>
    /// The pay of page 3 shared by the talks: the pay step 1 and the save, then slot 65 (PayQuest
    /// with 1); without quest data or when the pay fails the logs of the binary
    /// ("fail pay quest. because don`t have QuestData : %s[%d] - &gt;%s" / "fail pay quest : %s[%d]
    /// -&gt; %s"). True when paid.
    /// </summary>
    public static bool PayPage3(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
        {
            game.Quests.Server.Log(0x2000000,
                $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{quest.ID}] - >{pc.Name}");
            return false;
        }
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, quest.ID);
        if (quest.PayQuest(game, pc, npc, 1) != 0)
            return true;
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{quest.ID}] -> {pc.Name}");
        return false;
    }

    /// <summary>
    /// The tail of the talks' kind 2: the menu closed, "SN_TALK_COMMON_END" after a pay (with
    /// m_dw48C), then slot 70 (the spots).
    /// </summary>
    public static int EndTalk(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc, bool bPaid)
    {
        pc.TerminateMenu(game);
        if (bPaid && quest.Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return quest.UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// The party leader test of the talks / CheckRaise slots: CGObjPC::GetPartyInfo (slot 76) and
    /// the master JID (GOBJ_PARTY_INFO +0D) against the player's JID. Null without party info.
    /// </summary>
    public static bool? IsPartyLeader(PlayerCharacter pc)
    {
        if (!pc.GetPartyType(out _, out uint dwMasterJID))
            return null;
        return dwMasterJID == pc.JID;
    }

    /// <summary>
    /// The catch talk of CQNO_TQ_BAEKRYOUNG_4 (vf22 0x8E09A0) and CQNO_TQ_FINDTHIEF_2 (vf22 0x8D12E0),
    /// CQNO_EU_EASTEU_17_1's shape; <paramref name="bRewardSlotCheck"/>: the reward window needs a free
    /// slot (else m_pszTalkFail, page 0; FINDTHIEF_2). Kind 1: the spots. Kind 0: status 4 the
    /// progress page (page 1); running: a reward sets the pay step 1 (saved) and shows the reward
    /// window (page 3); with the item m_pszTalkCannot (page 0); fetched on the same game day <paramref name="sameDay"/>
    /// (page 0); else the fetch page <paramref name="fetchText"/> with <paramref name="fetchAnswer"/> (page 20); status 2 the reward window (page 3).
    /// Kind 2, status 4: page 1 accept (the catch mission's items first, 2 stops; the start, the
    /// accept text, then the quest data saved, not the game day); page 2 closes. Kind 2 otherwise:
    /// pages 0 / 2 close and the spots; page 3 pays (without the COS the "don`t have Catch Mob" log
    /// returned at once, the menu staying; paid: the COS deleted); page 10 the items given again
    /// (2: page 0; else the game day into m_w0C, saved, closed, spots); page 20 without a free slot
    /// m_pszTalkFail (page 2), else the items given, the game day stored and saved, <paramref name="fetched"/> (page 2)
    /// and the spots without closing the menu. Then the menu closes, COMMON_END after a pay and the
    /// spots.
    /// </summary>
    /// <remarks>
    /// The quest data read at the start is not NULL-checked in the binary (written through NULL):
    /// here those stores are skipped without data. The saves' BOOL results come back as 1 / 0.
    /// </remarks>
    public static int CatchFetchTalk(Game game, BasicQuest quest, GameObject? npc, int nKind, PlayerCharacter pc, string item,
                                     bool bRewardSlotCheck, string sameDay, string fetchText, string[] fetchAnswer, string fetched)
    {
        if (quest.Ready == 0)
            return 0;
        uint ID = quest.ID;
        string CodeName = quest.CodeName;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (quest.HasReward(game, pc) != 0)
                {
                    if (entry != null)
                        new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (bRewardSlotCheck && pc.FindEmptySlotNum(0, out _) == 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
                    }
                    int nResult = pc.ShowRewardWindow(ID, 4, quest.TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                if (QuestScriptUtil.InquireItem(game, pc, item, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkCannot, 0, 1, handler);
                }
                if (entry != null && new BasicQuestData(entry.Data).W0C == unchecked((ushort)game.Quests.Server.GetGameDay()))
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, quest, sameDay, 0, 1, handler);
                }
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, ID, fetchText, fetchAnswer, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, quest.TalkReward ?? string.Empty, handler);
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
                return quest.UpdateSpots(game, pc, npc);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, handler);
            byte byKinds = quest.GetMissionKinds(pc);
            if ((byKinds & 8) != 0 && quest.GiveMissionItems(game, pc, handler, byKinds) == 2)
                return 2;
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            quest.StartQuest(game, pc);
            QuestScriptUtil.ShowMenu(pc, quest, quest.TalkAccept, 0, 1, handler);
            if (pc.GetQuestData(ID) == null)
                return 0;
            return pc.SaveQuestNow(game, ID) ? 1 : 0;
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
            {
                if (pc.GetQuestData(ID) is not { } pay)
                {
                    game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
                    break;
                }
                uint dwRefObjID = quest.CatchMonster?.RefObjID ?? 0;
                if (!pc.SearchHaveCatchMob(dwRefObjID))
                {
                    // The menu stays.
                    return game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have Catch Mob : {CodeName}[{ID}] - >{pc.Name}");
                }
                new BasicQuestData(pay.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (quest.PayQuest(game, pc, npc, 1) != 0)
                {
                    pc.DeleteCatchCos(game, dwRefObjID);
                    bPaid = true;
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                }
                break;
            }
            case 10:
                if (quest.GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    if (entry != null)
                        new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    quest.UpdateSpots(game, pc, npc);
                }
                break;
            case 20:
                if (pc.FindEmptySlotNum(0, out _) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
                }
                quest.GiveMissionItems(game, pc, handler, 8);
                if (entry != null)
                    new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                pc.SaveQuestNow(game, ID);
                menu.Page = 2;
                QuestScriptUtil.ShowMenu(pc, quest, fetched, 0, 1, handler);
                return quest.UpdateSpots(game, pc, npc);
        }
        return HelpersTQB.EndTalk(game, quest, pc, npc, bPaid);
    }
}
