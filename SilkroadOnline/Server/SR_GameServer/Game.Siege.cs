using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer;

/// <summary>The siege fortress manager of the game (CSiegeFortressMgr, g_SiegeFortressMgr 0xD158C8).</summary>
public sealed partial class Game
{
    private SiegeFortressManager? _siege;

    /// <summary>CSiegeFortressMgr: the fortresses of the shard (made on first use; <see cref="Initialize"/> loads them).</summary>
    public SiegeFortressManager Siege => _siege ??= new SiegeFortressManager(this);
}
