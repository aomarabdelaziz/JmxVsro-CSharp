namespace JmxVsro.GameServer.Objects.Npc;

// The IGObj slot of a monster the quest code calls (GObjMob.cpp).
public sealed partial class MonsterObject
{
    /// <summary>
    /// CGObjMob::ActivateAI (slot 191): the command source hears event 30 (on) or 31 (off); its
    /// answer, 0 without a command source.
    /// </summary>
    public int ActivateAI(bool bOn) => OnCommandEvent(bOn ? 30 : 31, 0, 0);
}
