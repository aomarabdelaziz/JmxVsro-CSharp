using JmxVsro.GameServer.Events;

namespace JmxVsro.GameServer.Objects.Npc;

// The tick events of a monster (GObjMob.cpp: CGObjMob::FireTickEvent, OnTick1s, OnTick60s).
public sealed partial class MonsterObject
{
    /// <summary>The event of the 1 s tick (CGObjMob::OnTick1s).</summary>
    public const int Tick1sEvent = 31;
    /// <summary>The event of the 60 s tick (CGObjMob::OnTick60s).</summary>
    public const int Tick60sEvent = 20;

    /// <summary>
    /// CGObjMob::FireTickEvent: unless the event is blocked, kind 1 with the monster as the
    /// argument. The callers (the monster's 1 s / 60 s ticks) come with the monster update.
    /// </summary>
    public void FireTickEvent(int nEvent) => FireObjectEvent(GameEvents.KindNotify, nEvent);
}
