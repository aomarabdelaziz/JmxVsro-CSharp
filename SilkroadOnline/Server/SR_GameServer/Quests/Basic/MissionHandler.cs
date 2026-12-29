using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// CMissionBase (MissionBase.h/.cpp; vftable 0xB3FBAC, 23 slots): the handler of a mission kind.
/// The handler has no state: every slot gets the mission (<see cref="QuestMission"/> of its kind)
/// and the objects of the event. One handler object per kind exists
/// (<see cref="MissionHandlers"/>); CBasicQuest's mission set-up puts the one of each mission's
/// kind into its handler list at the mission's index.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="OnEvent"/> dispatches the quest events to the event slots. They take the mission,
/// the object, the event, the kind and the other object like CBasicQuest's; which object is the
/// player depends on the event (event 1: the NPC first, the player last; event 6: the monster
/// first, the player last; the others: the player first). Their base body (0x91BB70) returns 1.
/// </para>
/// <para>
/// The handlers are stateless and shared, as the original's static objects (0xD6751C ..).
/// </para>
/// </remarks>
public abstract class MissionHandler
{
    /// <summary>
    /// Slot 1 (vf01 0x934E10): the event to its slot; an unknown event is asserted and logged
    /// ("UNHANDLED QUEST EVENT!! EVENTID[%d]", OutputDebugStringA in the original), 0.
    /// </summary>
    public int OnEvent(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        switch (nEvent)
        {
            case 1: return OnEvent01(game, mission, obj, 1, nKind, other);
            case 4: return OnEvent04(game, mission, obj, 4, nKind, other);
            case 5: return OnEvent05(game, mission, obj, 5, nKind, other);
            case 6: return OnEvent06(game, mission, obj, 6, nKind, other);
            case 7: return OnEvent07(game, mission, obj, 7, nKind, other);
            case 8: return OnEvent08(game, mission, obj, 8, nKind, other);
            case 9: return OnEvent09(game, mission, obj, 9, nKind, other);
            case 10: return OnEvent10(game, mission, obj, 10, nKind, other);
            case 11: return OnEvent11(game, mission, obj, 11, nKind, other);
            case 14: return OnEvent14(game, mission, obj, 14, nKind, other);
            case 15: return OnEvent15(game, mission, obj, 15, nKind, other);
            case 17: return OnEvent17(game, mission, obj, 17, nKind, other);
            case 20: return OnEvent20(game, mission, obj, 20, nKind, other);
            case 21: return OnEvent21(game, mission, obj, 21, nKind, other);
            case 53: return OnEvent53(game, mission, obj, 53, nKind, other);
            case 61: return OnEvent61(game, mission, obj, 61, nKind, other);
            default:
                Diagnostics.AssertFail($"UNHANDLED QUEST EVENT!! EVENTID[{nEvent}]");
                return 0;
        }
    }

