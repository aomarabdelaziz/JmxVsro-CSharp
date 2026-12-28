using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

// The storage operations of the ground (GObjPC_StorageManipulator.cpp: StorageOp_PickItem 6,
// StorageOp_DropItem 7 / 0x17, StorageOp_DropGold 0x0A).
public static partial class StorageCommands
{
    /// <summary>The player turns to an item it picked up {DWORD game ID, BYTE angle}.</summary>
    public const ushort MsgPickTurn = 0x3036;

    /// <summary>The query block of the pick up (QB_IsBlocked (1)).</summary>
    public const uint QueryBlockPick = 1;
    /// <summary>The query block of the drop (QB_IsBlocked (2)).</summary>
    public const uint QueryBlockDrop = 2;

    /// <summary>
    /// CGObjPC::StorageOp_PickItem (operations 6 and 0x11): the query block 1 (0x185F), the item of the update's ID (<see
    /// cref="PlayerCharacter.CanPickItem"/> in 10; then may be picked 0x1839, nobody's yet 3), its
    /// receiver (<see cref="PlayerCharacter.SelectPickReceiver"/>), the taker's checks (2), the
    /// most the player may hold (MaxContain, 0x1872); Params[1] / [2] / [3] the RefObjID, TypeID and
    /// Data; an item on the ground with a database ID is logged and loses it; then the item goes
    /// into the receiver's inventory (<see cref="PlayerCharacter.PickItemIntoInventory"/>) and the
    /// player turns to it (0x3036 {game ID, angle} to the region). A party member without room
    /// (0x1807) in a party that shares the items is told (0xB034 {2, 0x1807}) and the picker gets
    /// 0x18DA; any item but gold picked in a party goes to its notice
    /// (<see cref="Social.Parties.Party.NotifyPickedItem"/>).
    /// </summary>
    /// <remarks>
    /// The pets' own pick ups (0x11 of the pet tactics) run on the pet
    /// (<see cref="Objects.Cos.PetObject.StorageOperation"/>). A specialty good: a hunter (job state 2) in a teleport state gets 0x186E,
    /// a good of type 2 ends the safe trade (status 0, 0x40); the trader state follows the pick
    /// (Sub5237A0 before, UpdateTraderState after).
    /// </remarks>
    public static ushort PickItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.IsQuestBlocked(QueryBlockPick))
            return ErrorQueryBlocked;
        player.CanPickItem(game, update.Dw0C, out ushort wResult, PlayerCharacter.PickRange, out GameObject? obj);
        if (wResult != 1)
            return wResult;
        if (obj is not GroundItem item)
            return 3;
        if (!item.CanPick)
            return 0x1839;
        if (item.PickOwnerJID == GroundItem.PickOwnerNobody)
            return 3;
        wResult = player.SelectPickReceiver(game, item, update);
        if (wResult != 1)
            return wResult;

        PlayerCharacter? taker = update.PC;
        if (taker == null || update.PC2 is not (PlayerCharacter or Objects.Cos.CosObject) || taker.AsyncQueryPending)
            return 2;
        if (item.Item.IsSpecialty)
        {
            if (taker.GetJobState() == 2 && taker.TeleportState != 0)
                return 0x186E;
            if (item.Item.IsSpecialtyType2)
                player.EndSafeTrade(game.Services.RefData);
        }
        int nMaxContain = item.Ref?.MaxContain ?? -1;
        if (nMaxContain != -1)
        {
            int nCount = item.Item.IsEquip ? 1 : item.Item.StockCount;
            int nHave = CountItemsHasSameRefObj(player.Inventory, PlayerCharacter.FirstBagSlot, player.Inventory.Size, item.Ref);
            if (unchecked((uint)(nCount + nHave)) > unchecked((uint)nMaxContain))
                return 0x1872;
        }

        NavPlace placeItem = item.Place;
        update.Params[1] = unchecked((uint)item.Record.RefItemID);
        update.Params[2] = item.TypeID;
        update.Params[3] = unchecked((uint)item.Record.Data);
        // The item log reads the RefObjID in the item's place (picked gold) and the ground object.
        update.ParamItem = update.Params[1];
        update.ParamObject = item;
        bool bGold = item.Item.IsGold;
        bool bSpecialty = item.Item.IsSpecialty;
        byte byTraderState = player.GetTraderStateValue(game, bSpecialty);
        if (item.Record.ID64 != 0)
        {
            Diagnostics.AssertFail("CGObjPC::StorageOp_PickItem: an item on the ground in the database");
            Diagnostics.Log(LogFlags.Fatal,
                $"ItemName: {item.Ref?.CodeName128}, stock_count: {item.Item.StockCount}, CreaterName: {item.Record.CreaterName}");
            item.SetID64(0);
        }
        // A specialty good goes into the cart (operation 0x11 of SelectPickReceiver).
        GameObject receiver = update.PC2;
        wResult = receiver is Objects.Cos.CosObject cart
            ? cart.PickItemIntoInventory(game, item, update)
            : ((PlayerCharacter)receiver).PickItemIntoInventory(game, item, update);
        if (wResult != 1)
        {
            if (player == receiver || wResult != 0x1807)
                return wResult;
            if (player.Party is not { } party || (party.Type & Social.Parties.Party.TypeShareItems) == 0)
                return wResult;
            PlayerCharacter? tell = receiver is Objects.Cos.CosObject cos ? cos.Owner : receiver as PlayerCharacter;
            tell?.SendError(0xB034, 0x1807);
            return 0x18DA;
        }

        player.UpdateTraderState(game, bSpecialty, byTraderState);
        if (!bGold)
            player.Party?.NotifyPickedItem(update);
        System.Numerics.Vector3 offset = RegionId.Offset(player.Place.Position, player.Place.Region, placeItem.Position, placeItem.Region);
        float fDegree = (float)(Math.Atan2(offset.Z, offset.X) * (180.0 / Math.PI));
        byte byAngle = unchecked((byte)(int)(fDegree / 360.0 * 255.0));
        Msg msg = new(MsgPickTurn);
        msg.WriteUInt32(player.GameID).WriteByte(byAngle);
        player.SendToBlock(msg);
        return 1;
    }

    // CGStorageOP::CountItemsHasSameRefObj with bInDB 1: the stack counts of the items in the database of the reference object in [nFirst, nEnd).
    private static int CountItemsHasSameRefObj(ItemStorage storage, int nFirst, int nEnd, RefObjCommon? refObj)
    {
        if (refObj == null || nFirst < 0 || nEnd > storage.Size || nFirst > nEnd)
            return 0;
        int nTotal = 0;
        for (int i = nFirst; i < nEnd; ++i)
        {
            if (storage[i] is not { } item || item.ID64 == 0)
                continue;
            if (ReferenceEquals(item.Record.RefObj, refObj))
                nTotal += item.IsExpendable ? item.Record.Data : 1;
        }
        return nTotal;
    }

    /// <summary>
    /// CGObjPC::StorageOp_DropItem (operations 7, 0x12 and 0x17): a blocked player 2, the query
    /// block 2 0x185F, the stall state 2; operation 7 from an equipment slot 0x186D; operation 0x17
    /// (the death drop the server makes) not on a teenage shard (2) nor for the weapon (logged,
    /// 0x1806) and becomes operation 7; then <see cref="PlayerCharacter.DropInventoryItem(Game, StorageUpdate)"/>.
    /// Operation 0x12 drops an item of the player's cart (none: 5): the cart becomes the update's
    /// second character (and Dw30), the cart drops it through the player's drop code and a done
    /// drop updates the trader state (Sub5237A0 (1) before, UpdateTraderState (1) after).
    /// </summary>
    public static ushort DropItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.NotifyIfBlocked(1))
            return 2;
        if (player.IsQuestBlocked(QueryBlockDrop))
            return ErrorQueryBlocked;
        if (player.StallState != 0)
            return 2;
        update.Params[1] = 0;
        update.Params[2] = 0;
        update.ParamItem = null;
        update.ParamObject = null;
        if (update.Operation == StorageOp.Drop)
        {
            if (update.SrcSlot < FirstInventorySlot)
                return 0x186D;
            return player.DropInventoryItem(game, update);
        }
        if (update.Operation == StorageOp.ServerDrop)
        {
            if (player.TeenageShard)
                return 2;
            if (update.SrcSlot == WeaponSlot)
            {
                Diagnostics.Log(LogFlags.FatalToFile, "Can't drop equipped weapon forcely by server !!!");
                return 0x1806;
            }
            update.Operation = StorageOp.Drop;
            return player.DropInventoryItem(game, update);
        }
        if (player.CosMgr.Cart is not { } cart)
            return 5;
        update.PC2 = cart;
        update.Dw30 = cart.GameID;
        byte byTraderState = player.GetTraderStateValue(game, true);
        ushort wResult = PlayerCharacter.DropInventoryItem(game, cart, cart.Inventory, update);
        if (wResult == 1)
            player.UpdateTraderState(game, true, byTraderState);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_DropGold (operation 0x0A): the stall state 0x1834; an amount above
    /// 0xFFFFFFFF 2, 0 or less 0x1829, above 100000000 2, above the player's gold 0x180F; a gold
    /// item of the amount (RefItemID 1 / 2 / 3 from 1000 / 10000) drops around the player (reason
    /// 6): the gold leaves the player (OffsetGold reason 0x26 with 0x304E), the gold part is saved
    /// (BackupData 0x80) and the update logged. A failed drop removes the item (2).
    /// </summary>
    public static ushort DropGold(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.StallState != 0)
            return 0x1834;
        long nAmount = update.Costs[0];
        if (nAmount > 0xFFFFFFFFL)
            return 2;
        if (nAmount <= 0)
            return 0x1829;
        if (unchecked((uint)nAmount) > 100000000)
            return 2;
        if (nAmount > player.Record.RemainGold)
            return 0x180F;

        InstanceItem record = new();
        record.InitData();
        record.Data = (int)update.Costs[0];
        nAmount = update.Costs[0];
        record.RefItemID = nAmount >= 10000 ? 3 : nAmount >= 1000 ? 2 : 1;
        GroundItem? gold = game.CreateGroundItem(record, player.WorldID, player.LayerID, null);
        if (gold == null)
            return 2;
        update.Params[1] = 0;
        update.Params[2] = 0;
        if (gold.DropToGround(game, player.WorldID, player.LayerID, player.Place, PlaceReason.ItemDropByMonster) == 1)
        {
            player.OffsetGold(game.Services.Log, -update.Costs[0], 0x26, 1, 0);
            game.BackupPlayer(player, 0x80);
            game.Services.Log.LogStorageUpdate(update);
            return 1;
        }
        game.RemoveObject(gold);
        return 2;
    }
}
