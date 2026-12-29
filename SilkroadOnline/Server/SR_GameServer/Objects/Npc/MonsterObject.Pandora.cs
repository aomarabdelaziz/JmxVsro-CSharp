using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.ServerEvents;

namespace JmxVsro.GameServer.Objects.Npc;

// The pandora box of an event daemon and the monsters it summons (GObjMob.cpp: FindEventDaemon,
// RegisterSummonedMobDeadHandler, RegisterPandoraDeadHandler and the handlers of the namespace
// PANDORA_BOX_100LV).
public sealed partial class MonsterObject
{
    /// <summary>
    /// CGObjMob::FindEventDaemon (GObjMob.cpp:581): the first action of the daemon of
    /// <see cref="DaemonName"/> (CGEventDaemon::FindFirstActionByName) as its object spawner; null
    /// without a name or a daemon.
    /// </summary>
    /// <remarks>The original casts the action without a check; a first action that is no object spawner gives null here.</remarks>
    public EventDaemonObjSpawner? FindEventDaemon(Game game)
    {
        if (DaemonName.Length == 0)
            return null;
        return game.EventDaemons.FindFirstActionByName(DaemonName) as EventDaemonObjSpawner;
    }

    /// <summary>
    /// CGObjMob::RegisterSummonedMobDeadHandler (GObjMob.cpp:601): a monster of a pandora box's wave
    /// gets <see cref="OnSummonedMobDead"/> for its removal (kind 0, event 1).
    /// </summary>
    public void RegisterSummonedMobDeadHandler(Game game) =>
        EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Removed, new OnSummonedMobDead(game));

    /// <summary>
    /// CGObjMob::RegisterPandoraDeadHandler (GObjMob.cpp:607): the box becomes special of kind 1 (its
    /// HP per mille in the spawn data) and gets <see cref="OnPandoraDead"/> for its removal (kind 0,
    /// event 1).
    /// </summary>
    public void RegisterPandoraDeadHandler(Game game)
    {
        Flags |= NpcFlags.Special;
        SpecialKind = 1;
        EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Removed, new OnPandoraDead(game));
    }

    /// <summary>
    /// PANDORA_BOX_100LV::OnSummonedMobDead (vftable slot 1 0x4C2340): a monster of the box's wave
    /// left the game {object, DWORD}: the live count of the wave (By274 of the daemon's spawn data)
    /// goes down. 2.
    /// </summary>
    public sealed class OnSummonedMobDead(Game game) : GameEventHandler
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            object? obj = arg.ReadObject();
            arg.ReadUInt32();
            if (obj is MonsterObject mob && mob.FindEventDaemon(game)?.SpawnData is { } spawn)
                --spawn.By274;
            return 2;
        }
    }

    /// <summary>
    /// PANDORA_BOX_100LV::OnPandoraDead (vftable slot 1 0x4C23B0): the box left the game {object,
    /// DWORD}: its daemon ends (<see cref="KillEventDaemon"/>). 2.
    /// </summary>
    public sealed class OnPandoraDead(Game game) : GameEventHandler
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            object? obj = arg.ReadObject();
            arg.ReadUInt32();
            if (obj is MonsterObject mob)
                mob.KillEventDaemon(game);
            return 2;
        }
    }
}