    /// <summary>
    /// Slot 2 (vf02 0x934DB0: 0 in the base): the mission state for the player. 1 not done (or no
    /// quest data), 2 done now (its bit set in the reward key, the data saved), 0 done before or
    /// the kind does not count it.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="mission">The mission.</param>
    /// <param name="pc">The player.</param>
    /// <param name="nArg">The argument of CheckComplete (slot 69).</param>
    /// <param name="bCode">
    /// A code name (or -1) was given: the original passes it as a DWORD and its kinds only test it
    /// for 0 (then the data is saved and the mission is not done).
    /// </param>
    public virtual byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode) => 0;

    /// <summary>
    /// Slot 3 (nullsub_8 0x934DC0 in the base): the contents string of the mission sent to the
    /// player (CBasicQuest::CheckComplete; the event slots with 0, false, 0). The kinds return the
    /// contents update's result, or the quest data / the flag when they send nothing. 0 in the base
    /// (eax is the caller's; nobody reads it).
    /// </summary>
    public virtual int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) => 0;

    /// <summary>Slot 4 (vf04 0x91BB70, not dispatched): 1.</summary>
    public virtual int Slot04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 5: event 1, the talk to an NPC (the NPC, the player last). 1 in the base.</summary>
    public virtual int OnEvent01(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 6: event 5. 1 in the base.</summary>
    public virtual int OnEvent05(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 7: event 4, a monster killed (the player, the monster last). 1 in the base.</summary>
    public virtual int OnEvent04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 8: event 53, a player killed. 1 in the base.</summary>
    public virtual int OnEvent53(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 9: event 6, a monster drops (the monster, the player last). 1 in the base.</summary>
    public virtual int OnEvent06(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 10: event 9, an item picked up. 1 in the base.</summary>
    public virtual int OnEvent09(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 11: event 7. 1 in the base.</summary>
    public virtual int OnEvent07(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 12: event 8. 1 in the base.</summary>
    public virtual int OnEvent08(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 13: event 10. 1 in the base.</summary>
    public virtual int OnEvent10(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 14: event 11. 1 in the base.</summary>
    public virtual int OnEvent11(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 15: event 14. 1 in the base.</summary>
    public virtual int OnEvent14(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 16: event 15, an item used. 1 in the base.</summary>
    public virtual int OnEvent15(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 17: event 21. 1 in the base.</summary>
    public virtual int OnEvent21(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 18: event 17. 1 in the base.</summary>
    public virtual int OnEvent17(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;
    /// <summary>Slot 19: event 20. 1 in the base.</summary>
    public virtual int OnEvent20(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;

    /// <summary>
    /// Slot 20 (vf20 0x935130): the event quests registered at the monster's reference object
    /// (<see cref="Engine.QuestLookups.RefObjEventIDs"/>). A paid one (status 8) gets its By08 2 -> 3
    /// (else 0) and is saved; another one running (status 7) gives 0, the mission's own one running
    /// 1. 1 at the end; 0 (asserted) without registered events.
    /// </summary>
    public virtual int CheckMobEvents(Game game, QuestMission mission, PlayerCharacter pc, GameObject monster)
    {
        List<uint>? ids = FindMobEventIDs(game, monster);
        if (ids == null)
            return 0;
        foreach (uint dwID in ids)
        {
            PlayerQuestManager quests = pc.Quests;
            if (quests.GetQuestStatus(dwID) == 8 && quests.Find(dwID) is { } entry)
            {
                BasicQuestData data = new(entry.Data);
                data.By08 = data.By08 == 2 ? (byte)3 : (byte)0;
                quests.SaveQuestNow(game, dwID);
            }
            if (mission.QuestID != dwID && quests.GetQuestStatus(dwID) == 7)
                return 0;
            if (mission.QuestID == dwID && quests.GetQuestStatus(dwID) == 7)
                return 1;
        }
        return 1;
    }

    /// <summary>
    /// Slot 21 (vf21 0x935340): 0 when one of those event quests is paid (status 8) with By08 3,
    /// else 1 (0, asserted, without registered events). The mission is not read.
    /// </summary>
    public virtual int CheckMobEventsPaid(Game game, QuestMission mission, PlayerCharacter pc, GameObject monster)
    {
        List<uint>? ids = FindMobEventIDs(game, monster);
        if (ids == null)
            return 0;
        foreach (uint dwID in ids)
        {
            if (pc.Quests.GetQuestStatus(dwID) == 8 && pc.Quests.Find(dwID) is { } entry && new BasicQuestData(entry.Data).By08 == 3)
                return 0;
        }
        return 1;
    }

    /// <summary>Slot 22: event 61. 1 in the base.</summary>
    public virtual int OnEvent61(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) => 1;

    // The event quests registered at the reference object of the monster's code name (the part
    // slots 20 and 21 share). Null (asserted) without the reference object or registered events.
    private static List<uint>? FindMobEventIDs(Game game, GameObject monster)
    {
        string codeName = monster.Ref?.CodeName128 ?? string.Empty;
        if (game.RefData.FindRefObjByCodeName(codeName) is not { } refObj || refObj.ID == 0)
        {
            Diagnostics.AssertFail("CMissionBase: no reference object " + codeName);
            return null;
        }
        if (!game.Quests.Lookups.RefObjEventIDs.TryGetValue((uint)refObj.ID, out List<uint>? ids))
        {
            Diagnostics.AssertFail("CMissionBase: no events at " + codeName);
            return null;
        }
        return ids;
    }

    // --- The shared steps of the kinds (static helpers of BasicQuest.cpp, inlined in the binary) ---

    /// <summary>
    /// QuestData (BasicQuest.cpp): the player's entry of the mission's quest, null without one
    /// (the original's quest data pointer).
    /// </summary>
    protected static QuestEntry? QuestEntryOf(PlayerCharacter pc, QuestMission mission) => pc.Quests.Find(mission.QuestID);

    /// <summary>The quest states 1 and 7 (in progress) the kill slots count in.</summary>
    protected static bool IsKillRunning(PlayerCharacter pc, uint dwQuestID) =>
        pc.Quests.GetQuestStatus(dwQuestID) == 1 || pc.Quests.GetQuestStatus(dwQuestID) == 7;

    /// <summary>
    /// MissionSetDone (BasicQuest.cpp): the end of the slots 2. The mission's bit of the reward key
    /// set already, or without the flag: 0; else it is set, the data saved, 2.
    /// </summary>
    protected static byte SetDone(Game game, QuestMission mission, PlayerCharacter pc, BasicQuestData data, bool bFlag)
    {
        byte byBit = BasicQuest.MissionBit(mission.Index);
        if ((data.RewardKey & byBit) != 0 || !bFlag)
            return 0;
        data.RewardKey |= byBit;
        pc.Quests.SaveQuestNow(game, mission.QuestID);
        return 2;
    }

    /// <summary>
    /// MissionCountKill (BasicQuest.cpp, inlined in the kill slots): the counter + 1 below the count
    /// needed (the data's By08 1 when it is reached; status 1 -> 7; saved). An unknown counter
    /// (above 2) is asserted.
    /// </summary>
    protected static void CountKill(Game game, QuestMission mission, PlayerCharacter pc, BasicQuestData data, byte byCounter, int nNeed)
    {
        if (byCounter > 2)
        {
            Diagnostics.AssertFail($"MissionCountKill: counter {byCounter}");
            return;
        }
        ushort wCounter = data.GetKillCount(byCounter);
        if (wCounter >= nNeed)
            return;
        ushort wCount = unchecked((ushort)(wCounter + 1));
        data.SetKillCount(byCounter, wCount);
        if (nNeed == wCount)
            data.By08 = 1;
        if (pc.Quests.GetQuestStatus(mission.QuestID) == 1)
            pc.Quests.UpdateQuestStatus(game, mission.QuestID, 7, true, true);
        pc.Quests.SaveQuestNow(game, mission.QuestID);
    }

    /// <summary>
    /// MissionKillsMissing (BasicQuest.cpp): the counter below the count needed; an unknown counter is
    /// asserted and counts as reached.
    /// </summary>
    protected static bool KillsMissing(BasicQuestData data, byte byCounter, int nNeed)
    {
        if (byCounter > 2)
        {
            Diagnostics.AssertFail($"MissionKillsMissing: counter {byCounter}");
            return false;
        }
        return data.GetKillCount(byCounter) < nNeed;
    }

    /// <summary>
    /// MissionKillCount (BasicQuest.cpp): the counter's value, 0 (asserted) for an unknown counter.
    /// </summary>
    protected static int KillCount(BasicQuestData data, byte byCounter)
    {
        if (byCounter > 2)
        {
            Diagnostics.AssertFail($"MissionKillCount: counter {byCounter}");
            return 0;
        }
        return data.GetKillCount(byCounter);
    }

    /// <summary>
    /// SendMissionContents (BasicQuest.cpp): the mission state (slot 2) and the count go out as the
    /// contents string of the mission (index + 1; UpdateQuestContentsString with one value, the state
    /// as the kind, not sent for a non-zero argument). 1 when the string was updated.
    /// </summary>
    /// <remarks>
    /// The original pushes the state into the low byte of the mission pointer's stack slot (the
    /// DWORD's upper bytes are the pointer's); the kind is a BYTE in the C# update, so only the
    /// state is kept.
    /// </remarks>
    protected int SendMissionContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nCount)
    {
        byte byState = CheckMission(game, mission, pc, nArg, bCode);
        return pc.Quests.UpdateContentsString(game, mission.QuestID, unchecked((byte)(mission.Index + 1)),
                                              mission.Contents ?? string.Empty, 1, unchecked((uint)nCount), 0, 0,
                                              byState, nArg != 0) ? 1 : 0;
    }

    /// <summary>
    /// MISSION_UPDATE_CONTENTS_FLAG (BasicQuest.cpp; template Q013 of the slots 3): no quest data 0;
    /// without the flag 1 (the original returns the quest data's address); else the contents with
    /// the count 0.
    /// </summary>
    protected int UpdateContentsFlag(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, uint dwFlag)
    {
        if (QuestEntryOf(pc, mission) == null)
            return 0;
        if (dwFlag == 0)
            return 1;
        return SendMissionContents(game, mission, pc, nArg, bCode, 0);
    }

    /// <summary>"SN_TALK_COMMON_OK" (s_pszTalkOK of BasicQuest.cpp): the answer of the talk pages.</summary>
    protected const string TalkOK = "SN_TALK_COMMON_OK";
}

/// <summary>Kind 2 (vftable 0xB3EDA4; <see cref="QuestMission2"/>): kill monsters.</summary>
public sealed class MissionKillMonster : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91BDB0): not done (1) while the kill counter By14D is below Dw149; then the
    /// mission's bit. No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission2 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionKillMonster::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        if (KillsMissing(data, p.By14D, unchecked((int)p.Dw149)))
            return 1;
        return SetDone(game, p, pc, data, true);
    }

    /// <summary>
    /// Slot 3 (0x91BE70): the kill counter as the count (only with Dw14E). 0 without quest data, 1
    /// (the original: the data's address) without the flag.
    /// </summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        if (mission is not QuestMission2 p || QuestEntryOf(pc, p) is not { } entry)
            return 0;
        if (p.Dw14E == 0)
            return 1;
        int nCount = KillCount(new BasicQuestData(entry.Data), p.By14D);
        return SendMissionContents(game, p, pc, nArg, bCode, nCount);
    }

    /// <summary>
    /// Slot 7 (0x91BBE0): event 4 (the player, the monster last). A running quest (status 1 / 7)
    /// counts the monster when it is one of the mission's (and of its class, with Dw109); 0
    /// otherwise. 1 after the count (the contents sent with Dw14E).
    /// </summary>
    public override int OnEvent04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission2 p || obj is not PlayerCharacter pc || other is not GameObject monster)
            return 0;
        if (!IsKillRunning(pc, p.QuestID))
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
            return 0;
        if (p.MonsterCount <= 0)
            return 0;
        string? code = BasicQuest.CodeNameOf(monster);
        byte byClass = (monster as MonsterObject)?.Class ?? 0;
        int i = 0;
        for (;;)
        {
            if (BasicQuest.SameText(code, p.Monsters[i]) && (p.Dw109 == 0 || p.B10D[i] == byClass))
                break;
            if (++i >= p.MonsterCount || i >= QuestMission2.MaxMonsters)
                return 0;
        }
        CountKill(game, p, pc, new BasicQuestData(entry.Data), p.By14D, unchecked((int)p.Dw149));
        if (p.Dw14E != 0)
            UpdateContents(game, p, pc, 0, false, 0);
        return 1;
    }
}

/// <summary>Kind 12 (vftable 0xB3EE04; <see cref="QuestMission12"/>): kill players.</summary>
public sealed class MissionKillPlayer : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91C2A0): not done (1) while the kill counter (KillCounter) is below KillsNeeded;
    /// then the mission's bit. No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission12 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionKillPlayer::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        if (KillsMissing(data, p.KillCounter, unchecked((int)p.KillsNeeded)))
            return 1;
        return SetDone(game, p, pc, data, true);
    }

    /// <summary>
    /// Slot 3 (0x91C350): the kill counter as the count (only with ShowContents). 0 without quest
    /// data, 1 (the original: the data's address) without the flag.
    /// </summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        if (mission is not QuestMission12 p || QuestEntryOf(pc, p) is not { } entry)
            return 0;
        if (p.ShowContents == 0)
            return 1;
        int nCount = KillCount(new BasicQuestData(entry.Data), p.KillCounter);
        return SendMissionContents(game, p, pc, nArg, bCode, nCount);
    }

    /// <summary>
    /// Slot 8 (0x91BFF0): event 53 (the player, the victim last). A running quest (status 1 / 7)
    /// counts a victim the mission targets (<see cref="IsTarget"/>); 0 otherwise. 1 after the count
    /// (the contents sent with ShowContents).
    /// </summary>
    public override int OnEvent53(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission12 p || obj is not PlayerCharacter pc || other is not GameObject victim)
            return 0;
        if (!IsKillRunning(pc, p.QuestID))
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry || !IsTarget(game, p, victim))
            return 0;
        CountKill(game, p, pc, new BasicQuestData(entry.Data), p.KillCounter, unchecked((int)p.KillsNeeded));
        if (p.ShowContents != 0)
            UpdateContents(game, p, pc, 0, false, 0);
        return 1;
    }

    /// <summary>
    /// sub_91C130: the victim is one the mission counts: the level within MinLevel .. MaxLevel (no
    /// maximum for 0), the country (3: any) and not the excluded one (3: none), the gender (2: any),
    /// one of the job states (none: no target), and a region of the list.
    /// </summary>
    /// <remarks>
    /// The game parameter was added: the original looks the reference row up in the reference data
    /// singleton. A missing row is asserted as in the original, whose next read would fault; here
    /// country 0 and gender 0 are compared instead.
    /// </remarks>
    public static bool IsTarget(Game game, QuestMission12 mission, GameObject victim)
    {
        byte byLevel = (victim as CharacterObject)?.Level ?? 0;
        if (byLevel < mission.MinLevel)
            return false;
        if (mission.MaxLevel != 0 && byLevel > mission.MaxLevel)
            return false;
        RefObjCommon? refRow = game.RefData.FindRefObj(victim.Ref?.ID ?? 0);
        if (refRow == null)
            Diagnostics.AssertFail("CMissionKillPlayer::IsTarget: no reference object");
        byte byCountry = refRow?.Country ?? 0;
        if (mission.Country != 3 && mission.Country != byCountry)
            return false;
        if (mission.NotCountry != 3 && mission.NotCountry == byCountry)
            return false;
        refRow = game.RefData.FindRefObj(victim.Ref?.ID ?? 0);
        if (refRow == null)
            Diagnostics.AssertFail("CMissionKillPlayer::IsTarget: no reference object");
        if (mission.Gender != 2 && mission.Gender != ((refRow as RefObjChar)?.CharGender ?? 0))
            return false;
        if (mission.JobStateCount == 0)
            return false;
        byte byJobState = (victim as CharacterObject)?.GetJobState() ?? 0;
        bool bJob = false;
        for (int i = 0; i < mission.JobStateCount && i < mission.JobStates.Length; ++i)
        {
            if (mission.JobStates[i] == byJobState)
                bJob = true;
        }
        if (!bJob)
            return false;
        return mission.Regions.Contains(victim.Place.Region.Value);
    }
}

