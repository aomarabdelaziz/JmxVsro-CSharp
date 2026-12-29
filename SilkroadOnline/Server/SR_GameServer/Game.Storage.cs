using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

/// <summary>
/// The database side of the storage updates: STORAGE_UPDATE::Post and the answers of the jobs
/// (CGObjPC::OnAsyncQueryResult with OnStorageUpdated / OnSlotUpdated / OnQueryFailed).
/// </summary>
public sealed partial class Game : IStorageJobHost
{
    /// <summary>
    /// STORAGE_UPDATE::Post (GObjPC_MsgHandler.cpp:2494): the job of the update of
    /// <paramref name="player"/> (AQ_SlotUpdater for Params[0] 1, AQ_StorageUpdater otherwise)
    /// to the second overlap task. <see cref="StorageError.Ok"/> when it is posted, else
    /// <see cref="StorageError.PostFailed"/>.
    /// </summary>
    /// <remarks>
    /// Operations 8, 0x13, 0x18 and 0x2B get the package-item updater (AQ_StorageUpdaterForPacakageItem,
    /// Game.Mall.cs). The job's OnPost (the player's async-query flag) runs before the post and
    /// is undone when the post fails; the original sets it inside the post.
    /// </remarks>
    public ushort PostStorageUpdate(PlayerCharacter player, StorageUpdate update)
    {
        StorageJob? job;
        if (update.Params[0] == 1)
            job = StorageSlotJob.Create(_services.HasMain ? _services.Main.MainTask : null, _services.Queries, player, update, CountQuery);
        else if (update.Operation is StorageOp.Buy or StorageOp.PetBuy or StorageOp.BuyPackage or StorageOp.BuySilkmall)
            job = CreatePackageItemJob(update);
        else
            job = StorageUpdateJob.Create(_services.HasMain ? _services.Main.MainTask : null, _services.Queries, player, update, CountQuery);
        if (job == null)
            return StorageError.PostFailed;

        job.Host = this;
        if (job.HoldsPlayer)
            player.SetAsyncQueryPending(1);
        if (_services.StorageJobPoster?.Invoke(job) == true)
            return StorageError.Ok;
        if (job.HoldsPlayer)
            player.SetAsyncQueryPending(0);
        job.ReturnToPool();
        return StorageError.PostFailed;
    }

    /// <summary>
    /// The answer of a storage job on the main task. AQ_StorageUpdater::OnComplete gives the new
    /// item of a split its ID64 (a failure disconnects); then CGObjPC::OnAsyncQueryResult for the
    /// player of the job when it is still in the game.
    /// </summary>
    public void OnStorageJobDone(StorageJob job, bool bSucceeded)
    {
        PlayerCharacter? player = FindPlayerByJID(job.JID);
        if (bSucceeded && job is StorageUpdateJob update)
        {
            // The owner of the storage: the player, or a COS (a failure disconnects its player).
            PlayerCharacter? owner = player != null && player.GameID == job.OwnerID ? player : null;
            if (owner != null && update.ItemResultStorage(owner) is { } storage && !update.SetItemDBID(storage, owner, _services.RefData))
                DisconnectPlayer(owner, 4);
            else if (owner == null && FindObject(job.OwnerID) is Objects.Cos.CosObject cos
                     && update.ItemResultStorage(cos) is { } cosStorage && !update.SetItemDBID(cosStorage, cos) && player != null)
                DisconnectPlayer(player, 4);
        }
        if (player == null || player.JID != job.JID)
        {
            if (player == null && bSucceeded && job is Items.Mall.PackageItemJob package)
                package.OnPlayerGone(this);
            return;
        }
        if (bSucceeded)
            OnStorageQuerySucceeded(player, job);
        else
            OnStorageQueryFailed(player, job);
    }

