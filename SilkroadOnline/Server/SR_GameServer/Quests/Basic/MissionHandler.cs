using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Util;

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
}

/// <summary>Kind 2 (vftable 0xB3EDA4; <see cref="QuestMission2"/>): kill monsters.</summary>
public sealed class MissionKillMonster : MissionHandler
{
    /// <summary>Slot 2 (0x91BDB0).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionKillMonster::CheckMission (0x91BDB0)");
        return 0;
    }

    /// <summary>Slot 3 (0x91BE70).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionKillMonster::UpdateContents (0x91BE70)");
        return 0;
    }

    /// <summary>Slot 7 (0x91BBE0): event 4 (the player, the monster last).</summary>
    public override int OnEvent04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionKillMonster::OnEvent04 (0x91BBE0)");
        return 0;
    }
}

/// <summary>Kind 12 (vftable 0xB3EE04; <see cref="QuestMission12"/>): kill players.</summary>
public sealed class MissionKillPlayer : MissionHandler
{
    /// <summary>Slot 2 (0x91C2A0).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionKillPlayer::CheckMission (0x91C2A0)");
        return 0;
    }

    /// <summary>Slot 3 (0x91C350).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionKillPlayer::UpdateContents (0x91C350)");
        return 0;
    }

    /// <summary>Slot 8 (0x91BFF0): event 53.</summary>
    public override int OnEvent53(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionKillPlayer::OnEvent53 (0x91BFF0)");
        return 0;
    }

    /// <summary>sub_91C130: the victim is one the mission counts (level, country, gender, job, region).</summary>
    public static bool IsTarget(QuestMission12 mission, GameObject victim)
    {
        QuestNotes.NotPorted("CMissionKillPlayer::IsTarget (sub_91C130)");
        return false;
    }
}

/// <summary>Kind 1 (vftable 0xB3EE64; <see cref="QuestMission1"/>): gather an item from monsters.</summary>
public sealed class MissionGatherItemFromMonster : MissionHandler
{
    /// <summary>Slot 2 (0x91C7F0).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromMonster::CheckMission (0x91C7F0)");
        return 0;
    }

    /// <summary>Slot 3 (0x91C890).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromMonster::UpdateContents (0x91C890)");
        return 0;
    }

    /// <summary>Slot 7 (0x91C4D0): event 4.</summary>
    public override int OnEvent04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromMonster::OnEvent04 (0x91C4D0)");
        return 0;
    }

    /// <summary>Slot 9 (0x91C660): event 6.</summary>
    public override int OnEvent06(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromMonster::OnEvent06 (0x91C660)");
        return 0;
    }

    /// <summary>Slot 10 (0x91E030): event 9.</summary>
    public override int OnEvent09(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromMonster::OnEvent09 (0x91E030)");
        return 0;
    }

    /// <summary>Slot 16 (0x91C750): event 15.</summary>
    public override int OnEvent15(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromMonster::OnEvent15 (0x91C750)");
        return 0;
    }
}

/// <summary>Kind 3 (vftable 0xB3EEC4; <see cref="QuestMission3"/>): deliver items to an NPC (and get items).</summary>
public sealed class MissionDeliverItem : MissionHandler
{
    /// <summary>Slot 2 (0x91CEB0).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionDeliverItem::CheckMission (0x91CEB0)");
        return 0;
    }

    /// <summary>Slot 3 (0x91CFF0; template Q013 with Dw10C).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionDeliverItem::UpdateContents (0x91CFF0)");
        return 0;
    }

    /// <summary>Slot 5 (0x91CA00): event 1.</summary>
    public override int OnEvent01(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionDeliverItem::OnEvent01 (0x91CA00)");
        return 0;
    }
}