/// <summary>Kind 1 (vftable 0xB3EE64; <see cref="QuestMission1"/>): gather an item from monsters.</summary>
public sealed class MissionGatherItemFromMonster : MissionHandler
{
    // GatherQuestRunning (BasicQuest.cpp): the states 1, 7 and 8 (paid quests still drop).
    private static bool IsGatherRunning(PlayerCharacter pc, uint dwQuestID) =>
        pc.Quests.GetQuestStatus(dwQuestID) == 1 || pc.Quests.GetQuestStatus(dwQuestID) == 7 ||
        pc.Quests.GetQuestStatus(dwQuestID) == 8;

    /// <summary>
    /// Slot 2 (0x91C7F0): not done (1) while the inventory holds fewer than ItemNeed of the item
    /// (InquireSameItem kind 2); then the mission's bit with the flag TakeAll (+249, the contents
    /// flag of the kind). No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission1 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionGatherItemFromMonster::CheckMission: no quest data");
            return 1;
        }
        if (pc.InquireSameItem(game, 0, p.ItemCodeName, 2, -1, false) < p.ItemNeed)
            return 1;
        return SetDone(game, p, pc, new BasicQuestData(entry.Data), p.TakeAll != 0);
    }

    /// <summary>
    /// Slot 3 (0x91C890): the item count as the count (only with TakeAll). 0 without quest data, 1
    /// (the original: the data's address) without the flag.
    /// </summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        if (mission is not QuestMission1 p || QuestEntryOf(pc, p) == null)
            return 0;
        if (p.TakeAll == 0)
            return 1;
        int nCount = pc.InquireSameItem(game, 0, p.ItemCodeName, 2, -1, false);
        return SendMissionContents(game, p, pc, nArg, bCode, nCount);
    }

    /// <summary>
    /// Slot 7 (0x91C4D0): event 4 (the player, the monster last). The monster of the mission (its
    /// index kept in the quest data's By05) gets the drop handler (event 6) while the item count is
    /// not reached or the mission pays per item (PayKind 1); status -> 7, saved. 0 otherwise (a paid
    /// quest of PayKind 0 too).
    /// </summary>
    public override int OnEvent04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission1 p || obj is not PlayerCharacter pc || other is not GameObject monster)
            return 0;
        if (!IsGatherRunning(pc, p.QuestID))
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
            return 0;
        if (p.MonsterCount <= 0)
            return 0;
        string? code = BasicQuest.CodeNameOf(monster);
        byte byClass = (monster as MonsterObject)?.Class ?? 0;
        int i = 0;
        for (;;)
        {
            if (BasicQuest.SameText(code, p.Monsters[i]) && (p.Dw10D == 0 || p.B111[i] == byClass))
                break;
            if (++i >= p.MonsterCount || i >= QuestMission1.MaxMonsters)
                return 0;
        }
        if (CheckMission(game, p, pc, 0, false) != 1 && p.PayKind != 1)
            return 0;
        if (p.PayKind == 0 && pc.Quests.GetQuestStatus(p.QuestID) == 8)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.By05 = (byte)i;
        pc.Quests.UpdateQuestStatus(game, p.QuestID, 7, true, true);
        pc.Quests.SaveQuestNow(game, p.QuestID);
        monster.RegisterEventHandler(1, p.QuestID, 6);
        return 1;
    }

    /// <summary>
    /// Slot 9 (0x91C660): event 6 (the monster, the player last). The drop ratio of the monster
    /// index By05; the item dropped for the player (ForceDropItem: the item, Dw245, the player's
    /// game ID). 0 when nothing drops.
    /// </summary>
    /// <remarks>
    /// An index By05 beyond the ratios (the original reads past the array) gives no drop.
    /// </remarks>
    public override int OnEvent06(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission1 p || obj is not CharacterObject monster || other is not PlayerCharacter pc)
            return 0;
        if (!IsGatherRunning(pc, p.QuestID))
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
            return 0;
        byte byIndex = new BasicQuestData(entry.Data).By05;
        if (byIndex >= p.DropRatios.Length || !game.Quests.Server.CheckPercent(p.DropRatios[byIndex]))
            return 0;
        if (CheckMission(game, p, pc, 0, false) != 1 && p.PayKind != 1)
            return 0;
        monster.ForceDropItem(game, p.ItemCodeName ?? string.Empty, unchecked((int)p.Dw245), pc.GameID, 0, false, false, 0, null);
        return 1;
    }

    /// <summary>Slot 10 (0x91E030): event 9 (the player first): the contents sent; 1.</summary>
    public override int OnEvent09(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is PlayerCharacter pc)
            UpdateContents(game, mission, pc, 0, false, 0);
        return 1;
    }

    /// <summary>
    /// Slot 16 (0x91C750): event 15 (the player, the item last). The mission's item (compared
    /// ignoring case and kana type): event result 0 while the count is not reached (slot 2 gives 0:
    /// done before), 1 for a pay-per-item mission. 1.
    /// </summary>
    public override int OnEvent15(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission1 p)
            return 0;
        if (BasicQuest.EqualsIgnoreCase(p.ItemCodeName, BasicQuest.CodeNameOf(other)) && obj is PlayerCharacter pc)
        {
            if (CheckMission(game, p, pc, 0, false) == 0)
                pc.EventResult = 0;
            if (p.PayKind == 1)
                pc.EventResult = 1;
        }
        return 1;
    }
}

