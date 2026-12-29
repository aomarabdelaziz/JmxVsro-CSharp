using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// The tutorial quests whose dialog mission a player event completes: CQTUTORIAL2_CH_1 / EU_1
/// (event 38), CQTUTORIAL2_CH_2 / EU_2 (event 39), the step 3 quests (event 12) and the step 6
/// quests (event 40). Their slots 58, 61, 62 and 63 are one shape each (groups Q055, the folded
/// sub_882BD0 / sub_882B10 / sub_882AC0, sub_884A50 / sub_87DF40 / sub_87DEF0, sub_87F4B0 /
/// sub_87F3F0 / sub_885A90, sub_889650 / sub_889590 / sub_88A5C0): the player's handler of the
/// event registered in the volatile quest data (RegisterEventHandler(1, quest ID, event)) before
/// CBasicQuest's start / resume, taken off before its close / drop.
/// </summary>
/// <remarks>
/// A refactor of the port: the original has the four slots once per event. The original writes
/// the handler through the volatile data of a player without quest data (a null dereference);
/// the port does not register the handler then.
/// </remarks>
public abstract class TutorialEventQuest : TutorialQuest
{
    /// <summary>The quest of the code name with its player event, its handler slot and contents.</summary>
    /// <param name="codeName">The code name.</param>
    /// <param name="nEvent">The player event of the dialog mission (12, 38, 39 or 40).</param>
    /// <param name="nHandlerSlot">The <see cref="BasicQuestHandlerSlot"/> the handler is kept in.</param>
    /// <param name="contents">The contents string the resume sends with a reward.</param>
    protected TutorialEventQuest(string codeName, int nEvent, int nHandlerSlot, string contents) : base(codeName)
    {
        PlayerEvent = nEvent;
        HandlerSlot = nHandlerSlot;
        EventContents = contents;
    }

    /// <summary>The player event of the dialog mission.</summary>
    public int PlayerEvent { get; }

    /// <summary>The slot of the volatile quest data the event's handler is kept in.</summary>
    public int HandlerSlot { get; }

    /// <summary>The quest's contents string (SN_CON_*).</summary>
    public string EventContents { get; }

    /// <summary>
    /// Slot 58 (CQTUTORIAL2_CH_1 0x87C7E0 / EU_1 0x882B50 group Q055, CH_2 0x87DF80 / EU_2 0x8849D0,
    /// CH_3 0x87F430 / EU_3 0x885AE0, CH_6 0x8895D0 / EU_6 0x88A610 group Q059): the event handler,
    /// then CBasicQuest::ResumeQuest; with a reward the contents string (index 1, one value 1, not
    /// sent). The base slot's result.
    /// </summary>
    public override int ResumeQuest(Game game, PlayerCharacter pc)
    {
        RegisterPlayerEvent(pc);
        int nResult = base.ResumeQuest(game, pc);
        if (HasReward(game, pc) != 0)
            pc.UpdateQuestContentsString(game, ID, 1, EventContents, 1, 1, 0, 0, 0, true);
        return nResult;
    }

    /// <summary>
    /// Slot 61 (sub_882BD0 CH_1 / EU_1, sub_884A50 CH_2 / EU_2, sub_87F4B0 the step 3 quests,
    /// sub_889650 the step 6 quests): the event handler, then CBasicQuest::StartQuest.
    /// </summary>
    public override int StartQuest(Game game, PlayerCharacter pc)
    {
        RegisterPlayerEvent(pc);
        return base.StartQuest(game, pc);
    }

    /// <summary>
    /// Slot 62 (sub_882B10, sub_87DF40, sub_87F3F0, sub_889590): the event handler off, then
    /// CBasicQuest::CloseQuest.
    /// </summary>
    public override int CloseQuest(Game game, PlayerCharacter pc)
    {
        if (pc.Quests.Find(ID) is { } entry)
            pc.UnregisterEventHandler(GetHandler(entry, HandlerSlot));
        return base.CloseQuest(game, pc);
    }

    /// <summary>
    /// Slot 63 (sub_882AC0, sub_87DEF0, sub_885A90, sub_88A5C0): a ready quest takes the event
    /// handler off, then CBasicQuest::DropQuest.
    /// </summary>
    public override int DropQuest(Game game, PlayerCharacter pc, int nArg)
    {
        if (Ready != 0 && pc.Quests.Find(ID) is { } entry)
            pc.UnregisterEventHandler(GetHandler(entry, HandlerSlot));
        return base.DropQuest(game, pc, nArg);
    }

    // RegisterEventHandler(1, quest ID, event) into the volatile quest data.
    private void RegisterPlayerEvent(PlayerCharacter pc)
    {
        if (pc.Quests.Find(ID) is { } entry)
            entry.Volatile[HandlerSlot] = pc.RegisterEventHandler(1, ID, unchecked((uint)PlayerEvent));
    }
}