    /// <summary>
    /// CGObjPC::OnQuerySucceeded (GObjPC.cpp:6154) for the job types 1 (OnStorageUpdated) and 8
    /// (OnSlotUpdated): done clears the async-query flag (OnUnpost), failed logs and disconnects.
    /// </summary>
    private void OnStorageQuerySucceeded(PlayerCharacter player, StorageJob job)
    {
        bool? bDone = job.QueryType switch
        {
            1 => OnStorageUpdated(player, job),
            18 => OnPackageItemBought(player, job),
            _ => OnSlotUpdated(player, job),
        };
        // A failed package purchase of operation 0x2B releases the player's token stacks.
        if (bDone == false)
            ReleasePackageTokens(player, job);
        // QUERY_RETURN: neither the answer nor OnUnpost.
        if (bDone == null)
            return;
        if (bDone == true)
        {
            if (job.HoldsPlayer)
                player.SetAsyncQueryPending(0);
            return;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ succeeded but AsyncQueryCompleted() error occurred [AQType: {job.QueryType}]");
        DisconnectPlayer(player, 4);
    }

    /// <summary>
    /// OnStorageUpdated (GObjPC.cpp:868): the item log of the update, the equipment and avatar set
    /// checks (a failure is logged and logs the player out), then the answer.
    /// </summary>
    /// <remarks>
    /// A job suit moved between the equipment and the inventory (operation 0, move or swap) moves the
    /// player to the nearest structure of the region instead of the answer (FindNearestStruct,
    /// MoveTo mode 2 in the player's world / layer; the player enters again and InitStates sets the
    /// job state): QUERY_RETURN (null), neither the answer nor OnUnpost.
    /// </remarks>
    private bool? OnStorageUpdated(PlayerCharacter player, StorageJob job)
    {
        LogStorageUpdates(job.Update);
        DateTime now = LocalNow();
        if (!player.CheckEquipsetIntegrity(_services.RefData, now))
        {
            Diagnostics.Log(LogFlags.Fatal, "equipset data has been corrupted!! while StorageUpdater Commit!");
            return false;
        }
        if (!player.CheckAvatarsetIntegrity(_services.RefData, now))
        {
            Diagnostics.Log(LogFlags.Fatal, "Avatarset data has been corrupted!! while StorageUpdater Commit!");
            return false;
        }
        if (IsEquipSlotMove(job.Update))
        {
            if (player.Inventory[job.Update.Slot] is not { } item)
                return false;
            if (item.IsJobSuit)
            {
                // The original reads the found teleport without a test (a missing one crashes).
                if (FindNearestStruct(player.Place.Region) is not { } nearest)
                {
                    Diagnostics.AssertFail("OnStorageUpdated: no nearest structure");
                    return false;
                }
                ushort wRegion = nearest.GenRegion?.RegionID ?? 0;
                MovePlayer(player, player.WorldID, player.LayerID, wRegion,
                           new System.Numerics.Vector3(nearest.GenPosX, nearest.GenPosY, nearest.GenPosZ), 2);
                return null;
            }
        }
        player.SendStorageUpdate(job.OwnerID, job.Update, this);
        return true;
    }

    /// <summary>
    /// CReferenceData::FindNearestStruct (sub_431590): of the reference teleports with a region and
    /// an associated object of TypeID1 4 (TypeID bit 1 clear), the one whose region is the nearest
    /// by index offset (<see cref="NavMesh.RegionId.IndexOffset"/>; the first of equal distances);
    /// null without one.
    /// </summary>
    public RefTeleport? FindNearestStruct(NavMesh.RegionId region)
    {
        float fBest = NavMesh.RegionId.FarDistance;
        RefTeleport? best = null;
        // m_mapTeleport is a std::map: in ID order.
        foreach (uint dwID in _services.RefData.Teleports.Keys.Order())
        {
            RefTeleport entry = _services.RefData.Teleports[dwID];
            if (entry.GenRegion is not { RegionID: not 0 } genRegion)
                continue;
            if (entry.AssocRefObj is not { } refObj)
                continue;
            ushort wTypeID = refObj.TypeID;
            if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0x10)
                continue;
            (float fX, float fZ) = NavMesh.RegionId.IndexOffset(region, new NavMesh.RegionId(genRegion.RegionID));
            float fSquare = (float)((double)fX * fX + (double)fZ * fZ);
            float fDistance = (float)Math.Sqrt(fSquare);
            if (best == null || fBest > fDistance)
            {
                fBest = fDistance;
                best = entry;
            }
        }
        return best;
    }