/// <summary>Kind 3 (vftable 0xB3EEC4; <see cref="QuestMission3"/>): deliver items to an NPC (and get items).</summary>
/// <remarks>
/// The talk texts (m_adwC0, <see cref="QuestMission3.TalkAt"/>): [0] the reward text, [1] the
/// not-ready text, [2] the inventory-full text, [1 + p] / [2 + p] the pages, [9 + p] / [10] their
/// answers; NpcHandler (m_adw93[10], +BB) the NPC's handler.
/// </remarks>
public sealed class MissionDeliverItem : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91CEB0): done when the items of list 1 are gone and the ones of list 2 there (the
    /// quest data's Started 1). nArg 1: not done; with a code name the data is saved, not done.
    /// No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission3 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionDeliverItem::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        if (unchecked((byte)nArg) == 1)
            return 1;
        for (int i = 0; i < p.DeliverCount && i < p.DeliverItems.Length; ++i)
        {
            if (pc.InquireSameItem(game, 0, p.DeliverItems[i], 2, 0, true) != 0)
                return 1;
            if (bCode)
            {
                pc.Quests.SaveQuestNow(game, p.QuestID);
                return 1;
            }
        }
        for (int i = 0; i < p.Deliver2Count && i < p.Deliver2Items.Length; ++i)
        {
            if (pc.InquireSameItem(game, 0, p.Deliver2Items[i], 2, 0, true) == 0 && data.Started == 1)
                return 1;
            if (bCode)
            {
                pc.Quests.SaveQuestNow(game, p.QuestID);
                return 1;
            }
        }
        return SetDone(game, p, pc, data, p.Dw10C != 0);
    }

    /// <summary>Slot 3 (0x91CFF0; template Q013 with Dw10C).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) =>
        mission is QuestMission3 p ? UpdateContentsFlag(game, p, pc, nArg, bCode, p.Dw10C) : 0;

    /// <summary>
    /// Slot 5 (0x91CA00): event 1 (the NPC, the player last; kind 0: the talk opened, 2: an
    /// answer). The items of list 1 are taken, the ones of list 2 given; 1 when that was done, 0
    /// otherwise (the talk pages, the reward window, an inventory too full).
    /// </summary>
    /// <remarks>
    /// The original pushes two answers with the count 1 for the reward text; the list is kept and
    /// only the first answer is shown, as there. A missing text is sent empty.
    /// </remarks>
    public override int OnEvent01(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission3 p || obj == null || other is not PlayerCharacter pc)
            return 0;
        if (pc.Quests.GetQuestStatus(p.QuestID) == 4)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
            return 0;
        if (!BasicQuest.SameText(BasicQuest.CodeNameOf(obj), p.NpcCodeName))
            return 0;
        BasicQuestData data = new(entry.Data);
        QuestMenuContext menu = pc.Menu;
        bool bResult = true;
        if (nKind == 0)
        {
            for (int i = 0; i < p.DeliverCount && i < p.DeliverItems.Length; ++i)
            {
                if (pc.InquireSameItem(game, 0, p.DeliverItems[i], 2, 0, true) < p.DeliverItemCounts[i])
                    bResult = false;
            }
            for (int i = 0; i < p.Deliver2Count && i < p.Deliver2Items.Length; ++i)
            {
                if (pc.InquireSameItem(game, 0, p.Deliver2Items[i], 2, 0, true) == p.Deliver2ItemCounts[i])
                    bResult = false;
            }
            if (data.Started == 1 && bResult)
            {
                menu.Page = 10;
                if (p.TalkCount != 0)
                {
                    menu.Page = 40;
                    menu.Flag = 1;
                    pc.ShowMenu(p.QuestID, 4, Text(p.TalkAt(0)), [Text(p.TalkAt(10))], 1, p.NpcHandler, null, 0);
                    return 0;
                }
                if (p.PayFlag == 1)
                {
                    data.RewardKey = 1;
                    pc.Quests.SaveQuestNow(game, p.QuestID);
                    pc.ShowRewardWindow(p.QuestID, 4, Text(p.TalkAt(0)), p.NpcHandler);
                    return 0;
                }
                pc.ShowMenu(p.QuestID, 4, Text(p.TalkAt(0)), RewardAnswers, 1, p.NpcHandler, null, 0);
            }
            else
            {
                menu.Page = 9;
                pc.ShowMenu(p.QuestID, 4, Text(p.TalkAt(1)), [TalkOK], 1, p.NpcHandler, null, 0);
            }
            return 0;
        }
        if (nKind != 2)
            return 0;
        if (menu.Page == 40)
        {
            byte byPage = menu.Flag;
            if (byPage == p.TalkCount)
            {
                menu.Page = 10;
                if (p.PayFlag == 1)
                {
                    data.RewardKey = 1;
                    pc.ShowRewardWindow(p.QuestID, 4, Text(p.TalkAt(2 + byPage)), p.NpcHandler);
                    return 0;
                }
                pc.ShowMenu(p.QuestID, 4, Text(p.TalkAt(2 + byPage)), [TalkOK], 1, p.NpcHandler, null, 0);
                return 0;
            }
            if (byPage >= p.TalkCount)
            {
                Diagnostics.AssertFail("CMissionDeliverItem::OnEvent01: talk page " + byPage);
                return 0;
            }
            ++byPage;
            menu.Flag = byPage;
            menu.Page = 40;
            pc.ShowMenu(p.QuestID, 4, Text(p.TalkAt(1 + byPage)), [Text(p.TalkAt(9 + byPage))], 1, p.NpcHandler, null, 0);
            return 0;
        }
        if (menu.Page != 10)
        {
            menu.Page = 21;
            return 0;
        }
        if (pc.FindEmptySlotNum(0, out _) < p.Deliver2Count - p.DeliverCount && p.TalkAt(2) != null)
        {
            menu.Page = 9;
            pc.ShowMenu(p.QuestID, 4, Text(p.TalkAt(2)), [TalkOK], 1, p.NpcHandler, null, 0);
            return 0;
        }
        menu.Page = 20;
        ushort wResult;
        if (p.Dw111 != 0)
        {
            for (int i = 0; i < p.DeliverCount && i < p.DeliverItems.Length; ++i)
            {
                int nHave = pc.InquireSameItem(game, 0, p.DeliverItems[i], 0, 0, true);
                InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nHave), p.DeliverItemCounts[i], out wResult, 0, 0);
                if (wResult != 1)
                {
                    data.Started = 1;
                    return 0;
                }
            }
        }
        for (int i = 0; i < p.Deliver2Count && i < p.Deliver2Items.Length; ++i)
        {
            pc.AddItemExt(game, 0, p.Deliver2Items[i], p.Deliver2ItemCounts[i], out wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
            {
                data.Started = 1;
                return 0;
            }
        }
        data.Started = 2;
        pc.Quests.SaveQuestNow(game, p.QuestID);
        UpdateContents(game, p, pc, 0, false, 0);
        return 1;
    }

    // The answers of the reward text (apszAnswer of 0x91CA00; the count pushed is 1).
    private static readonly string[] RewardAnswers = ["SN_TALK_COMMON_OK", "SN_TALK_COMMON_REWARD"];

    private static string Text(string? text) => text ?? string.Empty;
}