/// <summary>Kind 4 (vftable 0xB3EF24; <see cref="QuestMission4"/>): gather items an NPC gives.</summary>
public sealed class MissionGatherItemFromNpc : MissionHandler
{
    /// <summary>Slot 2 (0x91D140).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromNpc::CheckMission (0x91D140)");
        return 0;
    }

    /// <summary>Slot 3 (0x91D220; template Q013 with Dw6D).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionGatherItemFromNpc::UpdateContents (0x91D220)");
        return 0;
    }
}

/// <summary>Kind 9 (vftable 0xB3EF84; <see cref="QuestMission9"/>): another quest cleared often enough.</summary>
public sealed class MissionDifferentQuestClear : MissionHandler
{
    /// <summary>Slot 2 (0x91D370).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionDifferentQuestClear::CheckMission (0x91D370)");
        return 0;
    }

    /// <summary>Slot 3 (0x91D400).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionDifferentQuestClear::UpdateContents (0x91D400)");
        return 0;
    }
}

/// <summary>Kind 10 (vftable 0xB3EFE4; <see cref="QuestMission10"/>): have an item (changed into).</summary>
public sealed class MissionChangeItem : MissionHandler
{
    /// <summary>Slot 2 (0x91D540).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionChangeItem::CheckMission (0x91D540)");
        return 0;
    }

    /// <summary>Slot 3 (0x91D5E0).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionChangeItem::UpdateContents (0x91D5E0)");
        return 0;
    }
}

/// <summary>Kind 6 (vftable 0xB3F044; <see cref="QuestMission6"/>): talk to an NPC.</summary>
public sealed class MissionDialog : MissionHandler
{
    /// <summary>Slot 2 (0x91DA60).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionDialog::CheckMission (0x91DA60)");
        return 0;
    }

    /// <summary>Slot 3 (0x91DAF0).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionDialog::UpdateContents (0x91DAF0)");
        return 0;
    }

    /// <summary>Slot 5 (0x91D770): event 1.</summary>
    public override int OnEvent01(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionDialog::OnEvent01 (0x91D770)");
        return 0;
    }
}

/// <summary>Kind 8 (vftable 0xB3F0A4; <see cref="QuestMission8"/>): catch a monster.</summary>
public sealed class MissionCatchMonster : MissionHandler
{
    /// <summary>Slot 2 (0x91DC40).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionCatchMonster::CheckMission (0x91DC40)");
        return 0;
    }

    /// <summary>Slot 3 (0x91DD10).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionCatchMonster::UpdateContents (0x91DD10)");
        return 0;
    }
}

/// <summary>Kind 11 (vftable 0xB3F104; <see cref="QuestMission11"/>): the time limit.</summary>
public sealed class MissionTimeCheck : MissionHandler
{
    /// <summary>Slot 2 (0x91DE60).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionTimeCheck::CheckMission (0x91DE60)");
        return 0;
    }

    /// <summary>Slot 3 (0x91DEE0).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionTimeCheck::UpdateContents (0x91DEE0)");
        return 0;
    }
}

/// <summary>Kind 13 (vftable 0xB3F164; <see cref="QuestMission13"/>): a talisman (collection book theme) collected.</summary>
public sealed class MissionTalismanCollection : MissionHandler
{
    /// <summary>Slot 2 (0x91E050).</summary>
    public override byte CheckMission(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode)
    {
        QuestNotes.NotPorted("CMissionTalismanCollection::CheckMission (0x91E050)");
        return 0;
    }

    /// <summary>Slot 3 (0x91E110).</summary>
    public override int UpdateContents(Game game, QuestMission mission, PlayerCharacter pc, int nArg, bool bCode, int nZero)
    {
        QuestNotes.NotPorted("CMissionTalismanCollection::UpdateContents (0x91E110)");
        return 0;
    }

    /// <summary>Slot 22 (0x91E030, the body of CMissionGatherItemFromMonster's slot 10: identical code folding): event 61.</summary>
    public override int OnEvent61(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CMissionTalismanCollection::OnEvent61 (0x91E030)");
        return 0;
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