    /// <summary>
    /// IsEquipSlotMove (GObjPC.cpp:830): an inventory move (operation 0, move or swap) between an
    /// equipment slot and an inventory slot below the limit.
    /// </summary>
    private static bool IsEquipSlotMove(StorageUpdate update)
    {
        if (update.Operation != StorageOp.InventoryMove)
            return false;
        if (update.Move != StorageUpdate.MoveType.Move && update.Move != StorageUpdate.MoveType.Swap)
            return false;
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        if (bySrc >= PlayerCharacter.EquipSlots)
            return bySrc < JmxVsro.GameServer.Commands.StorageCommands.EndInventorySlot && byDst < PlayerCharacter.EquipSlots;
        return byDst >= PlayerCharacter.EquipSlots && byDst < JmxVsro.GameServer.Commands.StorageCommands.EndInventorySlot;
    }

    /// <summary>
    /// OnSlotUpdated (GObjPC.cpp:956): the answer, the item log of the update, then the equipment
    /// and avatar set checks (a failure is logged and logs the player out).
    /// </summary>
    private bool OnSlotUpdated(PlayerCharacter player, StorageJob job)
    {
        player.SendStorageUpdate(job.OwnerID, job.Update, this);
        LogStorageUpdates(job.Update);
        DateTime now = LocalNow();
        if (!player.CheckEquipsetIntegrity(_services.RefData, now))
        {
            Diagnostics.Log(LogFlags.Fatal, "CheckEquipsetIntegrity() failed!! while SlotUpdater Commit!");
            return false;
        }
        if (!player.CheckAvatarsetIntegrity(_services.RefData, now))
        {
            Diagnostics.Log(LogFlags.Fatal, "CheckAvatarsetIntegrity() failed!! while SlotUpdater Commit!");
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGObjPC::OnQueryFailed (GObjPC.cpp:6339) for a storage job: "AQ Failed! Log out!!" and the
    /// player is disconnected.
    /// </summary>
    /// <remarks>The dropped item of operations 7 / 0x0A / 0x12 leaves the world (<see cref="PlayerCharacter.RemoveFailedDrop"/>).</remarks>
    private void OnStorageQueryFailed(PlayerCharacter player, StorageJob job)
    {
        if (job is StorageUpdateJob)
            PlayerCharacter.RemoveFailedDrop(this, job.Update);
        ReleasePackageTokens(player, job);
        Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {job.QueryType}]");
        DisconnectPlayer(player, 4);
    }

    // GObjPC.cpp:6206 / 6380: a package job of operation 0x2B of the player's character releases
    // its token stacks.
    private static void ReleasePackageTokens(PlayerCharacter player, StorageJob job)
    {
        if (job is Items.Mall.PackageItemJob package && package.Update.Operation == StorageOp.BuyPackage && package.CharID == player.CharID)
            player.ReleaseTokens();
    }

    /// <summary>
    /// LogStorageUpdates (GObjPC.cpp:816): the update and its sub-updates go to the item log,
    /// except the updates <see cref="ItemStorage.CheckType"/> names (they were logged with their item).
    /// </summary>
    private void LogStorageUpdates(StorageUpdate update)
    {
        if (ItemStorage.CheckType(update.Operation, update.Move))
            return;
        _services.Log.LogStorageUpdate(update);
        foreach (StorageUpdate sub in update.Subs)
            _services.Log.LogStorageUpdate(sub);
    }
}