/// <summary>Kind 4 (vftable 0xB3EF24; <see cref="QuestMission4"/>): gather items an NPC gives.</summary>
public sealed class MissionGatherItemFromNpc : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91D140): not done (1) while an item of the list (Dw19[0] items) is below its count
    /// Dw19[1 + i]; with a code name the data is saved, not done. Then the mission's bit with Dw6D.
    /// No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission4 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionGatherItemFromNpc::CheckMission: no quest data");
            return 1;
        }
        int nItems = unchecked((int)p.Dw19[0]);
        for (int i = 0; i < nItems && i < p.Items.Length; ++i)
        {
            if (unchecked((uint)pc.InquireSameItem(game, 0, p.Items[i], 2, 0, true)) < p.Dw19[1 + i])
                return 1;
            if (bCode)
            {
                pc.Quests.SaveQuestNow(game, p.QuestID);
                return 1;
            }
        }
        return SetDone(game, p, pc, new BasicQuestData(entry.Data), p.Dw6D != 0);
    }

    /// <summary>Slot 3 (0x91D220; template Q013 with Dw6D).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) =>
        mission is QuestMission4 p ? UpdateContentsFlag(game, p, pc, nArg, bCode, p.Dw6D) : 0;
}

/// <summary>Kind 9 (vftable 0xB3EF84; <see cref="QuestMission9"/>): another quest cleared often enough.</summary>
public sealed class MissionDifferentQuestClear : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91D370): not done (1) while the other quest (QuestCodeName) was cleared fewer than
    /// Count times; then the mission's bit (no flag). No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission9 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionDifferentQuestClear::CheckMission: no quest data");
            return 1;
        }
        uint dwQuestID = game.Quests.Server.GetQuestIDByCodeName(p.QuestCodeName ?? string.Empty);
        if (unchecked((int)p.Count) > pc.Quests.GetAchievementCount(dwQuestID))
            return 1;
        return SetDone(game, p, pc, new BasicQuestData(entry.Data), true);
    }

    /// <summary>Slot 3 (0x91D400): sent (the count 0) whenever there is quest data; 0 otherwise.</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        if (QuestEntryOf(pc, mission) == null)
            return 0;
        return SendMissionContents(game, mission, pc, nArg, bCode, 0);
    }
}

