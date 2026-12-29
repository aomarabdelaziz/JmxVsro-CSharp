using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;

namespace JmxVsro.GameServer;

// What the use of the consumables needs from the game: the move of a teleport job, the delete of
// a used-up item (CGObjPC::DelItem_EXT) and the world tests of the item checks.
public sealed partial class Game
{
    /// <summary>
    /// The end of AJStateChanger::Update for a teleport (AsyncJobMgr.cpp:174): the pending move of
    /// the player's teleport job goes through <see cref="MovePlayer"/> (its world and layer, mode 2)
    /// and the teleport state is cleared (SetTeleportState(0, 0, 0xFF, 0, 0)).
    /// </summary>
    private void RunPendingTeleport(PlayerCharacter player)
    {
        if (player.TakePendingTeleport() is not { } move)
            return;
        if (move.RegionID == 0)
        {
            // AJ_TARGET_SLOT183: CGObj::LeaveWorldReq, then the teleport state is cleared.
            Worlds.LeaveWorld(player);
            player.ClearTeleportState();
            return;
        }
        MovePlayer(player, move.WorldID, move.LayerID, move.RegionID, move.Position, 2);
        player.ClearTeleportState();
    }

    /// <summary>
    /// CGObjPC::DelItem_EXT (slot 140, 0x4EEB70) for the inventory (kind 0) and the whole stack (a
    /// count of -1): operation 0x0F with <paramref name="byBy08"/>; no item 0x1809; the item leaves
    /// its slot (RemoveItemByUpdate) and an AQ_StorageUpdater deletes it, whose answer is 0xB034 and
    /// the item log (operation 41). A job that cannot be made or posted gives 0x1811, logged, and
    /// the player is disconnected (the item stays removed, as in the original). True when the job
    /// is posted.
    /// </summary>
    /// <remarks>
    /// The use of an item deletes a whole stack only; the general port, with the other kinds, a
    /// part of a stack and the check-only mode, is <see cref="InventoryOps.DelItemExt"/>.
    /// </remarks>
    public bool DeleteWholeInventoryItem(PlayerCharacter player, byte bySlot, byte byBy08, out ushort wResult) =>
        InventoryOps.DelItemExt(this, player, InventoryOps.KindInventory, bySlot, -1, out wResult, byBy08, 0);

    /// <summary>
    /// CGameWorldMgr::Sub5F6C90 (sub_5F6C90; slot 30 of the world): the world of
    /// <paramref name="wWorldID"/> is one the scrolls may not be used in (CGameWorld_BattleArena; 0
    /// for every other world class). An unknown world asserts (false).
    /// </summary>
    public bool IsNoScrollWorld(ushort wWorldID)
    {
        if (Worlds.FindWorld(wWorldID) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::Sub5F6C90: world " + wWorldID);
            return false;
        }
        return world.Kind == GameWorldKind.BattleArena;
    }

    /// <summary>
    /// CGameWorldMgr::IsSiegeWorld (sub_5F88F0; slot 31 of the world): a CGameWorld_Siege. An
    /// unknown world asserts (false).
    /// </summary>
    public bool IsSiegeWorld(ushort wWorldID)
    {
        if (Worlds.FindWorld(wWorldID) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::IsSiegeWorld: world " + wWorldID);
            return false;
        }
        return world.Kind == GameWorldKind.Siege;
    }
}
