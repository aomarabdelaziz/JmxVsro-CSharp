using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer;

// The instance world parts of CGame (Game.cpp): the expel of a world / layer's objects and the
// routing of the instance world messages of the shard manager.

public sealed partial class Game
{
    /// <summary>
    /// CGame::ExpelObjectsOfWorld (sub_4181D0): every character in the world / layer goes (life
    /// state 3), every item on the ground there decays.
    /// </summary>
    /// <remarks>
    /// Deviation: the original gives an item life state 2 with its decay time (it goes in the next
    /// item update); the port gives it life state 3 at once. The structures of the original's
    /// third list are not spawned yet.
    /// </remarks>
    public void ExpelObjectsOfWorld(ushort wWorldID, ushort wLayerID)
    {
        foreach (GameObject obj in _objects.Values.ToArray())
        {
            if (obj.WorldID != wWorldID || obj.LayerID != wLayerID)
                continue;
            if (obj is CharacterObject character)
                character.SetLifeState(3);
            else if (obj is GroundItem item && item.LifeState == 2)
                item.SetLifeState(3);
        }
    }

    /// <summary>
    /// The instance world messages of the shard manager (CGame::ProcessMessage: 0x3C15, 0x3C92,
    /// 0x3CDE, 0x3CE8, 0xBCE6, 0xBD1B) to <see cref="World.GameWorldManager.OnShardMsg"/>.
    /// </summary>
    private void OnInstanceShardMsg(Msg msg)
    {
        if (!Worlds.OnShardMsg(this, msg))
            msg.SkipRemaining();
    }
}