/// <summary>Kind 10 (vftable 0xB3EFE4; <see cref="QuestMission10"/>): have an item (changed into).</summary>
public sealed class MissionChangeItem : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91D540): not done (1) while fewer than Item2Count (m_dw19) of ItemCodeName are in
    /// the inventory; then the mission's bit with Dw21. No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission10 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionChangeItem::CheckMission: no quest data");
            return 1;
        }
        if (pc.InquireSameItem(game, 0, p.ItemCodeName, 2, -1, false) < unchecked((int)p.Item2Count))
            return 1;
        return SetDone(game, p, pc, new BasicQuestData(entry.Data), p.Dw21 != 0);
    }

    /// <summary>
    /// Slot 3 (0x91D5E0): the item count as the count (only with Dw21). 0 without quest data or
    /// without the flag.
    /// </summary>
    /// <remarks>
    /// The original's fifth argument may be a code name, then only the mission's item is sent (the
    /// comparison's result returned otherwise). Every caller passes 0 and the C# argument is an int,
    /// which cannot carry a code name: a non-zero one is asserted and returned, nothing sent.
    /// </remarks>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        if (mission is not QuestMission10 p || QuestEntryOf(pc, p) == null)
            return 0;
        if (nZero != 0)
        {
            Diagnostics.AssertFail("CMissionChangeItem::UpdateContents: code name argument");
            return nZero;
        }
        if (p.Dw21 == 0)
            return 0;
        int nCount = pc.InquireSameItem(game, 0, p.ItemCodeName, 2, -1, false);
        return SendMissionContents(game, p, pc, nArg, bCode, nCount);
    }
}

