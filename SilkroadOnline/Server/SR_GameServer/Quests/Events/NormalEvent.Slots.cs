using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Events;

// CNormalEvent's own slots 17 .. 45 and its helpers.
public abstract partial class NormalEvent
{
    /// <summary>Slot 17 (vf17 0x92E380): the event set up after its script: the flags (one drop item, an event, automatic, global), SetupConfig (a failure asserted and logged "Quest SetupConfig fail : %d"), the pay items checked, the NPCs, the cumulative ratios and the first drop item.</summary>
    public override int Initialize(Game game)
    {
        QuestNotes.NotPorted("CNormalEvent::Initialize (vf17 0x92E380)");
        return 0;
    }

    /// <summary>Slot 18 (vf18 0x92E540): the event set up from its script function (InsertScriptData): the flags, the script data copied, the pay items checked, the NPCs, the cumulative ratios and the first drop item.</summary>
    public override int InitializeFromEventList(Game game, string scriptName)
    {
        QuestNotes.NotPorted("CNormalEvent::InitializeFromEventList (vf18 0x92E540)");
        return 1;
    }

    /// <summary>Slot 21 (pure): the set-up of the derived event (CEventAType: 1).</summary>
    public abstract int SetupConfig(Game game);

    /// <summary>Slot 22 (0x529760, mov eax, 1 / ret 0xC): 1.</summary>
    public virtual int Slot22(Game game, uint dwArg1, uint dwArg2, uint dwArg3) => 1;

    /// <summary>Slot 23 (0x677A00, ret 4): 1.</summary>
    public virtual int Slot23(Game game, uint dwArg1) => 1;

    /// <summary>Slot 24 (0x9856E0, ret 8): 1.</summary>
    public virtual int Slot24(Game game, uint dwArg1, uint dwArg2) => 1;

    /// <summary>Slot 25 (vf25 0x92F130): the pay item of the event given to the player.</summary>
    public virtual int GiveEventItems(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CNormalEvent::GiveEventItems (vf25 0x92F130)");
        return 0;
    }

    /// <summary>Slot 26 (vf26 0x92EE90): the reward of the event given to the player.</summary>
    public virtual int GiveReward(Game game, PlayerCharacter pc, GameObject? source)
    {
        QuestNotes.NotPorted("CNormalEvent::GiveReward (vf26 0x92EE90)");
        return 0;
    }

    /// <summary>Slot 27 (vf27 0x92E9A0; CQuestBase::RegisterAtItemObj): the event registered at the reference object of the drop item code name, in the map the use of an item reads.</summary>
    public virtual int CheckItemCodeName(Game game, string codeName) => RegisterAtItemObj(game, codeName);

    /// <summary>Slot 28 (vf28 0x92F740): the NPCs of the event found, their handlers and talk menu.</summary>
    public virtual int SetupNPCs(Game game)
    {
        QuestNotes.NotPorted("CNormalEvent::SetupNPCs (vf28 0x92F740)");
        return 0;
    }

