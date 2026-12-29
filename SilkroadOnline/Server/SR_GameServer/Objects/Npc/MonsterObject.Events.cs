using JmxVsro.GameServer.Events;

namespace JmxVsro.GameServer.Objects.Npc;

// The tick events of a monster (GObjMob.cpp: CGObjMob::FireTickEvent, OnTick1s, OnTick60s).
public sealed partial class MonsterObject
{
    /// <summary>The event of the 1 s tick (CGObjMob::OnTick1s).</summary>
    public const int Tick1sEvent = 31;
    /// <summary>The event of the 60 s tick (CGObjMob::OnTick60s).</summary>
    public const int Tick60sEvent = 20;

    // The schedules of CGObjChar::Init for a monster: 60 s, then 1 s (the order of registration).
    private const float Tick1sPeriod = 1f;
    private const float Tick60sPeriod = 60f;
    private float _tick1sElapsed;
    private float _tick60sElapsed;

    /// <summary>
    /// CGObjMob::FireTickEvent: unless the event is blocked, kind 1 with the monster as the
    /// argument.
    /// </summary>
    public void FireTickEvent(int nEvent) => FireObjectEvent(GameEvents.KindNotify, nEvent);

    /// <summary>CGObjMob::OnTick1s (vf364, 0x4C2070): the event 31.</summary>
    public void OnTick1s() => FireTickEvent(Tick1sEvent);

    /// <summary>CGObjMob::OnTick60s (vf366, 0x4C1F30): the event 20.</summary>
    public void OnTick60s() => FireTickEvent(Tick60sEvent);

    /// <summary>
    /// The monster's schedules (CGObjChar::Init registers OnSchedule60s and OnSchedule1s for a
    /// monster): <see cref="OnTick60s"/> every 60 s, then <see cref="OnTick1s"/> every second.
    /// </summary>
    protected override void OnScheduleTick(float fElapsed)
    {
        _tick60sElapsed += fElapsed;
        if (_tick60sElapsed >= Tick60sPeriod)
        {
            _tick60sElapsed -= Tick60sPeriod;
            OnTick60s();
        }
        _tick1sElapsed += fElapsed;
        if (_tick1sElapsed >= Tick1sPeriod)
        {
            _tick1sElapsed -= Tick1sPeriod;
            OnTick1s();
        }
    }
}
