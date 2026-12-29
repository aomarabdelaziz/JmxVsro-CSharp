using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The item slots of a player the quest code calls (GObjPC.cpp: InquireSameItem 137, DelItem_EXT 140,
// GetCurArmorType 146, GetEquipedWeaponType 154, CountEmptyInventory 199). AddItem_EXT (139) and
// FindEmptySlotNum (138) are PlayerCharacter.AddItem.cs.
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::InquireSameItem (slot 137, 0x4ED680): about the items of the code name (a 3-x item)
    /// in the inventory (kind 0), the cart with an inventory (2) or the chest (3), from the slot
    /// <paramref name="nFirst"/> (-1: 0): mode 0 the slot of the first one (0xFF none), 1 its count,
    /// 2 the number of the items (<paramref name="bInDB"/>: only items with an ID64). 0 otherwise
    /// (another mode asserts).
    /// </summary>
    public int InquireSameItem(Game game, int nKind, string? codeName, int nMode, int nFirst, bool bInDB)
    {
        if (codeName == null || game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return 0;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0x0C)
            return 0;
        ItemStorage storage;
        switch (nKind)
        {
            case InventoryOps.KindInventory:
                storage = Inventory;
                break;
            case InventoryOps.KindCos:
                if (CosMgr.FindCartWithInventory(out _) is not { } cart)
                    return 0;
                storage = cart.Inventory;
                break;
            case InventoryOps.KindChest:
                storage = Chest;
                break;
            default:
                return 0;
        }
        if (nFirst == -1)
            nFirst = 0;
        switch (nMode)
        {
            case 0:
                storage.FindItemHasSameRefObj(true, nFirst, storage.Size, refObj, out byte bySlot);
                return bySlot;
            case 1:
                return storage.FindItemHasSameRefObj(true, nFirst, storage.Size, refObj, out _) is { } item
                    ? item.StockCount : 0;
            case 2:
                return Shop.CountItemsHasSameRefObj(storage, bInDB, nFirst, storage.Size, refObj);
            default:
                Diagnostics.AssertFail("CGObjPC::InquireSameItem: mode " + nMode);
                return 0;
        }
    }

    /// <summary>
    /// CGObjPC::DelItem_EXT (slot 140, 0x4EEB70) as the quest code calls it
    /// (<see cref="InventoryOps.DelItemExt"/>).
    /// </summary>
    public bool DelItemExt(Game game, int nKind, byte bySlot, int nCount, out ushort wResult, byte byAnswer, uint dwMode) =>
        InventoryOps.DelItemExt(game, this, nKind, bySlot, nCount, out wResult, byAnswer, dwMode);

    /// <summary>
    /// CGObjPC::GetCurArmorType (slot 146, 0x4EEF20): bits 7 .. 10 of the TypeID of the first item
    /// before the weapon slot (no list), or for every end slot of the list the first item before it
    /// (the last result counts). 0 without an item or for an empty list.
    /// </summary>
    public byte GetCurArmorType(IReadOnlyList<int>? endSlots)
    {
        InventoryItem? item;
        if (endSlots == null)
        {
            item = Inventory.GetFirstItem(WeaponSlot, out _);
        }
        else
        {
            if (endSlots.Count == 0)
                return 0;
            item = null;
            for (int i = 0; i < endSlots.Count; ++i)
                item = Inventory.GetFirstItem(endSlots[i], out _);
        }
        if (item?.Record.RefObj is not { } refObj)
            return 0;
        return (byte)((refObj.TypeID >> 7) & 0x0F);
    }

    /// <summary>
    /// CGObjPC::GetEquipedWeaponType (slot 154, 0x4EF000): bits 7 .. 10 and 11 .. 15 of the
    /// TypeID of the weapon; true when the second part is not 0.
    /// </summary>
    public bool GetEquipedWeaponType(out uint dwType3, out uint dwType4)
    {
        uint dwTypeID = WeaponTypeID;
        dwType3 = (dwTypeID >> 7) & 0x0F;
        dwType4 = dwTypeID >> 11;
        return dwType4 != 0;
    }

    /// <summary>
    /// CGObjPC::CountEmptyInventory (slot 199, 0x4F15B0): the empty slots of the inventory (kind 0)
    /// from <paramref name="nFirst"/> to <paramref name="nEnd"/> (-1: its size); <paramref name="wResult"/>
    /// 1, 0x1807 when there is none, 0x1843 for another kind (asserted for the cart and the chest).
    /// </summary>
    public int CountEmptyInventory(int nKind, out ushort wResult, int nFirst, int nEnd)
    {
        wResult = 1;
        switch (nKind)
        {
            case InventoryOps.KindInventory:
                break;
            case InventoryOps.KindCos:
                Diagnostics.AssertFail("CGObjPC::CountEmptyInventory: COS");
                wResult = 0x1843;
                Diagnostics.AssertFail("CGObjPC::CountEmptyInventory: COS");
                return 0;
            case InventoryOps.KindChest:
                Diagnostics.AssertFail("CGObjPC::CountEmptyInventory: chest");
                wResult = 0x1843;
                return 0;
            default:
                wResult = 0x1843;
                return 0;
        }
        if (nEnd == -1)
            nEnd = Inventory.Size;
        int nEmpty = Inventory.CountEmptySlot(nFirst, nEnd);
        if (nEmpty == 0)
            wResult = 0x1807;
        return nEmpty;
    }
}
