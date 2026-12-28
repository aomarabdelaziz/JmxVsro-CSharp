using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Cos;

// The pick up into a COS inventory (GParamKeeper.cpp CGObjPC::PickItemIntoInventory /
// FindSlotForItem as the original runs them on a pet or a cart: CGObjPC::StorageOp_PickItem calls
// them on the cart of a specialty good, CGObjCOS_Pet::StorageOperation on the pet).
public partial class CosObject
{
    /// <summary>
    /// CGObjPC::PickItemIntoInventory run by a pet or a cart (the COS's inventory from slot 0): gold goes to slot
    /// 0xFE (its amount the update's gold), another item to <see cref="FindSlotForItem"/> (none:
    /// 0x1807). An item used up by the pick up (a merged stack) is gone (Params[0] 1); another goes
    /// into its slot (Params[0] 0).
    /// </summary>
    public ushort PickItemIntoInventory(Game game, GroundItem item, StorageUpdate update)
    {
        byte bySlot;
        if (item.Item.IsGold)
        {
            long nGold = unchecked((uint)item.Record.Data);
            bySlot = GroundItem.GoldSlot;
            update.SetCost(0, nGold);
        }
        else
        {
            bySlot = FindSlotForItem(item.Item);
            if (bySlot == 0xFF)
                return 0x1807;
        }
        update.Slot = bySlot;
        if (item.PickUp(game, bySlot, this, Inventory) == 1)
        {
            if (item.Owner != null)
                Diagnostics.AssertFail("CGObjPC::PickItemIntoInventory: owned");
            update.Params[0] = 1;
            game.RemoveObject(item);
            return 1;
        }
        if (Inventory[bySlot] != null)
            Diagnostics.AssertFail("CGObjPC::PickItemIntoInventory: slot taken");
        update.Params[0] = 0;
        Inventory.SetItem(update.Slot, item.Item);
        // The ground object goes; the storage item keeps no game ID (as the player's pick up).
        item.SetOwner(null);
        game.RemoveObject(item);
        return 1;
    }

    /// <summary>
    /// CGObjPC::FindSlotForItem run by a COS: the first item slot of a COS inventory is 0
    /// (CGStorage::GetFirstItemSlot); otherwise as the player's.
    /// </summary>
    public byte FindSlotForItem(InventoryItem item)
    {
        ItemStorage inventory = Inventory;
        if (!item.IsExpendable)
            return inventory.FindFirstEmptySlot(0);
        int nFirst = 0;
        int nLast = inventory.Size;
        int nStart = nFirst;
        if (nLast <= 0)
            return 0xFF;
        for (int n = 0; ;)
        {
            InventoryItem? same = PlayerCharacter.FindSameItem(inventory, item, nStart, out byte bySlot);
            if (same == null)
                return inventory.FindFirstEmptySlot(nFirst);
            if (same.HasID64 && same.GetMergeCount(item) is { } nMerge && item.StockCount <= nMerge)
                return bySlot;
            if (nStart >= nLast)
                return inventory.FindFirstEmptySlot(nFirst);
            nStart = bySlot + 1;
            if (++n >= nLast)
                return 0xFF;
        }
    }
}
