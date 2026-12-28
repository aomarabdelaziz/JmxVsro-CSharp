using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Basic;

// CBasicQuest's event handlers, slots 21 .. 54 (RaiseEvent's targets).
public abstract partial class BasicQuest
{
    /// <summary>
    /// Slot 21 (vf21): event 2, the hour changed. Real-time quests use the local hour, the others the
    /// game hour. The step 19 -> 20 (time kind 1) or 3 -> 4 (time kind 2) refills the repeat count.
    /// 0 when the quest is not ready, else the hour.
    /// </summary>
    public virtual int OnEvent02(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || Condition == null)
            return 0;
        int nHour = (Condition.Flags & QuestCondition.FlagRealTime) != 0
            ? DateTime.Now.Hour
            : game.Quests.Server.GetGameHour();
        if (Condition.LastHour == nHour)
            return nHour;
        if ((Condition.TimeKind == 1 && Condition.LastHour == 19 && nHour == 20) ||
            (Condition.TimeKind == 2 && Condition.LastHour == 3 && nHour == 4))
            Condition.RepeatLeft = Condition.RepeatMax;
        Condition.LastHour = nHour;
        return nHour;
    }

    /// <summary>Slot 22 (vf22): event 1: the talk of a quest NPC (the NPC, the player last): the quest script's talk, the menus.</summary>
    public virtual int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent01 (vf22)");
        return 0;
    }

    /// <summary>Slot 23 (vf23): event 5: the quest data job of the player done (the operation as the kind).</summary>
    public virtual int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent05 (vf23)");
        return 0;
    }

    /// <summary>Slot 24 (vf24): event 4: a monster killed (the player, the monster last).</summary>
    public virtual int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent04 (vf24)");
        return 0;
    }

    /// <summary>Slot 25 (vf25): event 53: a player killed.</summary>
    public virtual int OnEvent53(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent53 (vf25)");
        return 0;
    }

    /// <summary>Slot 26 (vf26): event 6: a monster drops (the monster, the player last).</summary>
    public virtual int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent06 (vf26)");
        return 0;
    }

    /// <summary>Slot 27 (vf27): event 9: an item picked up.</summary>
    public virtual int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent09 (vf27)");
        return 0;
    }

    /// <summary>Slot 28 (nullsub_6): event 7; 0.</summary>
    public virtual int OnEvent07(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 29 (vf29): event 8: the request 0x70D9 (the time limit dropped).</summary>
    public virtual int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent08 (vf29)");
        return 0;
    }

    /// <summary>Slot 30 (vf30): event 10: the talk at an NPC ends.</summary>
    public virtual int OnEvent10(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent10 (vf30)");
        return 0;
    }

    /// <summary>Slot 31 (vf31): event 11: the talk menu items of an NPC.</summary>
    public virtual int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent11 (vf31)");
        return 0;
    }

    /// <summary>Slot 32 (vf32): event 14: the quest timer (the time limit counts down).</summary>
    public virtual int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent14 (vf32)");
        return 0;
    }

    /// <summary>Slot 33 (vf33): event 15: an item used.</summary>
    public virtual int OnEvent15(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent15 (vf33)");
        return 0;
    }

    /// <summary>Slot 34 (vf34): event 21.</summary>
    public virtual int OnEvent21(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent21 (vf34)");
        return 0;
    }

    /// <summary>Slot 35 (nullsub_6): event 17; 0.</summary>
    public virtual int OnEvent17(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 36 (vf36): event 20: the quest block reset (ResetQuestBlock).</summary>
    public virtual int OnEvent20(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent20 (vf36)");
        return 0;
    }

    /// <summary>Slot 37 (nullsub_6): event 23; 0.</summary>
    public virtual int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 38 (nullsub_6): event 24; 0.</summary>
    public virtual int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 39 (nullsub_6): event 25; 0.</summary>
    public virtual int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 40 (vf40): event 54: a unique died (the script's UNIQUE_DEAD).</summary>
    public virtual int OnEvent54(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent54 (vf40)");
        return 0;
    }

    /// <summary>Slot 41 (nullsub_6): event 29; 0.</summary>
    public virtual int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 42 (nullsub_6): event 30; 0.</summary>
    public virtual int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 43 (vf43): event 26.</summary>
    public virtual int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent26 (vf43)");
        return 0;
    }

    /// <summary>Slot 44 (nullsub_6): event 27; 0.</summary>
    public virtual int OnEvent27(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 45 (nullsub_6): event 28; 0.</summary>
    public virtual int OnEvent28(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 46 (vf46): the events 32, 33 and 59 (one body).</summary>
    public virtual int OnEvent32(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent32 (vf46)");
        return 0;
    }

    /// <summary>Slot 47 (vf46, the body of slot 46): event 33.</summary>
    public virtual int OnEvent33(Game game, GameObject? obj, int nEvent, int nKind, object? other) => OnEvent32(game, obj, nEvent, nKind, other);

    /// <summary>Slot 48 (vf46, the body of slot 46): event 59.</summary>
    public virtual int OnEvent59(Game game, GameObject? obj, int nEvent, int nKind, object? other) => OnEvent32(game, obj, nEvent, nKind, other);

    /// <summary>Slot 49 (nullsub_6): event 38; 0.</summary>
    public virtual int OnEvent38(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 50 (nullsub_6): event 39; 0.</summary>
    public virtual int OnEvent39(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 51 (nullsub_6): event 40; 0.</summary>
    public virtual int OnEvent40(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 52 (nullsub_6): event 12; 0.</summary>
    public virtual int OnEvent12(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 53 (vf53): event 60: the reward choice (0x7515).</summary>
    public virtual int OnEvent60(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent60 (vf53)");
        return 0;
    }

    /// <summary>Slot 54 (vf54): event 61.</summary>
    public virtual int OnEvent61(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CBasicQuest::OnEvent61 (vf54)");
        return 0;
    }
}
