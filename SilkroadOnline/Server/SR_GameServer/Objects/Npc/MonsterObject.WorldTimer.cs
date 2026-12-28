namespace JmxVsro.GameServer.Objects.Npc;

// The world timer of a class 7 monster and the event daemon of a monster (GObjMob.cpp:
// CGObjMob::Initialize's class 7 part, Update's world timer, CanDropItem's x4, KillEventDaemon
// 0x612240's caller).
public sealed partial class MonsterObject
{
    /// <summary>The monster class with the world timer (GetMonsterClass 7).</summary>
    public const byte WorldTimerClass = 7;
    /// <summary>The milliseconds of the world timer (m_nWorldTimer 300000).</summary>
    public const int WorldTimerMs = 300000;

    private int _worldTimer;

    /// <summary>+1CF4 m_bWorldTimer: the world timer runs (it also quadruples the drop chance, slot 397).</summary>
    public bool HasWorldTimer { get; private set; }

    /// <summary>The milliseconds left of the world timer (m_nWorldTimer).</summary>
    public int WorldTimer => _worldTimer;

    /// <summary>
    /// m_strDaemonName: the job name of the event daemon that spawned the monster (RegisterPandora,
    /// SpawnMonsters of a pandora box); empty for the others.
    /// </summary>
    public string DaemonName { get; internal set; } = string.Empty;

    /// <summary>
    /// The class 7 part of CGObjMob::Initialize (slot 212): a class 7 monster in a world that is not
    /// one the scrolls may not be used in (CGameWorldMgr::Sub5F6C90 false) gets the world timer of
    /// 300 s.
    /// </summary>
    /// <remarks>The port runs it after the initialisation that has no game (the spawn's caller). Always true.</remarks>
    internal bool InitWorldTimer(Game game)
    {
        if (Class == WorldTimerClass && !game.IsNoScrollWorld(WorldID))
        {
            HasWorldTimer = true;
            _worldTimer = WorldTimerMs;
        }
        return true;
    }

    // The world timer part of CGObjMob::Update: the elapsed milliseconds; at 0 the event daemon
    // dies and the monster leaves (3), at every later update again.
    private void TickWorldTimer(Game? game, float fElapsed)
    {
        if (!HasWorldTimer)
            return;
        _worldTimer = (int)(_worldTimer - fElapsed * 1000.0);
        if (_worldTimer <= 0)
        {
            if (game != null)
                KillEventDaemon(game);
            SetLifeState(3);
        }
    }

    /// <summary>
    /// CGObjMob::KillEventDaemon (GObjMob.cpp:590): with a first action of the daemon of
    /// <see cref="DaemonName"/> (FindEventDaemon) the daemon of the name dies.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the FinishPandora of that action (CEDA_ObjSpawner, its pandora box m_dw278 is
    /// set only by the quest event CQEV_PANDORA_BOX_100LV::OnUseBox, Phase 8; before it the call
    /// does nothing).
    /// </remarks>
    public void KillEventDaemon(Game game)
    {
        if (game.EventDaemons.FindFirstActionByName(DaemonName) is null)
            return;
        game.EventDaemons.KillByName(DaemonName);
    }
}
