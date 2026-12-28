using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// CBasicQuest (BasicQuest.h/.cpp; vftable of 103 slots): the quest object of the quest scripts.
/// Its script (QuestBase.cpp's functions) fills the quest's conditions, NPCs and missions; the
/// event raises of the quest manager reach the handler slots 21 .. 54 through RaiseEvent.
/// </summary>
/// <remarks>Not ported yet: the slots of the quest (the set-up from the script, the handlers, the missions and the reward).</remarks>
public abstract class BasicQuest : QuestObject
{
    /// <summary>CBasicQuest::ctor (0x91E200).</summary>
    protected BasicQuest(string codeName) : base(codeName)
    {
    }

    /// <inheritdoc/>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        QuestNotes.NotPorted("the event raise of a quest (CBasicQuest::RaiseEvent)");
        return 0;
    }

    /// <inheritdoc/>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("the acceptance of a quest (CBasicQuest slot 3)");
        return 0;
    }

    /// <inheritdoc/>
    public override int Uninitialize(Game game) => 0;

    /// <summary>Slot 15 (jmp sub_869B60): the quest script files run again.</summary>
    public override void Slot15(Game game) => game.Quests.Scripts.LoadQuestFiles();
}

/// <summary>CQuestAType: a quest of the quest list ("QUEST_LIST()", QuestScripts_CreateQuest sub_916330).</summary>
public sealed class QuestAType(string codeName) : BasicQuest(codeName)
{
    /// <inheritdoc/>
    public override int Initialize(Game game)
    {
        QuestNotes.NotPorted("the set-up of a listed quest (CQuestAType)");
        return 0;
    }

    /// <inheritdoc/>
    public override int InitializeFromQuestList(Game game)
    {
        QuestNotes.NotPorted("the set-up of a listed quest (CQuestAType)");
        return 1;
    }
}