/// <summary>Kind 6 (vftable 0xB3F044; <see cref="QuestMission6"/>): talk to an NPC.</summary>
/// <remarks>
/// The talk texts (Talks, m_adw1E): [0] the first text, [1] the not-ready text, [p] / [1 + p] the
/// pages, [9 + p] / [10] their answers; NpcHandler (m_dw19) the NPC's handler; with UsesNpcList
/// (m_adw6F[3], +7B) any NPC of NpcCodeNames (m_adw6F[4 ..]) is the one, else NpcCodeName (m_dw15).
/// </remarks>
public sealed class MissionDialog : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91DA60): not done (1) while the mission's bit of the mission mask is set (the talk
    /// not held yet) or for nArg 1; then the mission's bit with Dw6B. No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission6 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionDialog::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        if (unchecked((byte)nArg) == 1)
            return 1;
        if ((BasicQuest.MissionBit(p.Index) & data.MissionMask) != 0)
            return 1;
        return SetDone(game, p, pc, data, p.Dw6B != 0);
    }

    /// <summary>Slot 3 (0x91DAF0; template Q013 with Dw6B).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) =>
        mission is QuestMission6 p ? UpdateContentsFlag(game, p, pc, nArg, bCode, p.Dw6B) : 0;

    /// <summary>
    /// Slot 5 (0x91D770): event 1 (the NPC, the player last; kind 0: the talk opened, 2: an
    /// answer). 1 when the talk ended (page 10 answered), the mission done with Dw6B (Started 2,
    /// the mission's bit of the mission mask cleared, saved, the contents sent); 0 otherwise.
    /// </summary>
    /// <remarks>
    /// The original shows the talk pages with the quest ID 0 (the first text and the not-ready text
    /// with the mission's quest); kept. A missing text is sent empty.
    /// </remarks>
    public override int OnEvent01(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (mission is not QuestMission6 p || obj == null || other is not PlayerCharacter pc)
            return 0;
        if (pc.Quests.GetQuestStatus(p.QuestID) == 4)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
            return 0;
        string? code = BasicQuest.CodeNameOf(obj);
        if (p.UsesNpcList != 0)
        {
            bool bFound = false;
            for (int i = 0; i < p.NpcCodeNames.Length; ++i)
            {
                string? npc = p.NpcCodeNames[i];
                if (npc != null && BasicQuest.SameText(code, npc))
                    bFound = true;
            }
            if (!bFound)
                return 0;
        }
        else if (!BasicQuest.SameText(code, p.NpcCodeName))
        {
            return 0;
        }
        BasicQuestData data = new(entry.Data);
        QuestMenuContext menu = pc.Menu;
        byte byBit = BasicQuest.MissionBit(p.Index);
        if (nKind == 0)
        {
            if ((byBit & data.MissionMask) != 0)
            {
                menu.Page = 10;
                if (p.TalkCount == 0)
                {
                    pc.ShowRewardWindow(p.QuestID, 4, Text(p.Talks[0]), p.NpcHandler);
                    return 0;
                }
                menu.Page = 40;
                menu.Flag = 1;
                pc.ShowMenu(0, 4, Text(p.Talks[0]), [Text(p.Talks[10])], 1, p.NpcHandler, null, 0);
                return 0;
            }
            menu.Page = 9;
            pc.ShowMenu(p.QuestID, 4, Text(p.Talks[1]), [TalkOK], 1, p.NpcHandler, null, 0);
            return 0;
        }
        if (nKind != 2)
            return 0;
        if (menu.Page == 40)
        {
            byte byPage = menu.Flag;
            if (byPage == p.TalkCount)
            {
                menu.Page = 10;
                if (p.PayFlag == 1)
                {
                    pc.ShowRewardWindow(p.QuestID, 4, Text(TalkAt(p, 1 + byPage)), p.NpcHandler);
                    return 0;
                }
                pc.ShowMenu(0, 4, Text(TalkAt(p, 1 + byPage)), [TalkOK], 1, p.NpcHandler, null, 0);
                return 0;
            }
            if (byPage >= p.TalkCount)
            {
                Diagnostics.AssertFail("CMissionDialog::OnEvent01: talk page " + byPage);
                return 0;
            }
            ++byPage;
            menu.Flag = byPage;
            menu.Page = 40;
            pc.ShowMenu(0, 4, Text(TalkAt(p, byPage)), [Text(TalkAt(p, 9 + byPage))], 1, p.NpcHandler, null, 0);
            return 0;
        }
        if (menu.Page != 10)
        {
            menu.Page = 21;
            return 0;
        }
        menu.Page = 20;
        if (p.Dw6B != 0)
        {
            data.Started = 2;
            data.MissionMask &= unchecked((byte)~BasicQuest.MissionBit(p.Index));
            pc.Quests.SaveQuestNow(game, p.QuestID);
            UpdateContents(game, p, pc, 0, false, 0);
        }
        return 1;
    }

    // m_adw1E[nIndex]; past the 19 texts (the original reads the next fields): none.
    private static string? TalkAt(QuestMission6 p, int nIndex) =>
        (uint)nIndex < (uint)p.Talks.Length ? p.Talks[nIndex] : null;

    private static string Text(string? text) => text ?? string.Empty;
}

/// <summary>Kind 8 (vftable 0xB3F0A4; <see cref="QuestMission8"/>): catch a monster.</summary>
public sealed class MissionCatchMonster : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91DC40): the catch step in the quest data's W0A. Step 5 (caught) with the
    /// mission's bit set: the bit cleared, saved, 1. Step 10 (delivered) without the bit: the bit
    /// set, saved, 2; with it 0. Other steps 1. No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission8 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionCatchMonster::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        ushort wStep = data.W0A;
        byte byBit = BasicQuest.MissionBit(p.Index);
        if (wStep == 5)
        {
            if ((data.RewardKey & byBit) != 0)
            {
                data.RewardKey &= unchecked((byte)~byBit);
                pc.Quests.SaveQuestNow(game, p.QuestID);
                return 1;
            }
            wStep = data.W0A;
        }
        if (wStep == 10)
        {
            if ((data.RewardKey & byBit) == 0)
            {
                data.RewardKey |= byBit;
                pc.Quests.SaveQuestNow(game, p.QuestID);
                return 2;
            }
            return data.W0A != 10 ? (byte)1 : (byte)0;
        }
        return 1;
    }

    /// <summary>Slot 3 (0x91DD10; template Q013 with Dw71).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) =>
        mission is QuestMission8 p ? UpdateContentsFlag(game, p, pc, nArg, bCode, p.Dw71) : 0;
}

