using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// A quest event slot (the signature of the OnEventNN handlers). The helpers that call
/// CBasicQuest's own slot non-virtually (pQuest-&gt;CBasicQuest::OnEvent05) take it as
/// <c>base.OnEvent05</c> from the calling class.
/// </summary>
public delegate int QuestEventSlot(Game game, GameObject? obj, int nEvent, int nKind, object? other);

/// <summary>
/// A quest with its own instance creation slot (slot 103 of the Hwan / TQ instance quests, slot 105
/// of CQNO_TQ_BAEKRYOUNG_13: CreateInstance), which QuestScript::RaiseInstance /
/// LeaderRaiseInstance call.
/// </summary>
public interface IQuestCreateInstance
{
    /// <summary>The quest's CreateInstance slot (its result is not read by the helpers).</summary>
    int CreateInstance(Game game, PlayerCharacter pc);
}

/// <summary>
/// A quest with its own instance entry slot (slot 104: EnterInstance) the talks of
/// QuestScript::HwanItemTalk and RestartThenEvent05 call.
/// </summary>
public interface IQuestEnterInstance
{
    /// <summary>The quest's EnterInstance slot.</summary>
    int EnterInstance(Game game, PlayerCharacter pc);
}

/// <summary>A quest with the two talk slots 103 / 104 QuestScript::TwoNPCTalk forwards to.</summary>
public interface IQuestTwoNpcTalk
{
    /// <summary>Slot 103 (OnFirstNPCTalk): the talk of the NPC NpcList.Npcs[0].</summary>
    int OnFirstNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc);

    /// <summary>Slot 104 (OnSecondNPCTalk): the talk of the NPC NpcList.Npcs[1].</summary>
    int OnSecondNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc);
}

/// <summary>A quest with the deliver talk slot 103 QuestScript::DeliverTalkAt forwards to.</summary>
public interface IQuestDeliverTalk
{
    /// <summary>Slot 103 (DeliverTalk): the talk of the first deliver mission.</summary>
    int DeliverTalk(Game game, QuestMission3 mission, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc);
}

/// <summary>
/// sTombQuestTexts (QuestScriptUtil.h; C127 CQNO_TQ_STONEBOARD_4, C131 CQNO_TQ_ORNAMENT_4 and
/// CQNO_EU_EASTEU_21): the items and texts of the tomb instance quests.
/// </summary>
/// <param name="KeyItem">pszKeyItem (_01): given at the accept, needed for the instance.</param>
/// <param name="DoneItem">pszDoneItem (_02): given by the kill, taken by the pay.</param>
/// <param name="UseItem">pszUseItem (STONEBOARD_4 _03 / ORNAMENT_4 _04): opens the instance.</param>
/// <param name="OnceADay">pszOnceADay (_11): the give-again page (once a game day).</param>
/// <param name="OnceADayAnswer">pszOnceADayAnswer (_17): its answer (page 20).</param>
/// <param name="GiveAgain">pszGiveAgain (_18): page 20's next page (10).</param>
/// <param name="AcceptAnswer">pszAcceptAnswer: the accept answer with page 30; null: the answer Answers[0], the page stays 2.</param>
/// <param name="Page30">pszPage30: page 30's text (then page 2); null: no page 30.</param>
/// <param name="MissionAccept">bMissionAccept (CQNO_EU_EASTEU_21): the accept gives no items; with mission kind 2 GiveMissionItems must not answer 2.</param>
/// <param name="PayDeletesKey">bPayDeletesKey (CQNO_EU_EASTEU_21): the pay deletes the key item one at a time instead of removing the done item.</param>
public sealed record TombQuestTexts(string KeyItem, string DoneItem, string UseItem, string OnceADay, string OnceADayAnswer,
                                    string GiveAgain, string? AcceptAnswer, string? Page30, bool MissionAccept, bool PayDeletesKey);

// The helpers of QuestScriptUtil.h (namespace QuestScript) the content classes of wave 2 (area
// "ContentB": QNO_EU / TQ / CA / RM, the Hwan quests) need: the thin wrappers of the head of the
// header, then the instance / catch / tomb / Hwan helpers from line 424 on. Each member is named
// for its C++ function (the lead dedupes at merge with the other content area).
//
// Common deviations of this part: the C++ helpers often return what eax holds (an address of the
// quest data, of the condition block or of the mission handler vector, or such an address with
// its low byte / word replaced). Here an address is 1 (it is never NULL there), an address with
// the low WORD replaced by a world ID is the world ID, and a BOOL save result with its low byte
// cleared is 0. The extra arguments of SendQuestEventMessage (1, 0 / 0, 1 / the "too far" flags)
// are not used by the slot and are not passed. A NULL quest data the C++ writes through (it does
// not test) ends the helper with 0 here. An object the quests keep in a world layer value is its
// game ID (as the scripts' LuaMobSpawn keeps it), resolved with Game.FindObject.
public static partial class QuestScriptUtil
{
    /// <summary>
    /// QuestScript::ShowMenu with the answers of the quest's <see cref="BasicQuest.Answers"/> from
    /// <paramref name="nFirstAnswer"/> (the C++ passes &amp;m_apszAnswer[n]).
    /// </summary>
    public static int ShowMenu(PlayerCharacter pc, BasicQuest quest, string? pszText, int nFirstAnswer, int nAnswerCount,
                               QuestEventRegistration? handler) =>
        pc.ShowMenu(quest.ID, 4, pszText ?? string.Empty,
                    new ArraySegment<string>(quest.Answers, nFirstAnswer, quest.Answers.Length - nFirstAnswer),
                    nAnswerCount, handler, null, 0);

    /// <summary>
    /// QuestScript::ClearPlace: a place with the members the catch quests zero (the region 0, the
    /// position 0, no cell).
    /// </summary>
    public static NavPlace ClearPlace() => default;

    // ---------------------------------------------------------------------------------------------
    // Shared bits of the helpers below.

    /// <summary>The single answer the C++ passes as &amp;pszAnswer, 1.</summary>
    private static string[] OneAnswer(string? text) => [text ?? string.Empty];

    /// <summary>The world instance DWORD of IGObj::GetWorldID's GOBJ_POSITION (the world in the low WORD, the layer in the high WORD) for Quest::CGameServer::SpawnMonster.</summary>
    private static uint WorldInstanceOf(GameObject obj) => obj.WorldID | ((uint)obj.LayerID << 16);

    /// <summary>The catch monster's reference object ID (m_pCatchMonster-&gt;m_dwRefObjID; 0 without the block, which the original dereferences).</summary>
    private static uint CatchRefObjID(BasicQuest quest) => quest.CatchMonster?.RefObjID ?? 0;

    /// <summary>The request of an instance world for the world / layer with the fixed parameters (the player's JID, kind 6, 0, 2, 1, the duration, 60000 ms empty time, 26).</summary>
    private static QuestWorldRequest NewInstanceRequest(PlayerCharacter pc, uint dwDuration, ushort wWorldID, ushort wLayer)
    {
        QuestWorldRequest request = new() { WorldID = wWorldID, Layer = wLayer };
        request.Param.Dw0 = pc.JID;
        request.Param.B4 = 6;
        request.Param.Dw8 = 0;
        request.Param.B12 = 2;
        request.Param.B13 = 1;
        request.Param.Duration = dwDuration;
        request.Param.EmptyRemainTime = 60000;
        request.Param.B24 = 26;
        return request;
    }

