using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer;

// The move of a player to another place (CGObjPC::MoveTo): every teleport, return and GM move
// goes through the lobby as a server move, to this game server or another.
public sealed partial class Game
{
    /// <summary>CGame::IsGameServerOnline (sub_411780): the body is a running game server of the shard (this one included once it runs).</summary>
    public bool IsGameServerOnline(ushort wBodyID) => _onlineGameServers.Contains(wBodyID);

    /// <summary>
    /// CGObjPC::MoveTo (slot 222, 0x4DF590): the player moves to <paramref name="wRegionID"/> /
    /// <paramref name="position"/> of world <paramref name="wWorldID"/> and layer
    /// <paramref name="wLayerID"/>. A region 0 or one without a reference row fails, a layer 0
    /// asserts and fails, and the region's game server (AssocServer, the position of the farm's
    /// game servers) must run. The player's actions stop, it leaves the world, the target becomes
    /// its next world, a world one can return to is written into the record, and the player is
    /// disconnected with <paramref name="byMode"/> (2 a server move, 3 a direct one): the lobby
    /// saves it and the shard manager sends it to the target's game server.
    /// </summary>
    /// <remarks>The closing of the trade and stall comes with Phases 6 / 3.</remarks>
    public bool MovePlayer(PlayerCharacter player, ushort wWorldID, ushort wLayerID, ushort wRegionID, Vector3 position, byte byMode)
    {
        if (wRegionID == 0)
            return false;
        if (wLayerID == 0)
        {
            Diagnostics.AssertFail("CGObjPC::MoveTo: layer 0");
            return false;
        }
        if (_services.RefData.FindRegion(wRegionID) is not { } region)
            return false;
        ushort wServerID = ServerIndex.GetBodyID(unchecked((byte)region.AssocServer));
        if (!IsGameServerOnline(wServerID))
            return false;

        CloseTradeAndStall(player);
        player.StopActions(SkillEngine);
        player.LeaveWorld();
        GameWorldContext next = player.NextWorld;
        next.WorldID = wWorldID;
        next.LayerID = wLayerID;
        next.RegionID = wRegionID;
        next.X = position.X;
        next.Y = position.Y;
        next.Z = position.Z;
        if (Worlds.CanReturnTo(wWorldID))
        {
            player.Record.LatestRegion = unchecked((short)wRegionID);
            player.Record.PosX = position.X;
            player.Record.PosY = position.Y;
            player.Record.PosZ = position.Z;
            player.Record.WorldID = unchecked((short)wWorldID);
        }
        DisconnectPlayer(player, byMode);
        return true;
    }
}
