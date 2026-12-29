namespace JmxVsro.GameServer.Objects.Npc;

// The IGObj slot of a talking NPC the quest classes of the special group call (CQSP_ALL_POTION_1 / 2
// event 11).
public sealed partial class NpcNpcObject
{
    /// <summary>
    /// CGObjChar::SetAvailableInteractionPerGObj (slot 156, GObjChar.cpp): the interaction (its
    /// BYTE) joins the set of the player that selected the NPC last (m_setInteractionPerGObj),
    /// once. True (the original returns what the find / insert leaves in eax).
    /// </summary>
    /// <remarks>
    /// The quests call it from the NPC's event 11, which <see cref="WriteAvailableInteractions"/>
    /// raises after it copied the NPC's interactions into the set and before it writes the set.
    /// </remarks>
    public bool SetAvailableInteractionPerGObj(uint dwKind)
    {
        _interactionsPerTalker.Add(unchecked((byte)dwKind));
        return true;
    }
}