    /// <summary>Slot 29 (nullsub_6 0x92F270): event 1 with mode 1; 0.</summary>
    public virtual int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 30 (vf30 0x92EB60): the talk of the event NPC (event 1 with mode 0).</summary>
    public virtual int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CNormalEvent::OnEvent30 (vf30 0x92EB60)");
        return 0;
    }

    /// <summary>Slot 31 (vf31 0x92F880): the reward of the event from _RefEventReward(Items).</summary>
    public virtual int LoadReward(Game game, uint dwEventID)
    {
        QuestNotes.NotPorted("CNormalEvent::LoadReward (vf31 0x92F880)");
        return 0;
    }

    /// <summary>Slot 32 (vf32 0x92FB20): one reward item chosen by the ratios (reward type 2).</summary>
    public virtual int PickRandomReward(Game game)
    {
        QuestNotes.NotPorted("CNormalEvent::PickRandomReward (vf32 0x92FB20)");
        return 0;
    }

    /// <summary>Slot 33 (vf33 0x92FBE0): the player has room for the reward items.</summary>
    public virtual int HasRewardSlots(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CNormalEvent::HasRewardSlots (vf33 0x92FBE0)");
        return 0;
    }

    /// <summary>Slot 34 (sub_929540; folded with CBasicQuest slot 100): the items of the code name taken from the player.</summary>
    public virtual int TakeItems(Game game, GameObject obj, string codeName, int nCount)
    {
        QuestNotes.NotPorted("CNormalEvent::TakeItems (sub_929540)");
        return 0;
    }

    /// <summary>Slot 35 (vf35 0x92FCB0): the reward items' choice marks cleared.</summary>
    public virtual int ClearRewardSelection(Game game)
    {
        QuestNotes.NotPorted("CNormalEvent::ClearRewardSelection (vf35 0x92FCB0)");
        return 0;
    }

    /// <summary>Slot 36 (vf36): event 1, the talk at an event NPC (slot 29 or 30 by the mode).</summary>
    public virtual int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CNormalEvent::OnEvent01 (vf36)");
        return 0;
    }

    /// <summary>Slot 37 (vf37): event 4, a monster killed.</summary>
    public virtual int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CNormalEvent::OnEvent04 (vf37)");
        return 0;
    }

    /// <summary>Slot 38 (vf38): event 6, a monster drops.</summary>
    public virtual int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CNormalEvent::OnEvent06 (vf38)");
        return 0;
    }

    /// <summary>Slot 39 (nullsub_6): event 9; 0.</summary>
    public virtual int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 40 (vf40 0x92F280): event 11, the talk menu item of the event enabled for the object (or the script function GET_AVAILABLE_INTERACTION run).</summary>
    public virtual int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CNormalEvent::OnEvent11 (vf40 0x92F280)");
        return 0;
    }

    /// <summary>Slot 41 (nullsub_6): event 15; 0.</summary>
    public virtual int OnEvent15(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 42 (nullsub_6): event 21; 0.</summary>
    public virtual int OnEvent21(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 43 (nullsub_6): event 20; 0.</summary>
    public virtual int OnEvent20(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 44 (nullsub_6): event 28; 0.</summary>
    public virtual int OnEvent28(Game game, GameObject? obj, int nEvent, int nKind, object? other) => 0;

    /// <summary>Slot 45 (vf45): event 60, the reward choice (0x7515).</summary>
    public virtual int OnEvent60(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QuestNotes.NotPorted("CNormalEvent::OnEvent60 (vf45)");
        return 0;
    }

    /// <summary>sub_92F500: the cumulative ratios of the pay items.</summary>
    public void BuildCumulativeRatios()
    {
        QuestNotes.NotPorted("CNormalEvent::BuildCumulativeRatios (sub_92F500)");
    }

    /// <summary>sub_92F540: a random pay item index by the event's rule.</summary>
    public int PickPayItemIndex(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CNormalEvent::PickPayItemIndex (sub_92F540)");
        return 0;
    }

    /// <summary>sub_92FD10: GiveReward == 1.</summary>
    public bool GiveRewardOk(Game game, GameObject? source, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CNormalEvent::GiveRewardOk (sub_92FD10)");
        return false;
    }

    /// <summary>sub_92DFD0: the script function "&lt;name&gt;()" run in the event scripts' state (the script files loaded first), then the event script data copied into the event. 1; 0 (logged "%s - Failed Run Script. Error:%s", asserted) when the script fails.</summary>
    public int InsertScriptData(Game game, string scriptName)
    {
        QuestNotes.NotPorted("CNormalEvent::InsertScriptData (sub_92DFD0)");
        return 0;
    }

    /// <summary>The pay item check of slots 17 / 18 (the same code in both): every pay item code name must name a reference object and have a count (when counts were given). 1, else 0 (asserted and logged).</summary>
    public int CheckPayItems(Game game)
    {
        QuestNotes.NotPorted("CNormalEvent::CheckPayItems (CheckPayItems)");
        return 0;
    }
}