/// <summary>Kind 11 (vftable 0xB3F104; <see cref="QuestMission11"/>): the time limit.</summary>
public sealed class MissionTimeCheck : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91DE60): not done (1) until the quest data's byte +2 (the mission mask) is 100;
    /// then the mission's bit with ShowContents (m_dw21). No quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission11 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionTimeCheck::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        if (data.MissionMask != 100)
            return 1;
        return SetDone(game, p, pc, data, p.ShowContents != 0);
    }

    /// <summary>Slot 3 (0x91DEE0; template Q013 with ShowContents, m_dw21).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) =>
        mission is QuestMission11 p ? UpdateContentsFlag(game, p, pc, nArg, bCode, p.ShowContents) : 0;
}

/// <summary>Kind 13 (vftable 0xB3F164; <see cref="QuestMission13"/>): a talisman (collection book theme) collected.</summary>
public sealed class MissionTalismanCollection : MissionHandler
{
    /// <summary>
    /// Slot 2 (0x91E050): the theme (ThemeCodeName) of the collection book accomplished, the
    /// mission's bit not set and Dw1D: the bit set, saved, 2. The bit set: 0. Else saved, 1. No
    /// quest data: asserted, 1.
    /// </summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        if (mission is not QuestMission13 p)
            return 0;
        if (QuestEntryOf(pc, p) is not { } entry)
        {
            Diagnostics.AssertFail("CMissionTalismanCollection::CheckMission: no quest data");
            return 1;
        }
        BasicQuestData data = new(entry.Data);
        byte byBit = BasicQuest.MissionBit(p.Index);
        if (pc.IsAccomplishedCollectionBookTheme2(game, p.ThemeCodeName) && (data.RewardKey & byBit) == 0 && p.Dw1D != 0)
        {
            data.RewardKey |= byBit;
            pc.Quests.SaveQuestNow(game, p.QuestID);
            return 2;
        }
        if ((data.RewardKey & byBit) != 0)
            return 0;
        pc.Quests.SaveQuestNow(game, p.QuestID);
        return 1;
    }

    /// <summary>Slot 3 (0x91E110; template Q013 with Dw1D).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero) =>
        mission is QuestMission13 p ? UpdateContentsFlag(game, p, pc, nArg, bCode, p.Dw1D) : 0;

    /// <summary>
    /// Slot 22 (0x91E030, the body of CMissionGatherItemFromMonster's slot 10: identical code
    /// folding): event 61 (the player first): the contents sent; 1.
    /// </summary>
    public override int OnEvent61(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is PlayerCharacter pc)
            UpdateContents(game, mission, pc, 0, false, 0);
        return 1;
    }
}

/// <summary>
/// The mission handlers of the kinds (the static objects 0xD6751C .. 0xD67544 of the original;
/// stateless, so one of each serves every quest).
/// </summary>
public static class MissionHandlers
{
    /// <summary>g_MissionKillMonster (0xD6751C), kind 2.</summary>
    public static readonly MissionKillMonster KillMonster = new();
    /// <summary>g_MissionKillPlayer (0xD67520), kind 12.</summary>
    public static readonly MissionKillPlayer KillPlayer = new();
    /// <summary>g_MissionGatherItemFromMonster (0xD67524), kind 1.</summary>
    public static readonly MissionGatherItemFromMonster GatherItemFromMonster = new();
    /// <summary>g_MissionDeliverItem (0xD67528), kind 3.</summary>
    public static readonly MissionDeliverItem DeliverItem = new();
    /// <summary>g_MissionGatherItemFromNpc (0xD6752C), kind 4.</summary>
    public static readonly MissionGatherItemFromNpc GatherItemFromNpc = new();
    /// <summary>g_MissionDifferentQuestClear (0xD67530), kind 9.</summary>
    public static readonly MissionDifferentQuestClear DifferentQuestClear = new();
    /// <summary>g_MissionChangeItem (0xD67534), kind 10.</summary>
    public static readonly MissionChangeItem ChangeItem = new();
    /// <summary>g_MissionDialog (0xD67538), kind 6.</summary>
    public static readonly MissionDialog Dialog = new();
    /// <summary>g_MissionCatchMonster (0xD6753C), kind 8.</summary>
    public static readonly MissionCatchMonster CatchMonster = new();
    /// <summary>g_MissionTimeCheck (0xD67540), kind 11.</summary>
    public static readonly MissionTimeCheck TimeCheck = new();
    /// <summary>g_MissionTalismanCollection (0xD67544), kind 13.</summary>
    public static readonly MissionTalismanCollection TalismanCollection = new();

    /// <summary>The handler of the mission kind, null for a kind without one (5, 7 and unknown kinds).</summary>
    public static MissionHandler? ForKind(int nKind) => nKind switch
    {
        QuestMissionKind.GatherFromMonster => GatherItemFromMonster,
        QuestMissionKind.KillMonster => KillMonster,
        QuestMissionKind.DeliverItem => DeliverItem,
        QuestMissionKind.GatherFromNpc => GatherItemFromNpc,
        QuestMissionKind.Dialog => Dialog,
        QuestMissionKind.CatchMonster => CatchMonster,
        QuestMissionKind.DifferentQuestClear => DifferentQuestClear,
        QuestMissionKind.ChangeItem => ChangeItem,
        QuestMissionKind.TimeCheck => TimeCheck,
        QuestMissionKind.KillPlayer => KillPlayer,
        QuestMissionKind.Talisman => TalismanCollection,
        _ => null,
    };
}
