using JmxVsro.BSNet;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer.World;

// The siege helpers of the world manager (EventArg.cpp: CGameWorldMgr::SendToWorldLayer
// sub_5F86C0, Sub5F8890, Sub5F89E0, SendFortressGuildInfo sub_5F8A60).
public sealed partial class GameWorldManager
{
    /// <summary>
    /// CGameWorldMgr::SendToWorldLayer (sub_5F86C0): the message to the players of the world
    /// (low WORD of the key) and layer (high WORD) as one agent multicast
    /// (<see cref="GameWorld.SendToInstance"/>); false (asserted, the message consumed) without the
    /// world.
    /// </summary>
    public bool SendToWorldLayer(Game game, uint dwWorldLayer, Msg msg)
    {
        if (FindWorld(unchecked((ushort)dwWorldLayer)) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::SendToWorldLayer: no world " + (ushort)dwWorldLayer);
            msg.SkipRemaining();
            return false;
        }
        return world.SendToInstance(game.Map.Multicast, unchecked((ushort)(dwWorldLayer >> 16)), msg) != 0;
    }

    /// <summary>
    /// CGameWorldMgr::Sub5F8890: slot 37 of the world of the key's low WORD (the structure info of
    /// a fortress world, <see cref="SiegeGameWorld.Slot37"/>); 0 (asserted) without the world, 0 for
    /// another kind of world (CGameWorld::vf37).
    /// </summary>
    public int Sub5F8890(Game game, uint dwWorld)
    {
        GameWorld? world = FindWorld(unchecked((ushort)dwWorld));
        if (world == null)
        {
            Diagnostics.AssertFail("CGameWorldMgr::Sub5F8890: no world " + (ushort)dwWorld);
            return 0;
        }
        return world is SiegeGameWorld siege ? siege.Slot37(game) : 0;
    }

    /// <summary>
    /// CGameWorldMgr::Sub5F89E0: slot 44 of a siege world (the heart break time is over); false for
    /// another world (IsSiegeWorld; a siege world is one of the manager, so the original's
    /// missing-world assert cannot happen).
    /// </summary>
    public bool Sub5F89E0(ushort wWorldID) => FindWorld(wWorldID) is SiegeGameWorld siege && siege.Slot44;

    /// <summary>
    /// CGameWorldMgr::SendFortressGuildInfo (sub_5F8A60): CGameWorld::vf46 of the world of the
    /// key's low WORD with its layer (high WORD): each player of the guild there gets its fortress
    /// guild info (<see cref="Objects.PlayerCharacter.SendFortressGuildInfo"/>); asserted without the
    /// world or the layer.
    /// </summary>
    public void SendFortressGuildInfo(Game game, uint dwWorldLayer, uint dwGuildID)
    {
        if (FindWorld(unchecked((ushort)dwWorldLayer)) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::SendFortressGuildInfo: no world " + (ushort)dwWorldLayer);
            return;
        }
        if (world.GetLayer(unchecked((ushort)(dwWorldLayer >> 16))) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::SendFortressGuildInfo: no layer");
            return;
        }
        foreach (Objects.PlayerObject obj in layer.Users.Values)
        {
            if (obj is Objects.PlayerCharacter pc && pc.GuildID == dwGuildID)
                pc.SendFortressGuildInfo(game);
        }
    }
}