    /// <summary>"fail pay quest. because don`t have QuestData : %s[%d] - >%s" (0x2000000).</summary>
    private static void LogNoQuestData(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");

    /// <summary>"fail pay quest : %s[%d] -> %s" (0x2000000).</summary>
    private static void LogPayFailed(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{unchecked((int)quest.ID)}] -> {pc.Name}");

    /// <summary>"fail pay quest. because don`t have Catch Mob : %s[%d] - >%s" (0x2000000).</summary>
    private static void LogNoCatchMob(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have Catch Mob : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");

    /// <summary>"Failed to add item to player [JID: %d]" (0x2000000); the log's result.</summary>
    private static int LogAddItemFailed(Game game, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"Failed to add item to player [JID: {unchecked((int)pc.JID)}]");

    /// <summary>Items given as the quests give them: AddItem_EXT(0, code, n, &amp;r, 0, 0, 0, 0, 0, 1, 0, 0); the WORD result.</summary>
    private static ushort AddQuestItem(Game game, PlayerCharacter pc, string? codeName, int nCount)
    {
        pc.AddItemExt(game, 0, codeName, nCount, out ushort wResult, 0, 0, 0, 0, true);
        return wResult;
    }

    /// <summary>One counted start given back (below RepeatMax), the end of the ready drops.</summary>
    private static void GiveRepeatBack(QuestCondition? cond)
    {
        if (cond != null && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
            ++cond.RepeatLeft;
    }

    /// <summary>The menu closed, COMMON_END after a pay (m_dw48C), then the spots: the common end of the talks.</summary>
    private static int EndTalk(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc, bool bPaid)
    {
        pc.TerminateMenu(game);
        if (bPaid && quest.Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return quest.UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// The pay page (3) of the talks: without quest data "don`t have QuestData"; else the pay step
    /// 1, saved, slot 65 (the NPC, 1): a failure logs "fail pay quest". True when slot 65 paid.
    /// </summary>
    private static bool PayPage(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc)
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

    // ---------------------------------------------------------------------------------------------
    // The instance requests.

    /// <summary>
    /// QuestScript::CreatePartyInstance (C127 .. C132: CQNO_RM_OLDWOMAN_6, CQNO_TQ_STONEBOARD_4,
    /// CQNO_TQ_BAEKRYOUNG_17::vf103, CQNO_TQ_ORNAMENT_4::vf103 0x8DA980, CQNO_TQ_GENERALORDER_4::vf103
    /// 0x8D5920): the instance request of a party leader for the quest's world (m_570, or
    /// <paramref name="world"/>; kind 6, 0, 2, 1, <paramref name="dwDuration"/> ms, 60000 ms empty
    /// time, 26). A start state of the leader other than 0 ends it (5: <paramref name="pszFullText"/>),
    /// as a leader without a party. Every member of the party (by JID) that can start the quest
    /// (5: the full text), has done it before or holds <paramref name="pszItem"/> (and
    /// <paramref name="pszItem2"/>; a null item: no test), is in the leader's game world (and, with
    /// <paramref name="bSameRegion"/>, in the leader's region by the low 15 bits) is marked started
    /// (Started 1, saved), added to the request and to the quest's value list of the party
    /// (AddListValue with the party's master JID), with <paramref name="bSaveTelPos"/> its position
    /// kept as the last teleport position. <paramref name="bDataFirst"/>: the member's quest data
    /// asked first and a member without one skipped; else asked after the world test and a member
    /// without one added unmarked. Then Quest::CGameServer::CreateInstanceWorld (its result not
    /// read): true.
    /// </summary>
    /// <param name="world">sQuestWorldLayer* pWorld (C128): the world / layer of the request; null: the quest's m_570.</param>
    public static bool CreatePartyInstance(Game game, BasicQuest quest, PlayerCharacter leader, uint dwDuration,
                                           string? pszFullText, string? pszItem, bool bDataFirst, string? pszItem2 = null,
                                           (ushort WorldID, ushort Layer)? world = null, bool bSaveTelPos = false,
                                           bool bSameRegion = false)
    {
        QuestWorldRequest request = NewInstanceRequest(leader, dwDuration,
            world?.WorldID ?? quest.Value570, world?.Layer ?? quest.Value570Set);
        int nState = quest.GetStartState(game, leader, 1);
        if (nState != 0)
        {
            if (nState == 5)
                leader.SendQuestEventMessage(pszFullText);
            return false;
        }
        if (leader.Party is not { } party)
            return false;
        PartyInfoSnapshot info = party.GetInfo();
        uint dwParty = info.MasterJID;
        foreach (uint dwJID in info.MemberIDs)
        {
            if (game.Quests.Server.FindPCByJID(dwJID) is not { } member)
                continue;
            QuestEntry? entry = null;
            if (bDataFirst)
            {
                entry = member.GetQuestData(quest.ID);
                if (entry == null)
                    continue;
            }
            int nMember = quest.GetStartState(game, member, 1);
            if (nMember == 5)
            {
                member.SendQuestEventMessage(pszFullText);
                continue;
            }
            if (nMember != 0)
                continue;
            if (pszItem != null && member.GetQuestAchievementCount(quest.ID) == 0 &&
                (InquireItem(game, member, pszItem, 2, -1) == 0 ||
                 (pszItem2 != null && InquireItem(game, member, pszItem2, 2, -1) == 0)))
                continue;
            NavPlace placeLeader = default;
            NavPlace placeMember = default;
            if (bSameRegion)
            {
                quest.GetObjPlace(game, leader, ref placeLeader);
                quest.GetObjPlace(game, member, ref placeMember);
            }
            ushort wMemberWorld = member.WorldID;
            if (leader.WorldID != wMemberWorld)
                continue;
            if (bSameRegion && ((placeLeader.Region.Value ^ placeMember.Region.Value) & 0x7FFF) != 0)
                continue;
            if (!bDataFirst)
                entry = member.GetQuestData(quest.ID);
            if (entry != null)
            {
                new BasicQuestData(entry.Data).Started = 1;
                member.SaveQuestNow(game, quest.ID);
            }
            request.Param.Params.Add(dwJID);
            quest.AddListValue(dwParty, dwJID);
            if (bSaveTelPos)
                member.SaveCurPosAsLastTelPosition(game.Worlds);
        }
        game.Quests.Server.CreateInstanceWorld(request);
        return true;
    }

    /// <summary>
    /// QuestScript::CreateJobInstance (group Q026, C128: slot 103 of CQNO_CH_HWAN_1_1 / 2_1,
    /// CQNO_EU_HWAN_1_1 / 2_1; group Q029, C132: CQNO_CH_HWAN_1_5 vf103 0x8F8010 / EU_HWAN_1_5 /
    /// CH_HWAN_2_5 / EU_HWAN_2_5 with <paramref name="bJobTest"/> false): the request for the
    /// quest's world (m_570) with the player's JID and the fixed parameters (kind 6, 0, 2, 1,
    /// <paramref name="dwDuration"/> ms, 60000 ms empty time, 26). A start state 5 or (with the job
    /// test) a job state other than 4 sends <paramref name="pszText"/>: false. Else
    /// Quest::CGameServer::CreateInstanceWorld (its result not read): true.
    /// </summary>
    public static bool CreateJobInstance(Game game, BasicQuest quest, PlayerCharacter pc, uint dwDuration,
                                         string? pszText, bool bJobTest = true)
    {
        QuestWorldRequest request = NewInstanceRequest(pc, dwDuration, quest.Value570, quest.Value570Set);
        int nState = quest.GetStartState(game, pc, 1);
        byte byJob = bJobTest ? pc.GetJobState() : (byte)4;
        if (nState == 5 || byJob != 4)
        {
            pc.SendQuestEventMessage(pszText);
            return false;
        }
        game.Quests.Server.CreateInstanceWorld(request);
        return true;
    }

    /// <summary>
    /// QuestScript::CreateInstanceUnchecked (group Q044, C133: slot 103 of CQNO_TQ_BAEKRYOUNG_10 / 15
    /// / 16, slot 105 of CQNO_TQ_BAEKRYOUNG_13): CreateJobInstance's request without a test (the start
    /// state is asked and not read), Quest::CGameServer::CreateInstanceWorld (its result not read):
    /// true.
    /// </summary>
    public static bool CreateInstanceUnchecked(Game game, BasicQuest quest, PlayerCharacter pc, uint dwDuration)
    {
        QuestWorldRequest request = NewInstanceRequest(pc, dwDuration, quest.Value570, quest.Value570Set);
        quest.GetStartState(game, pc, 1);
        game.Quests.Server.CreateInstanceWorld(request);
        return true;
    }

    /// <summary>
    /// QuestScript::RaiseInstance (sub_902360, C128: slot 104 of CQNO_CH_HWAN_1_1 / 1_5 / 2_1 / 2_5,
    /// CQNO_EU_HWAN_1_1 / 1_5; group Q086, C133: CQNO_TQ_BAEKRYOUNG_13 vf106 0x8E6BB0; sub_8EBDB0:
    /// CQNO_TQ_BAEKRYOUNG_14 / 16 without the world test): a player with quest data, the quest
    /// running, not teleporting and (with <paramref name="bWorldTest"/>) in the default world (1)
    /// starts the instance (the quest's CreateInstance slot, its result not read). Always 0.
    /// </summary>
    public static int RaiseInstance<TQuest>(Game game, TQuest quest, PlayerCharacter pc, bool bWorldTest = true)
        where TQuest : BasicQuest, IQuestCreateInstance
    {
        if (pc.GetQuestData(quest.ID) == null || !IsInProgress(pc, quest.ID) || pc.TeleportState != 0)
            return 0;
        if (!bWorldTest || pc.WorldID == 1)
            quest.CreateInstance(game, pc);
        return 0;
    }

    /// <summary>
    /// QuestScript::LeaderRaiseInstance (group Q081, C128: slot 104 of CQNO_TQ_BAEKRYOUNG_17 /
    /// CQNO_TQ_GENERALORDER_4): as <see cref="RaiseInstance"/> in the default world (1), then in a
    /// shared party (slot 94; else <paramref name="pszNoParty"/>) only the party leader (the master
    /// JID against the player's; else <paramref name="pszNotLeader"/>) starts the instance (the
    /// quest's CreateInstance slot). Always 0.
    /// </summary>
    public static int LeaderRaiseInstance<TQuest>(Game game, TQuest quest, PlayerCharacter pc, string? pszNotLeader,
                                                  string? pszNoParty)
        where TQuest : BasicQuest, IQuestCreateInstance
    {
        if (pc.GetQuestData(quest.ID) == null || !IsInProgress(pc, quest.ID) || pc.TeleportState != 0)
            return 0;
        if (pc.WorldID != 1)
            return 0;
        if (quest.IsInSharedParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage(pszNoParty);
            return 0;
        }
        if (pc.Party is { } party)
        {
            if (party.MasterJID != pc.JID)
            {
                pc.SendQuestEventMessage(pszNotLeader);
                return 0;
            }
            quest.CreateInstance(game, pc);
        }
        return 0;
    }

    // ---------------------------------------------------------------------------------------------
    // The catch quests.

    /// <summary>
    /// QuestScript::CatchTimerTick (event 14, slot 32, group Q075: CQNO_EU_EASTEU_11_1 / 17_1, C127;
    /// <paramref name="bClearTimeLimit"/>: CQNO_TQ_FINDTHIEF_2 / the CQNO_EU_EASTEU_5 shape;
    /// <paramref name="byResendEvery"/> 5: CQNO_TQ_BAEKRYOUNG_4 vf32 0x8E0640): the fetch countdown
    /// (MissionMask) and the catch seconds (RemainTime) counted down. At 0 <paramref name="pszEnd"/>,
    /// the COS deleted (a missing one logs "don`t have Catch Mob"), W0A 5, (the time limit 0, 0), the
    /// status 1 (1, 1) and slot 69; at 10 / 5 seconds <paramref name="psz10"/> / <paramref name="psz5"/>.
    /// The time limit is resent every <paramref name="byResendEvery"/> seconds; the last save's
    /// result. 0 without quest data.
    /// </summary>
    /// <remarks>With no catch time the original returns the quest data's address (1 here) or the save's result with AL cleared (0).</remarks>
    public static int CatchTimerTick(Game game, BasicQuest quest, PlayerCharacter pc, string? pszEnd, string? psz10,
                                     string? psz5, bool bClearTimeLimit = false, byte byResendEvery = 10)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        int nResult = 1;
        BasicQuestData data = new(entry.Data);
        if (data.MissionMask != 0)
        {
            --data.MissionMask;
            pc.SaveQuestNow(game, quest.ID);
            nResult = 0;
        }
        if (data.RemainTime == 0)
            return nResult;
        byte byLeft = --data.RemainTime;
        if (byLeft == 0)
        {
            pc.SendQuestEventMessage(pszEnd);
            if (!pc.SearchHaveCatchMob(CatchRefObjID(quest)))
                LogNoCatchMob(game, quest, pc);
            pc.DeleteCatchCos(game, CatchRefObjID(quest));
            data.W0A = 5;
            if (bClearTimeLimit)
                pc.UpdateQuestTimeLimit(game, quest.ID, 0, 0, 0);
            pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
            quest.CheckComplete(game, pc, 0, 0, null, 0);
        }
        else if (byLeft == 10)
        {
            pc.SendQuestEventMessage(psz10);
        }
        else if (byLeft == 5)
        {
            pc.SendQuestEventMessage(psz5);
        }
        byte byTime = data.RemainTime;
        if (byTime % byResendEvery == 0)
            pc.UpdateQuestTimeLimit(game, quest.ID, (uint)(byTime / 60), (uint)(byTime % 60), 0);
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::CatchOnEvent25 (event 25, slot 39, group Q038: CQNO_EU_EASTEU_11_1 / 17_1, C127;
    /// <paramref name="bClearTimeOnLost"/>: CQNO_TQ_FINDTHIEF_2): the COS gone. <paramref name="other"/>
    /// a player (the catch handed in): with the COS it is deleted, W0A 5, the time 0, saved, the time
    /// limit 0, the status 1 and slot 69, then <paramref name="pszPC"/>. <paramref name="other"/> the
    /// COS <paramref name="pszCOS"/> (it died): deleted, <paramref name="pszLost"/>, W0A 5 (the time
    /// cleared only with <paramref name="bClearTimeOnLost"/>), slot 69, the time limit 0, the status
    /// 1, saved. The failing check's result (0) or the last call's.
    /// </summary>
    public static int CatchOnEvent25(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? other, string? pszCOS,
                                     string? pszPC, string? pszLost, bool bClearTimeOnLost = false)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry || other == null)
            return 0;
        if (other.IsPlayer)
        {
            if (!pc.SearchHaveCatchMob(CatchRefObjID(quest)))
                return 0;
            pc.DeleteCatchCos(game, CatchRefObjID(quest));
            BasicQuestData data = new(entry.Data);
            data.W0A = 5;
            data.RemainTime = 0;
            pc.SaveQuestNow(game, quest.ID);
            pc.UpdateQuestTimeLimit(game, quest.ID, 0, 0, 0);
            pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
            quest.CheckComplete(game, pc, 0, 0, null, 0);
            return pc.SendQuestEventMessage(pszPC) ? 1 : 0;
        }
        if (!other.IsCos)
            return 0;
        int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(other) ?? string.Empty, pszCOS ?? string.Empty);
        if (nResult != 0)
            return nResult;
        pc.DeleteCatchCos(game, CatchRefObjID(quest));
        pc.SendQuestEventMessage(pszLost);
        BasicQuestData lost = new(entry.Data);
        lost.W0A = 5;
        if (bClearTimeOnLost)
            lost.RemainTime = 0;
        quest.CheckComplete(game, pc, 0, 0, null, 0);
        pc.UpdateQuestTimeLimit(game, quest.ID, 0, 0, 0);
        pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::ResendCatchTime (sub_8BA940, C127; slot 42 of CQNO_EU_EASTEU_14_1 / CQNO_EU_IVY_1 /
    /// CQNO_CA_GORIA_6 / CQNO_EU_GENERAL_1): event 30 of a running quest (1 / 7 / 8) while the timed
    /// step runs (W0A 10): the time left resent (UpdateQuestTimeLimit). The third status read when
    /// not running, 0 without quest data, 1 (the original: the data's address) another step, else
    /// the call's result.
    /// </summary>
    public static int ResendCatchTime(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        if (pc.GetQuestStatus(quest.ID) != 1 && pc.GetQuestStatus(quest.ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(quest.ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.W0A != 10)
            return 1;
        return pc.UpdateQuestTimeLimit(game, quest.ID, (uint)(data.RemainTime / 60), (uint)(data.RemainTime % 60), 0) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::CatchRaiseOnce (slot 1 CheckRaise of the catch quests, C131: CQNO_EU_EASTEU_17_1
    /// vf01 0x8B1C30, CQNO_TQ_BAEKRYOUNG_4 vf01 0x8E1030): the item <paramref name="pszItem"/> used,
    /// with quest data and the reference monster <paramref name="pszMob"/> (missing: assert, 0). A
    /// held COS sends <paramref name="pszHeld"/>, a running countdown (MissionMask)
    /// <paramref name="pszBusy"/>, no selected target UIIT_SKILL_USE_FAIL_NONESELECTETARGET, a target
    /// beyond 300 UIIT_MSG_QUEST_ERR_TOO_FAR_FROM_CATCH_MONSTER, one that is not
    /// <paramref name="pszMob"/> <paramref name="pszNotCatchable"/> (all 0). Status 7 or 1: rand() %
    /// 101 below 50 (below 50 - 3 x the level difference when the catch monster is below the
    /// player); a hit traps the target (REH_OnTrapped 0), spawns the catch COS (m_pCatchMonster,
    /// kind 2, the player its owner) at the trap place and gives <paramref name="bySeconds"/> (W0A
    /// 10, saved, the time limit, slot 69); a miss sends <paramref name="pszMissed"/>. Then
    /// SendQuestCatchMobResult (1 hit / 2 miss): 1. A failing trap / spawn returns 0.
    /// </summary>
    /// <param name="dwFarArg2">The second argument of the "too far" message (not used by the C# slot).</param>
    /// <param name="dwFarArg3">The third argument of the "too far" message (not used by the C# slot).</param>
    /// <remarks>
    /// The m_byArg of the catch monster is not passed to SpawnCatchCOSForCatchQuest (the C# slot takes
    /// the COS only). A target that is not a monster answers the trap with 0 (CGObjChar's slot 184).
    /// </remarks>
    public static int CatchRaiseOnce(Game game, BasicQuest quest, PlayerCharacter pc, object? item, string pszItem,
                                     string pszMob, string? pszHeld, string? pszBusy, string? pszNotCatchable,
                                     string? pszMissed, byte bySeconds, uint dwFarArg2, uint dwFarArg3)
    {
        _ = dwFarArg2;
        _ = dwFarArg3;
        if (QuestServer.CompareText(pszItem, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0)
            return 0;
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        if (game.RefData.FindRefObjByCodeName(pszMob) == null)
        {
            Diagnostics.AssertFail("QuestScript::CatchRaiseOnce: no " + pszMob);
            return 0;
        }
        if (pc.SearchHaveCatchMob(CatchRefObjID(quest)))
        {
            pc.SendQuestEventMessage(pszHeld);
            return 0;
        }
        if (new BasicQuestData(entry.Data).MissionMask != 0)
        {
            pc.SendQuestEventMessage(pszBusy);
            return 0;
        }
        if (pc.Relations.FirstTarget is not { } target)
        {
            pc.SendQuestEventMessage("UIIT_SKILL_USE_FAIL_NONESELECTETARGET");
            return 0;
        }
        NavPlace placePlayer = default;
        NavPlace placeTarget = default;
        quest.GetObjPlace(game, pc, ref placePlayer);
        quest.GetObjPlace(game, target, ref placeTarget);
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 300))
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_TOO_FAR_FROM_CATCH_MONSTER");
            return 0;
        }
        if (!pc.IsCatchMob(pszMob))
        {
            pc.SendQuestEventMessage(pszNotCatchable);
            return 0;
        }
        if (pc.GetQuestStatus(quest.ID) != 7 && pc.GetQuestStatus(quest.ID) != 1)
            return 0;
        int nRoll = game.Quests.Server.Rand() % 101;
        int nLevelDiff = (quest.CatchMonster?.Level ?? 0) - pc.Level;
        bool bHit = nLevelDiff < 0 ? nRoll < 50 - 3 * nLevelDiff : nRoll < 50;
        byte byResult;
        if (bHit)
        {
            byResult = 1;
            if (pc.Relations.FirstTarget is not { } trapped)
                return 0;
            if (trapped is not MonsterObject mob || mob.REH_OnTrapped(0, out NavPlace place, out _) != 1)
                return 0;
            QuestCatchMonster? pCatch = quest.CatchMonster;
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
            pc.UpdateQuestTimeLimit(game, quest.ID, (uint)(bySeconds / 60), (uint)(bySeconds % 60), 0);
            quest.CheckComplete(game, pc, 0, 0, null, 0);
        }
        else
        {
            pc.SendQuestEventMessage(pszMissed);
            byResult = 2;
        }
        pc.SendQuestCatchMobResult(quest.ID, byResult);
        return 1;
    }

    /// <summary>
    /// QuestScript::InstanceCatchTick (sub_8EC2B0, C133; slot 32 of CQNO_TQ_BAEKRYOUNG_14 / 16): event
    /// 14 in the quest's world (m_570): the fetch countdown (MissionMask) and the catch seconds
    /// counted down; at 0 the COS is deleted (a missing one logs "don`t have Catch Mob"), the status
    /// 1 (1, 1) and slot 69. The last save's result; 0 without quest data.
    /// </summary>
    /// <remarks>
    /// Another world: the original returns the world ID in AX of an address (the world ID here). No
    /// catch time: the address or the save's result with AL cleared (1 / 0 here).
    /// </remarks>
    public static int InstanceCatchTick(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        ushort wWorld = pc.WorldID;
        if (wWorld != quest.Value570)
            return wWorld;
        int nResult = 1;
        BasicQuestData data = new(entry.Data);
        if (data.MissionMask != 0)
        {
            --data.MissionMask;
            pc.SaveQuestNow(game, quest.ID);
            nResult = 0;
        }
        if (data.RemainTime == 0)
            return nResult;
        if (--data.RemainTime == 0)
        {
            if (!pc.SearchHaveCatchMob(CatchRefObjID(quest)))
                LogNoCatchMob(game, quest, pc);
            pc.DeleteCatchCos(game, CatchRefObjID(quest));
            pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
            quest.CheckComplete(game, pc, 0, 0, null, 0);
        }
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::InstanceCatchLost (sub_8EC3E0, C133; slot 39 of CQNO_TQ_BAEKRYOUNG_14 / 16): event
    /// 25, the COS <paramref name="pszCOS"/> gone (<paramref name="other"/> a COS of that code name):
    /// deleted, the catch time 0, slot 69, the time limit 0, the status 1 (1, 1), saved. The failing
    /// check's result, else SaveQuestNow's.
    /// </summary>
    public static int InstanceCatchLost(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? other, string? pszCOS)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        if (other == null || !other.IsCos)
            return 0;
        int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(other) ?? string.Empty, pszCOS ?? string.Empty);
        if (nResult != 0)
            return nResult;
        pc.DeleteCatchCos(game, CatchRefObjID(quest));
        new BasicQuestData(entry.Data).RemainTime = 0;
        quest.CheckComplete(game, pc, 0, 0, null, 0);
        pc.UpdateQuestTimeLimit(game, quest.ID, 0, 0, 0);
        pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::InstanceCatchRespawn (sub_8EC4C0, C133; slot 42 of CQNO_TQ_BAEKRYOUNG_14 / 16):
    /// event 30 of a running quest (1 / 7 / 8) with Started 2 in the quest's world (m_570): a player
    /// without a catch COS (else an assert) gets one: the catch monster spawned at the player's place
    /// (kind 2, angle 0, radius 5, the player as owner) and made the player's COS, then the time left
    /// resent.
    /// </summary>
    /// <remarks>
    /// Returns: the third status read, 0 without quest data, 1 (the original: the address) when not
    /// started, the world ID in another world (the original: in AX of an address), 0 after the assert
    /// or a failed spawn, else the time limit call's result. m_byArg is not passed to the COS slot.
    /// </remarks>
    public static int InstanceCatchRespawn(Game game, BasicQuest quest, PlayerCharacter pc)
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
        if (new BasicQuestData(entry.Data).Started != 2)
            return 1;
        ushort wWorld = pc.WorldID;
        if (wWorld != quest.Value570)
            return wWorld;
        if (pc.SearchHaveCatchMob(CatchRefObjID(quest)))
        {
            Diagnostics.AssertFail("QuestScript::InstanceCatchRespawn: the catch COS is there " + quest.CodeName);
            return 0;
        }
        NavPlace place = ClearPlace();
        quest.GetObjPlace(game, pc, ref place);
        QuestCatchMonster? pCatch = quest.CatchMonster;
        NpcObject? cos = game.Quests.Server.SpawnMonster(WorldInstanceOf(pc), 2, unchecked((int)(pCatch?.RefObjID ?? 0)),
                                                          pCatch?.AI ?? 0, place, 0, 5.0f, pc, 0);
        if (cos == null)
            return 0;
        if (!pc.SpawnCatchCosForCatchQuest(cos))
            return 0;
        BasicQuestData data = new(entry.Data);
        return pc.UpdateQuestTimeLimit(game, dwID, (uint)(data.RemainTime / 60), (uint)(data.RemainTime % 60), 0) ? 1 : 0;
    }

    // ---------------------------------------------------------------------------------------------
    // The timed item quests.

    /// <summary>
    /// QuestScript::HandInTimedItem (event 25, slot 39, group Q041: CQNO_EU_EASTEU_14_1 /
    /// CQNO_EU_IVY_1, C127; CQNO_CA_GORIA_6): <paramref name="other"/> a player and the player holds
    /// <paramref name="pszItem"/>: every stack of it removed, W0A <paramref name="wStep"/>, the time
    /// <paramref name="byTime"/>, the time limit 0, the status 1 (1, 1), saved, slot 69, then
    /// <paramref name="pszText"/>. The failing check's result (0), else the message's.
    /// </summary>
    public static int HandInTimedItem(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? other, string pszItem,
                                      string? pszText, ushort wStep = 5, byte byTime = 0)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        if (other == null || !other.IsPlayer)
            return 0;
        int nResult = InquireItem(game, pc, pszItem, 2, -1);
        if (nResult == 0)
            return nResult;
        QuestTemplates.RemoveItems(game, pc, pszItem);
        BasicQuestData data = new(entry.Data);
        data.W0A = wStep;
        data.RemainTime = byTime;
        pc.UpdateQuestTimeLimit(game, quest.ID, 0, 0, 0);
        pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
        pc.SaveQuestNow(game, quest.ID);
        quest.CheckComplete(game, pc, 0, 0, null, 0);
        return pc.SendQuestEventMessage(pszText) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::TryTimedItemDrop (event 29, slot 41: CQNO_EU_EASTEU_14_1 (group Q077 with
    /// CQNO_CA_GORIA_6), CQNO_EU_IVY_1, C127; CQNO_EU_GENERAL_1 vf41 0x8B8520 with
    /// <paramref name="pszRunning"/> null, C132): <paramref name="other"/> the killed monster. Quest
    /// data, the status 7 or 1, <paramref name="other"/> <paramref name="pszMob"/>; without a free
    /// slot <paramref name="pszNoSlot"/>, with the timer running <paramref name="pszRunning"/>. The
    /// chance: rand() % 101 below 50 less 3 per level the catch monster is above the player. A hit
    /// gives one <paramref name="pszItem"/> (a WORD result other than 1: an assert, 0),
    /// <paramref name="bySeconds"/> and W0A 10, the time limit, slot 69, the monster's REH_OnTrapped
    /// (<paramref name="nKind"/>) and <paramref name="pszHit"/> (null: none); a miss
    /// <paramref name="pszMiss"/>. Then saved. The failing check's result, the message's, or
    /// SaveQuestNow's.
    /// </summary>
    /// <remarks>A killed object that is not a monster answers REH_OnTrapped with 0 (CGObjChar's slot 184).</remarks>
    public static int TryTimedItemDrop(Game game, BasicQuest quest, PlayerCharacter pc, int nKind, GameObject? other,
                                       string pszMob, string pszItem, byte bySeconds, string? pszNoSlot, string? pszRunning,
                                       string? pszMiss, string? pszHit)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        if (pc.GetQuestStatus(quest.ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(quest.ID);
            if (byStatus != 1)
                return byStatus;
        }
        int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(other) ?? string.Empty, pszMob);
        if (nResult != 0)
            return nResult;
        if (pc.FindEmptySlotNum(0, out _) == 0)
            return pc.SendQuestEventMessage(pszNoSlot) ? 1 : 0;
        BasicQuestData data = new(entry.Data);
        if (pszRunning != null && data.RemainTime != 0)
            return pc.SendQuestEventMessage(pszRunning) ? 1 : 0;
        int nRoll = game.Quests.Server.Rand() % 101;
        int nLevelDiff = (quest.CatchMonster?.Level ?? 0) - pc.Level;
        if (nLevelDiff < 0)
            nLevelDiff = 0;
        if (nRoll < 50 - 3 * nLevelDiff)
        {
            if (AddQuestItem(game, pc, pszItem, 1) != 1)
            {
                Diagnostics.AssertFail("QuestScript::TryTimedItemDrop: " + pszItem);
                return 0;
            }
            data.RemainTime = bySeconds;
            data.W0A = 10;
            pc.UpdateQuestTimeLimit(game, quest.ID, 0, bySeconds, 0);
            quest.CheckComplete(game, pc, 0, 0, null, 0);
            if (other is MonsterObject mob)
                mob.REH_OnTrapped(unchecked((uint)nKind), out _, out _);
            if (pszHit != null)
                pc.SendQuestEventMessage(pszHit);
        }
        else
        {
            pc.SendQuestEventMessage(pszMiss);
        }
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::TimedItemTick (group Q079, C132: slot 32 of CQNO_EU_GENERAL_1 vf32 0x8B7C40 and
    /// CQNO_CA_GORIA_6 vf32 0x8C1220): event 14 of the timed item quests: with quest data and
    /// seconds left, one second off; at 0 <paramref name="pszItem"/> removed, the status 1 (1, 1),
    /// the time limit 0, <paramref name="pszOver"/>, W0A 5 and slot 69; at 10 / 5 the warnings
    /// <paramref name="psz10"/> / <paramref name="psz5"/>. Every tenth second the time limit resent;
    /// then saved. 0 without quest data or time left, else SaveQuestNow's low byte.
    /// </summary>
    public static int TimedItemTick(Game game, BasicQuest quest, PlayerCharacter pc, string pszItem, string? pszOver,
                                    string? psz10, string? psz5)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime == 0)
            return 0;
        byte byLeft = --data.RemainTime;
        if (byLeft == 0)
        {
            QuestTemplates.RemoveItems(game, pc, pszItem);
            pc.UpdateQuestStatus(game, quest.ID, 1, true, true);
            pc.UpdateQuestTimeLimit(game, quest.ID, 0, 0, 0);
            pc.SendQuestEventMessage(pszOver);
            data.W0A = 5;
            quest.CheckComplete(game, pc, 0, 0, null, 0);
        }
        else if (byLeft == 10)
        {
            pc.SendQuestEventMessage(psz10);
        }
        else if (byLeft == 5)
        {
            pc.SendQuestEventMessage(psz5);
        }
        byte byTime = data.RemainTime;
        if (byTime % 10 == 0)
            pc.UpdateQuestTimeLimit(game, quest.ID, (uint)(byTime / 60), (uint)(byTime % 60), 0);
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::ClearTimeBar (sub_8C8770, C131; slot 37 of CQNO_CA_WAREHOUSE_1 / 3, CQNO_EU_EASTEU_1
    /// / 19, CQNO_EU_IVY_2, CQNO_RM_OLDWOMAN_5, CQNO_CH_HWAN_2_4, CQNO_EU_HWAN_2_4): event 23: the time
    /// bar (RemainTime) cleared and saved; SaveQuestNow's result. A missing quest data asserts (0
    /// here; the original then writes to address 4).
    /// </summary>
    public static int ClearTimeBar(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
        {
            Diagnostics.AssertFail("QuestScript::ClearTimeBar: no quest data " + quest.CodeName);
            return 0;
        }
        new BasicQuestData(entry.Data).RemainTime = 0;
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::TimeBarItemRoll: event 24 counts the time bar (RemainTime) down and saves it. At
    /// 0 a roll (rand() % 101 at most <paramref name="nChance"/>, with <paramref name="bAtLeast"/> at
    /// least it; -1: always) gives one <paramref name="pszItem"/> (a WORD result 1 then slot 69) or
    /// sends <paramref name="pszMiss"/>. 0 without quest data; an idle bar 0 (the original: the
    /// data's address with AL cleared); else the last call's result.
    /// </summary>
    /// <remarks>The original passes the item's address as slot 69's unread fifth argument; 0 here.</remarks>
    public static int TimeBarItemRoll(Game game, BasicQuest quest, PlayerCharacter pc, int nChance, string pszItem,
                                      string? pszMiss, bool bAtLeast = false)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        byte byLeft = data.RemainTime;
        if (byLeft == 0)
            return 0;
        data.RemainTime = (byte)(byLeft - 1);
        int nResult = pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
        if (data.RemainTime != 0)
            return nResult;
        bool bHit = true;
        if (nChance >= 0)
        {
            int nRoll = game.Quests.Server.Rand() % 101;
            bHit = bAtLeast ? nRoll >= nChance : nRoll <= nChance;
        }
        if (bHit)
        {
            bool bAdded = pc.AddItemExt(game, 0, pszItem, 1, out ushort wResult, 0, 0, 0, 0, true);
            nResult = bAdded ? 1 : 0;
            if (wResult == 1)
                nResult = quest.CheckComplete(game, pc, 0, 0, null, 0);
        }
        else
        {
            nResult = pc.SendQuestEventMessage(pszMiss) ? 1 : 0;
        }
        return nResult;
    }

    // ---------------------------------------------------------------------------------------------
    // Event 5 / 26 helpers.

    /// <summary>
    /// QuestScript::SaveThenEvent05 (sub_8E15E0, C127; slot 23 of CQNO_TQ_BAEKRYOUNG_4 /
    /// CQNO_TQ_FINDTHIEF_2): a player (<paramref name="other"/>) with quest data has it saved, then
    /// CBasicQuest::OnEvent05 (<paramref name="baseOnEvent05"/>: pass <c>base.OnEvent05</c>); its
    /// result.
    /// </summary>
    public static int SaveThenEvent05(Game game, BasicQuest quest, GameObject? obj, int nEvent, int nKind, object? other,
                                      QuestEventSlot baseOnEvent05)
    {
        if (other is PlayerCharacter pc && pc.GetQuestData(quest.ID) != null)
            pc.SaveQuestNow(game, quest.ID);
        return baseOnEvent05(game, obj, nEvent, nKind, other);
    }

    /// <summary>
    /// QuestScript::StampDayThenEvent05 (sub_8B5F90, C131; slot 23 of CQNO_EU_EASTEU_21,
    /// CQNO_TQ_ORNAMENT_4, CQNO_EU_IVY_3, CQNO_TQ_BAEKRYOUNG_17, CQNO_CA_GORIA_7,
    /// CQNO_TQ_GENERALORDER_4): event 5 (the player <paramref name="other"/>): with quest data the
    /// game day in By09, saved; then CBasicQuest::OnEvent05 (<paramref name="baseOnEvent05"/>) and
    /// its result.
    /// </summary>
    public static int StampDayThenEvent05(Game game, BasicQuest quest, GameObject? obj, int nEvent, int nKind, object? other,
                                          QuestEventSlot baseOnEvent05)
    {
        if (other is PlayerCharacter pc && pc.GetQuestData(quest.ID) is { } entry)
        {
            new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
            pc.SaveQuestNow(game, quest.ID);
        }
        return baseOnEvent05(game, obj, nEvent, nKind, other);
    }

    /// <summary>
    /// QuestScript::KeepEvent26Value (sub_8E3FB0, C127 CQNO_RM_OLDWOMAN_6::OnEvent26; slot 43 of the
    /// instance quests): event 26's DWORD value (the fourth argument, <paramref name="value"/>) kept
    /// in the quest data when W0A and W0C are both 0: the high WORD in W0A, the low WORD in W0C, then
    /// saved. The save's result; 1 (the original: the data's address) when a value is kept already.
    /// </summary>
    /// <remarks>
    /// The original reads the value from the IGObj* slot of the argument; here a boxed uint / int /
    /// ushort / byte (another object: 0). A missing quest data (the original writes through NULL)
    /// answers 0.
    /// </remarks>
    public static int KeepEvent26Value(Game game, BasicQuest quest, PlayerCharacter pc, object? value)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.W0A != 0 || data.W0C != 0)
            return 1;
        uint dwValue = value switch
        {
            uint u => u,
            int n => unchecked((uint)n),
            ushort w => w,
            byte b => b,
            _ => 0,
        };
        data.W0A = (ushort)(dwValue >> 16);
        data.W0C = (ushort)(dwValue & 0xFFFF);
        return pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::RestartThenEvent05 (C133; CQNO_TQ_BAEKRYOUNG_14 vf23 0x8E8C80, CQNO_TQ_BAEKRYOUNG_16
    /// vf23 0x8EC220 with <paramref name="bStartAgain"/>): a dropped quest (6) never started starts
    /// again (slot 61), saved, CBasicQuest::OnEvent05 (<paramref name="baseOnEvent05"/>); with
    /// <paramref name="bStartAgain"/> started again; then the instance (EnterInstance, slot 104) and
    /// its result.
    /// </summary>
    /// <remarks>The original does not test the quest data for NULL; without it (or the player) 0 here.</remarks>
    public static int RestartThenEvent05<TQuest>(Game game, TQuest quest, GameObject? obj, int nEvent, int nKind, object? other,
                                                 bool bStartAgain, QuestEventSlot baseOnEvent05)
        where TQuest : BasicQuest, IQuestEnterInstance
    {
        if (other is not PlayerCharacter pc || pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        byte byStatus = pc.GetQuestStatus(quest.ID);
        if (new BasicQuestData(entry.Data).Started == 0 && byStatus == 6)
            quest.StartQuest(game, pc);
        pc.SaveQuestNow(game, quest.ID);
        baseOnEvent05(game, obj, nEvent, nKind, other);
        if (bStartAgain)
            quest.StartQuest(game, pc);
        return quest.EnterInstance(game, pc);
    }

    // ---------------------------------------------------------------------------------------------
    // The Hwan / instance talks and timers.

    /// <summary>
    /// QuestScript::HwanItemTalk (group Q104, C128: slot 22 of CQNO_CH_HWAN_2_1 / CQNO_EU_HWAN_2_1;
    /// group Q088, C132: CQNO_CH_HWAN_1_1 vf22 0x8F27E0 / CQNO_EU_HWAN_1_1 vf22 0x8FA490 with
    /// <paramref name="pszItem"/> null; group Q028, C132: CQNO_CH_HWAN_1_5 vf22 0x8F7A00 / EU_HWAN_1_5 /
    /// CH_HWAN_2_5 / EU_HWAN_2_5 with <paramref name="pszCannotText"/> / <paramref name="pszPayItem"/>):
    /// the talk of the single NPC (handler 0). Kind 0: status 4 the progress page 1; running with a
    /// reward the reward window at once (page 3), else the "cannot" text with the answer
    /// <paramref name="pszCannotAnswer"/> (page 0); status 2 the reward window. Kind 1: the spots.
    /// Kind 2, status 4: page 1 accepts (the answer 5) with a free slot (else the fail text):
    /// <paramref name="nCount"/> x <paramref name="pszItem"/> given (a failed AddItem_EXT is logged
    /// and ends), the quest started and the accept text; page 2 closes. Kind 2 otherwise: page 0
    /// (page 2 after) with the answer 5 closes, marks the teleport position and enters the instance
    /// (the quest's EnterInstance, slot 104), page 2 only closes the menu, page 3 pays (slot 65 with
    /// 1; <paramref name="pszPayItem"/> removed after a pay); then the menu closed, COMMON_END after a
    /// pay (m_dw48C) and the spots.
    /// </summary>
    /// <remarks>The binary returns void: the last call's result here (or the status / kind / page values the binary leaves).</remarks>
    public static int HwanItemTalk<TQuest>(Game game, TQuest quest, GameObject? npc, int nKind, PlayerCharacter pc,
                                           string? pszItem, int nCount, string? pszCannotAnswer,
                                           string? pszCannotText = null, string? pszPayItem = null)
        where TQuest : BasicQuest, IQuestEnterInstance
    {
        if (quest.Ready == 0)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext menu = pc.Menu;
        pc.GetQuestData(dwID);
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
            {
                menu.Page = 1;
                return ShowMenu(pc, quest, quest.TalkProgress, 1, 2, handler);
            }
            if (IsInProgress(pc, dwID))
            {
                if (quest.HasReward(game, pc) != 0)
                {
                    menu.Page = 3;
                    return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
                }
                menu.Page = 0;
                return ShowMenu(pc, dwID, pszCannotText ?? quest.TalkCannot, OneAnswer(pszCannotAnswer), 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(dwID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)menu.Page - 2);
                pc.TerminateMenu(game);
                return quest.UpdateSpots(game, pc, npc);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, handler);
            if (pszItem != null)
            {
                if (pc.FindEmptySlotNum(0, out _) == 0)
                    return ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
                if (AddQuestItem(game, pc, pszItem, nCount) != 1)
                    return LogAddItemFailed(game, pc);
            }
            int nResult = pc.PrepareQuestData(game, dwID);
            if (nResult != 1)
                return nResult;
            quest.StartQuest(game, pc);
            return ShowMenu(pc, quest, quest.TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                pc.TerminateMenu(game);
                if (dwResponse == 5)
                {
                    pc.SaveCurPosAsLastTelPosition(game.Worlds);
                    quest.EnterInstance(game, pc);
                }
                break;
            }
            case 2:
                pc.TerminateMenu(game);
                return 0;
            case 3:
                if (PayPage(game, quest, pc, npc))
                {
                    if (pszPayItem != null)
                        QuestTemplates.RemoveItems(game, pc, pszPayItem);
                    bPaid = true;
                }
                break;
        }
        return EndTalk(game, quest, pc, npc, bPaid);
    }

    /// <summary>
    /// QuestScript::WakeLayerSoldier (C128 CQNO_CH_HWAN_2_1 vf41 0x9024D0, C132 CQNO_EU_HWAN_2_1 vf41
    /// 0x9081E0): event 29 (the player, the killed monster <paramref name="mob"/>): with quest data
    /// and the status 7 or 1, for <paramref name="mobs"/>[i] (the first two) the object kept in the
    /// world layer value <paramref name="layers"/>[i] (its low DWORD) gets ActivateAI(0) and a new
    /// timer handler (<paramref name="newTimer"/>: the quest's OnTimer_Second; kind 1, event 31, once
    /// after 10000 ms). AddHandler's result, else the last value the original computed (0 without
    /// quest data, the status, the compare, 1 for the layer value's address without an object).
    /// </summary>
    /// <remarks>The layer value keeps the object's game ID (the original: its pointer). An object that is not a monster gets no ActivateAI (the IGObj stub).</remarks>
    public static int WakeLayerSoldier(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? mob,
                                       IReadOnlyList<string> mobs, IReadOnlyList<string> layers,
                                       Func<GameEventHandler> newTimer)
    {
        if (pc.GetQuestData(quest.ID) == null)
            return 0;
        if (pc.GetQuestStatus(quest.ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(quest.ID);
            if (byStatus != 1)
                return byStatus;
        }
        string code = BasicQuest.CodeNameOf(mob) ?? string.Empty;
        int i = 0;
        for (;;)
        {
            int nResult = QuestServer.CompareText(code, mobs[i]);
            if (nResult == 0)
                break;
            if (++i >= 2)
                return nResult;
        }
        uint dwSoldier = pc.GetWorldLayerDataLow(layers[i]);
        if (dwSoldier == 0 || game.FindObject(dwSoldier) is not { } soldier)
            return 1;
        (soldier as MonsterObject)?.ActivateAI(false);
        GameEventHandler timer = newTimer();
        timer.SetTimer(10000, 0);
        return soldier.EventHandlers.AddHandler(1, 31, timer, null);
    }

    /// <summary>
    /// QuestScript::ResendInstanceTime (sub_908350, C132; slot 42 of CQNO_CH_HWAN_1_1 / 2_1 and
    /// CQNO_EU_HWAN_1_1 / 2_1): event 30 of a running quest (1 / 7 / 8) whose instance runs (Started
    /// 2) while the player is in the instance world (m_570): the time left resent
    /// (UpdateQuestTimeLimit, RemainTime as minutes / seconds).
    /// </summary>
    /// <remarks>Returns the third status read, 0 without quest data, 1 (the address) when not started, the world ID in another world (the original: in AX of an address), else the call's result.</remarks>
    public static int ResendInstanceTime(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        if (pc.GetQuestStatus(quest.ID) != 1 && pc.GetQuestStatus(quest.ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(quest.ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.Started != 2)
            return 1;
        ushort wWorld = pc.WorldID;
        if (wWorld != quest.Value570)
            return wWorld;
        return pc.UpdateQuestTimeLimit(game, quest.ID, (uint)(data.RemainTime / 60), (uint)(data.RemainTime % 60), 0) ? 1 : 0;
    }

    /// <summary>
    /// QuestScript::CountDownInWorld (sub_90B300, C132; slot 32 of CQNO_CH_HWAN_1_1, CQNO_EU_HWAN_2_1,
    /// CQNO_EU_HWAN_2_5; sub_9055D0: CQNO_CH_HWAN_1_5 / 2_5, CQNO_EU_HWAN_1_5 with
    /// <paramref name="pszTick"/>; C133 CQNO_EU_HWAN_1_1 vf32 0x8FAA00 with <paramref name="bTick5"/>
    /// false): event 14 in the quest's instance world (m_570): a set mission mask and the seconds
    /// left are each counted down by one and saved; with <paramref name="pszTick"/> the seconds left
    /// 0, 10 (or 5) after the count send it. 0 without quest data; the world ID in another world;
    /// else the last save's result (an idle timer: the earlier value with AL replaced by the 0 time).
    /// </summary>
    public static int CountDownInWorld(Game game, BasicQuest quest, PlayerCharacter pc, string? pszTick = null, bool bTick5 = true)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        ushort wWorld = pc.WorldID;
        int nResult = wWorld;
        if (wWorld != quest.Value570)
            return nResult;
        BasicQuestData data = new(entry.Data);
        if (data.MissionMask != 0)
        {
            --data.MissionMask;
            nResult = pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
        }
        byte byTime = data.RemainTime;
        nResult = (nResult & ~0xFF) | byTime;
        if (byTime != 0)
        {
            byte byLeft = (byte)(byTime - 1);
            data.RemainTime = byLeft;
            if (pszTick != null && (byLeft == 0 || byLeft == 10 || (bTick5 && byLeft == 5)))
                pc.SendQuestEventMessage(pszTick);
            nResult = pc.SaveQuestNow(game, quest.ID) ? 1 : 0;
        }
        return nResult;
    }

    /// <summary>
    /// QuestScript::HwanKillMissions (sub_8F7E70, C132; slot 24 of CQNO_CH_HWAN_1_5 / 2_5 and
    /// CQNO_EU_HWAN_1_5 / 2_5): event 4 of the Hwan instance quests: with quest data the result info
    /// cleared, then the kill missions (kind 2) while the player's body mode is 1: a counted kill
    /// marks the missions (100), saved, slot 69 (no mission test) and the result of mission kind 4.
    /// 0 without quest data, the body mode when it is not 1, else 1 (the original: the handler
    /// vector's address).
    /// </summary>
    public static int HwanKillMissions(Game game, BasicQuest quest, PlayerCharacter pc, int nEvent, int nKind, GameObject? mob)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        pc.SetEventResultInfo(quest.ID, 0, 0);
        for (int n = 0; n < quest.MissionHandlerList.Count; ++n)
        {
            QuestMission mission = quest.Missions[n];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            byte byMode = pc.BodyMode;
            if (byMode != 1)
                return byMode;
            if (quest.MissionHandlerList[n].OnEvent(game, mission, pc, nEvent, nKind, mob) == 0)
                continue;
            new BasicQuestData(entry.Data).MissionMask = 100;
            pc.SaveQuestNow(game, quest.ID);
            quest.CheckComplete(game, pc, 0, 1, null, 0);
            quest.UpdateMissionResult(game, pc, 4, mission.Index, 1);
        }
        return 1;
    }

    /// <summary>
    /// QuestScript::PartyGatherMissions (sub_8B73B0, C135; slot 24 of CQNO_EU_FERRY2_1 and
    /// CQNO_EU_GENERAL_2): event 4: the result info of the quest cleared (slot 128 with 0, 0); with
    /// the party condition (slot 90) the first gather mission (kind 1) whose handler counts the
    /// event checks the completion (slot 69 with 0, 1); the loop goes on to the end without calling
    /// the others. CheckParty's 0, else 1 (the original: the handler vector's address).
    /// </summary>
    public static int PartyGatherMissions(Game game, BasicQuest quest, PlayerCharacter pc, int nEvent, int nKind, GameObject? mob)
    {
        bool bCounted = false;
        pc.SetEventResultInfo(quest.ID, 0, 0);
        int nResult = quest.CheckParty(game, pc);
        if (nResult == 0)
            return nResult;
        for (int n = 0; n < quest.MissionHandlerList.Count; ++n)
        {
            QuestMission mission = quest.Missions[n];
            if (mission.Kind != QuestMissionKind.GatherFromMonster || bCounted)
                continue;
            if (quest.MissionHandlerList[n].OnEvent(game, mission, pc, nEvent, nKind, mob) != 0)
            {
                quest.CheckComplete(game, pc, 0, 1, null, 0);
                bCounted = true;
            }
        }
        return 1;
    }

    /// <summary>
    /// QuestScript::InstanceRewardTalk (C133; CQNO_TQ_BAEKRYOUNG_14 vf22 0x8E8890,
    /// CQNO_TQ_BAEKRYOUNG_16 vf22 0x8EBE30): one NPC (handler 0). Kind 0: status 4 answers 4; running
    /// with a reward the pay step 1 and the reward window (page 3), without one
    /// <paramref name="pszNoReward"/> (page 44); status 2 the reward window (page 3). Kind 1: the
    /// spots. Kind 2 (not status 4): page 3 pays (slot 65 with 1; a failure or missing quest data is
    /// logged), page 44 raises event 8 of the quest at the player (the quest reset, slot 29), another
    /// page asserts; then the menu closed, COMMON_END after a pay (m_dw48C) and the spots.
    /// </summary>
    /// <remarks>The pay step store of kind 0 writes through the quest data unchecked in the original; without it 0 here.</remarks>
    public static int InstanceRewardTalk(Game game, BasicQuest quest, GameObject? npc, int nKind, PlayerCharacter pc,
                                         string? pszNoReward)
    {
        if (quest.Ready == 0)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(dwID);
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
                return 4;
            if (IsInProgress(pc, dwID))
            {
                if (quest.HasReward(game, pc) == 0)
                {
                    menu.Page = 44;
                    return ShowMenu(pc, quest, pszNoReward, 0, 1, handler);
                }
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, dwID);
                int nResult = pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
            }
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(dwID) == 4)
            return 4;
        uint dwPage = menu.Page;
        bool bPaid = false;
        if (dwPage == 3)
            bPaid = PayPage(game, quest, pc, npc);
        else if (dwPage == 44)
            pc.RaiseEvent(dwID, 8, 0, null);
        else
            Diagnostics.AssertFail("QuestScript::InstanceRewardTalk: page " + dwPage);
        return EndTalk(game, quest, pc, npc, bPaid);
    }

    /// <summary>
    /// QuestScript::ResetInstanceData: the quest data reset of a quest (W0C 0, Started 0, the mission
    /// mask 0xFF, the reward key 0). The original does not test for NULL; nothing without it here.
    /// </summary>
    public static void ResetInstanceData(PlayerCharacter pc, uint dwQuestID)
    {
        if (pc.GetQuestData(dwQuestID) is not { } entry)
            return;
        BasicQuestData data = new(entry.Data);
        data.W0C = 0;
        data.Started = 0;
        data.MissionMask = 0xFF;
        data.RewardKey = 0;
    }

    /// <summary>
    /// QuestScript::ResetInstancePair (C133; event 8 of CQNO_TQ_BAEKRYOUNG_14 vf29 0x8E8B80 and
    /// CQNO_TQ_BAEKRYOUNG_16 vf29 0x8EC120): the quest data reset and saved, the quest dropped (slot
    /// 63 with 1); ready: the spots and one repeat given back. Then the previous quest
    /// <paramref name="pszPrevQuest"/> is reset too: its data, its achievement count 0, saved, and its
    /// event 8 raised at the player; that RaiseEvent's result.
    /// </summary>
    public static int ResetInstancePair(Game game, BasicQuest quest, PlayerCharacter pc, string pszPrevQuest)
    {
        ResetInstanceData(pc, quest.ID);
        pc.SaveQuestNow(game, quest.ID);
        quest.DropQuest(game, pc, 1);
        if (quest.Ready != 0)
        {
            quest.UpdateSpots(game, pc, null);
            GiveRepeatBack(quest.Condition);
        }
        uint dwPrev = game.Quests.Server.GetQuestIDByCodeName(pszPrevQuest);
        ResetInstanceData(pc, dwPrev);
        pc.SetQuestAchievementCount(game, dwPrev, 0);
        pc.SaveQuestNow(game, dwPrev);
        return pc.RaiseEvent(dwPrev, 8, 0, null);
    }

    /// <summary>
    /// QuestScript::DeliverTalkAt (CH sub_8F8610, C135: slot 22 of CQNO_CH_HWAN_1_6 / 2_6 with
    /// NPC_CH_GENARAL; EU sub_90B7C0: CQNO_EU_HWAN_1_6 / 2_6 with NPC_EU_GENERAL): the menu context
    /// and the quest data are asked (not read); at <paramref name="pszNPC"/> the first deliver
    /// mission (3) goes to the quest's slot 103 (DeliverTalk); without one, or at another NPC,
    /// CBasicQuest's slot 22 (<paramref name="baseOnEvent01"/>: pass <c>base.OnEvent01</c>). 0 when
    /// the quest is not ready (eax not set in the original).
    /// </summary>
    public static int DeliverTalkAt<TQuest>(Game game, TQuest quest, string pszNPC, GameObject? npc, int nEvent, int nKind,
                                            PlayerCharacter pc, QuestEventSlot baseOnEvent01)
        where TQuest : BasicQuest, IQuestDeliverTalk
    {
        if (quest.Ready == 0)
            return 0;
        _ = pc.Menu;
        pc.GetQuestData(quest.ID);
        if (QuestServer.CompareText(BasicQuest.CodeNameOf(npc) ?? string.Empty, pszNPC) == 0)
        {
            foreach (QuestMission mission in quest.Missions)
            {
                if (mission.Kind == QuestMissionKind.DeliverItem && mission is QuestMission3 deliver)
                    return quest.DeliverTalk(game, deliver, npc, nEvent, nKind, pc);
            }
        }
        return baseOnEvent01(game, npc, nEvent, nKind, pc);
    }

    // ---------------------------------------------------------------------------------------------
    // The tomb instance quests.

    /// <summary>
    /// QuestScript::TombKill (slot 24, event 4; group Q083: CQNO_TQ_STONEBOARD_4 vf24 0x8DEA40,
    /// CQNO_TQ_ORNAMENT_4 vf24 0x8DA060): the result info cleared; with the party condition a counted
    /// kill of a kill mission (kind 2) marks the missions (100), saved, completes the quest (slot 69
    /// with 0, 1) and updates the result of mission kind 4; while the player holds the key item it
    /// and the use item are removed and the done item given (a failed AddItem_EXT is logged with the
    /// JID). 0 without quest data or party, else 1 (the original: the handler vector's address).
    /// </summary>
    public static int TombKill(Game game, BasicQuest quest, PlayerCharacter pc, int nEvent, int nKind, GameObject? mob,
                               TombQuestTexts t)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        pc.SetEventResultInfo(quest.ID, 0, 0);
        if (quest.CheckParty(game, pc) == 0)
            return 0;
        for (int n = 0; n < quest.MissionHandlerList.Count; ++n)
        {
            QuestMission mission = quest.Missions[n];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            if (quest.MissionHandlerList[n].OnEvent(game, mission, pc, nEvent, nKind, mob) == 0)
                continue;
            new BasicQuestData(entry.Data).MissionMask = 100;
            pc.SaveQuestNow(game, quest.ID);
            quest.CheckComplete(game, pc, 0, 1, null, 0);
            quest.UpdateMissionResult(game, pc, 4, mission.Index, 1);
            if (InquireItem(game, pc, t.KeyItem, 2, -1) != 0)
            {
                QuestTemplates.RemoveItems(game, pc, t.KeyItem);
                QuestTemplates.RemoveItems(game, pc, t.UseItem);
                if (AddQuestItem(game, pc, t.DoneItem, 1) != 1)
                    LogAddItemFailed(game, pc);
            }
        }
        return 1;
    }

    /// <summary>
    /// QuestScript::TombTalk (slot 22, the talk of the quest's NPC, handler 0; CQNO_TQ_STONEBOARD_4
    /// vf22 0x8DEC80, CQNO_TQ_ORNAMENT_4 vf22 0x8DA2A0, CQNO_EU_EASTEU_21 vf22 0x8B53D0). Kind 0: status
    /// 4 the progress page 1 in a valid party (slot 90), else the party text (page 2); in progress
    /// without a reward: holding the key item the "cannot" text, else once a game day (By09 against
    /// the day) the page 20; with a reward the pay step 1 and the reward window (page 3) or the fail
    /// text; status 2 the reward window. Kind 1: the spots. Kind 2: status 4 page 1 accepts with two
    /// free slots (the key and the use item given; or the mission items with
    /// <see cref="TombQuestTexts.MissionAccept"/>), the accept page (AcceptAnswer: page 30), the game
    /// day; else by page (30 / 0 / 2 / 3 pay / 10 / 20).
    /// </summary>
    /// <remarks>The original writes through the quest data unchecked in the running branches; without it 0 here.</remarks>
    public static int TombTalk(Game game, BasicQuest quest, GameObject? npc, int nKind, PlayerCharacter pc, TombQuestTexts t)
    {
        if (quest.Ready == 0)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(dwID);
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
            {
                if (quest.CheckParty(game, pc) != 0)
                {
                    menu.Page = 1;
                    return ShowMenu(pc, quest, quest.TalkProgress, 1, 2, handler);
                }
                menu.Page = 2;
                return ShowMenu(pc, quest, quest.TalkParty, 0, 1, handler);
            }
            if (IsInProgress(pc, dwID))
            {
                if (quest.HasReward(game, pc) == 0)
                {
                    if (InquireItem(game, pc, t.KeyItem, 2, -1) != 0)
                    {
                        menu.Page = 0;
                        return ShowMenu(pc, quest, quest.TalkCannot, 0, 1, handler);
                    }
                    if (entry == null)
                        return 0;
                    ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                    if (new BasicQuestData(entry.Data).By09 == wDay)
                    {
                        menu.Page = 0;
                        return ShowMenu(pc, quest, t.OnceADay, 0, 1, handler);
                    }
                    menu.Page = 20;
                    ShowMenu(pc, dwID, t.OnceADay, OneAnswer(t.OnceADayAnswer), 1, handler);
                    new BasicQuestData(entry.Data).By09 = unchecked((byte)wDay);
                    return pc.SaveQuestNow(game, dwID) ? 1 : 0;
                }
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, dwID);
                if (quest.CanPayQuest(game, pc) != 0)
                {
                    int nResult = pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                menu.Page = 0;
                return ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(dwID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)menu.Page - 2);
                pc.TerminateMenu(game);
                return quest.UpdateSpots(game, pc, npc);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, handler);
            if (t.MissionAccept)
            {
                byte byKinds = quest.GetMissionKinds(pc);
                if ((byKinds & 2) != 0 && quest.GiveMissionItems(game, pc, handler, byKinds) == 2)
                    return 2;
            }
            else
            {
                if (pc.FindEmptySlotNum(0, out _) < 2)
                    return ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
                ushort wResult = AddQuestItem(game, pc, t.KeyItem, 1);
                if (wResult == 1)
                    wResult = AddQuestItem(game, pc, t.UseItem, 1);
                if (wResult != 1)
                    return LogAddItemFailed(game, pc);
            }
            int nPrepared = pc.PrepareQuestData(game, dwID);
            if (nPrepared != 1)
                return nPrepared;
            quest.StartQuest(game, pc);
            if (t.AcceptAnswer != null)
            {
                menu.Page = 30;
                ShowMenu(pc, dwID, quest.TalkAccept, OneAnswer(t.AcceptAnswer), 1, handler);
            }
            else
            {
                ShowMenu(pc, quest, quest.TalkAccept, 0, 1, handler);
            }
            if (pc.GetQuestData(dwID) is not { } added)
                return 0;
            new BasicQuestData(added.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
            return pc.SaveQuestNow(game, dwID) ? 1 : 0;
        }
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 30 && t.Page30 != null)
        {
            menu.Page = 2;
            return ShowMenu(pc, quest, t.Page30, 0, 1, handler);
        }
        switch (dwPage)
        {
            case 0:
                pc.TerminateMenu(game);
                quest.UpdateSpots(game, pc, npc);
                break;
            case 2:
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                pc.SaveQuestNow(game, dwID);
                pc.SendQuestEventMessage(quest.ChatDeliver);
                pc.TerminateMenu(game);
                quest.UpdateSpots(game, pc, npc);
                break;
            case 3:
                if (!PayPage(game, quest, pc, npc))
                    break;
                if (t.PayDeletesKey)
                {
                    if (InquireItem(game, pc, t.KeyItem, 1, -1) != 0)
                    {
                        ushort wResult;
                        do
                        {
                            int nSlot = InquireItem(game, pc, t.KeyItem, 0, -1);
                            wResult = DeleteItem(game, pc, nSlot, 1, 0);
                        } while (wResult == 1 && InquireItem(game, pc, t.KeyItem, 1, -1) != 0);
                    }
                }
                else
                {
                    QuestTemplates.RemoveItems(game, pc, t.DoneItem);
                }
                bPaid = true;
                break;
            case 10:
                if (quest.GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    pc.TerminateMenu(game);
                    quest.UpdateSpots(game, pc, npc);
                }
                break;
            case 20:
                menu.Page = 10;
                return ShowMenu(pc, quest, t.GiveAgain, 0, 1, handler);
        }
        return EndTalk(game, quest, pc, npc, bPaid);
    }

    /// <summary>
    /// QuestScript::TombDropReset (slot 29, event 8; group Q084: CQNO_TQ_STONEBOARD_4 vf29 0x8DFAE0,
    /// CQNO_TQ_ORNAMENT_4 vf29 0x8DAFE0): the quest data reset (W0C, Started, the mission mask 0xFF,
    /// the reward key), saved, slot 63 (1); a ready quest updates the spots (no NPC), removes the
    /// three items in the order given and gives back a repeat. Slot 63's result when not ready, else
    /// 1 (the original: the condition block's address).
    /// </summary>
    /// <remarks>The original writes through the quest data unchecked; without it 0 here.</remarks>
    public static int TombDropReset(Game game, BasicQuest quest, PlayerCharacter pc, string pszItemA, string pszItemB,
                                    string pszItemC)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.W0C = 0;
        data.Started = 0;
        data.MissionMask = 0xFF;
        data.RewardKey = 0;
        pc.SaveQuestNow(game, quest.ID);
        int nResult = quest.DropQuest(game, pc, 1);
        if (quest.Ready == 0)
            return nResult;
        quest.UpdateSpots(game, pc, null);
        QuestTemplates.RemoveItems(game, pc, pszItemA);
        QuestTemplates.RemoveItems(game, pc, pszItemB);
        QuestTemplates.RemoveItems(game, pc, pszItemC);
        GiveRepeatBack(quest.Condition);
        return 1;
    }

    /// <summary>
    /// QuestScript::ResetDialogQuest (sub_8FA980, C131; slot 29 of CQNO_TQ_BAEKRYOUNG_6 / 10 / 13 /
    /// 15, CQNO_CH_HWAN_1_1, CQNO_EU_HWAN_1_1; group Q069: CQNO_CA_THIEF_2 vf29 0x8C59A0,
    /// CQNO_RM_OLDWOMAN_6 vf29 0x8A42F0 with one item): event 8: the dialog count (W0C), Started and
    /// the reward key cleared, the mission mask 0xFF, saved, slot 63 (1); a ready quest updates the
    /// spots (no NPC), removes <paramref name="pszItem"/> (null: none) and gives back a repeat. Slot
    /// 63's result when not ready, else 1 (the original: the condition block's address).
    /// </summary>
    /// <remarks>The original writes through the quest data unchecked; without it 0 here.</remarks>
    public static int ResetDialogQuest(Game game, BasicQuest quest, PlayerCharacter pc, string? pszItem)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.W0C = 0;
        data.Started = 0;
        data.MissionMask = 0xFF;
        data.RewardKey = 0;
        pc.SaveQuestNow(game, quest.ID);
        int nResult = quest.DropQuest(game, pc, 1);
        if (quest.Ready == 0)
            return nResult;
        quest.UpdateSpots(game, pc, null);
        if (pszItem != null)
            QuestTemplates.RemoveItems(game, pc, pszItem);
        GiveRepeatBack(quest.Condition);
        return 1;
    }

    /// <summary>
    /// QuestScript::DialogChainTalk (C131: CQNO_CA_THIEF_2 vf22 0x8C5480, CQNO_TQ_BAEKRYOUNG_6 vf22
    /// 0x8E2740): the talk of the first NPC (handler 0) after slot 85 (the dialog missions of the
    /// other NPCs; a 0 there ends the talk). Kind 0, status 4: the repeat text (count used up), the
    /// party text (m_by2E 1 and slot 90 failing), else page 1 with the progress text (or the counted
    /// accept text, condition +1D and an achievement); running: with a reward and the proof
    /// (<paramref name="pszProofItem"/> held, or without an item the dialog count W0C at
    /// <paramref name="wDoneCount"/>) the pay step 1, saved, the reward window (page 3) or the fail
    /// text (page 0); with a reward but no proof page 2, without one page 0, both the "cannot" text;
    /// status 2 the reward window. Kind 1: the spots. Kind 2, status 4: page 1 accepts (answer 5) or
    /// shows the no-reward text, page 2 closes and updates the spots. Otherwise pages 0 / 2 close and
    /// update the spots, page 3 pays (the proof item removed after a pay); then the menu closed,
    /// COMMON_END after a pay (m_dw48C) and the spots.
    /// </summary>
    /// <remarks>The proof test without an item reads the quest data unchecked in the original; without it the test fails here.</remarks>
    public static int DialogChainTalk(Game game, BasicQuest quest, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc,
                                      string? pszProofItem, ushort wDoneCount)
    {
        if (quest.Ready == 0)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(dwID);
        if (quest.OnMissionTalk(game, npc, nEvent, nKind, pc) == 0)
            return 0;
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
            {
                QuestCondition? cond = quest.Condition;
                if (cond != null && cond.RepeatMax > 0 && cond.RepeatLeft == 0)
                {
                    menu.Page = 2;
                    return ShowMenu(pc, quest, quest.TalkRepeat, 0, 1, handler);
                }
                if (quest.DivideType == 1 && quest.CheckParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return ShowMenu(pc, quest, quest.TalkParty, 0, 1, handler);
                }
                menu.Page = 1;
                if (cond?.AcceptTextCounted == 1 && pc.GetQuestAchievementCount(dwID) != 0)
                    return ShowMenu(pc, quest, quest.TalkStarted, 1, 2, handler);
                return ShowMenu(pc, quest, quest.TalkProgress, 1, 2, handler);
            }
            if (IsInProgress(pc, dwID))
            {
                if (quest.HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                }
                else if (pszProofItem != null
                             ? InquireItem(game, pc, pszProofItem, 2, -1) != 0
                             : entry != null && new BasicQuestData(entry.Data).W0C == wDoneCount)
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, dwID);
                    if (quest.CanPayQuest(game, pc) != 0)
                    {
                        int nResult = pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
                        menu.Page = 3;
                        return nResult;
                    }
                    menu.Page = 0;
                    return ShowMenu(pc, quest, quest.TalkFail, 0, 1, handler);
                }
                else
                {
                    menu.Page = 2;
                }
                return ShowMenu(pc, quest, quest.TalkCannot, 0, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(dwID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return ShowMenu(pc, quest, quest.TalkNoReward, 0, 1, handler);
                int nPrepared = pc.PrepareQuestData(game, dwID);
                if (nPrepared != 1)
                    return nPrepared;
                quest.StartQuest(game, pc);
                return ShowMenu(pc, quest, quest.TalkAccept, 0, 1, handler);
            }
            if (menu.Page != 2)
                return unchecked((int)menu.Page - 2);
            pc.TerminateMenu(game);
            return quest.UpdateSpots(game, pc, npc);
        }
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 0 || dwPage == 2)
        {
            pc.TerminateMenu(game);
            quest.UpdateSpots(game, pc, npc);
        }
        else if (dwPage == 3)
        {
            if (PayPage(game, quest, pc, npc))
            {
                if (pszProofItem != null)
                    QuestTemplates.RemoveItems(game, pc, pszProofItem);
                bPaid = true;
            }
        }
        return EndTalk(game, quest, pc, npc, bPaid);
    }
}
