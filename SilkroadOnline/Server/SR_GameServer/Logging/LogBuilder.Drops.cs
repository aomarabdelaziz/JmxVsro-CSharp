using System.Globalization;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Logging;

// The item log rows of the drops and pick ups (CLogBuilder::FillItemLog cases 30 / 31 / 114 and
// 34, Transaction.cpp; IsLoggedDropItem).
public sealed partial class LogBuilder
{
    /// <summary>
    /// IsLoggedDropItem: the expendables whose drops and pick ups are logged: quest / event items,
    /// cash items, 3-3-11-2, 3-3-10, 3-3-11-1, 3-3-11-7, 3-3-11-3, 3-3-5-1 and specialty goods.
    /// </summary>
    public static bool IsLoggedDropItem(InventoryItem item)
    {
        ushort w = item.TypeID;
        return RefTypeID.Is(w, 0, 3, 3, 9) || item.IsCashItem || RefTypeID.Is(w, 0, 3, 3, 11, 2)
            || RefTypeID.Is(w, 0, 3, 3, 10) || RefTypeID.Is(w, 0, 3, 3, 11, 1) || RefTypeID.Is_3_3_11_7(w)
            || RefTypeID.Is_3_3_11_3(w) || RefTypeID.Is(w, 0, 3, 3, 5, 1) || item.IsSpecialty;
    }

    /// <summary>
    /// FillItemLog cases 30 (a pick up), 114 (a pet's pick up) and 31 (a drop). Picked gold (slot
    /// 0xFE) is logged from 10000 (the RefObjID and amount, the remaining gold; the position
    /// above 100000). Otherwise the picked item of the target slot / the dropped item: none logs
    /// "0,Unknown,picked item == NULL" / "0,failed to drop item"; an expendable only when
    /// <see cref="IsLoggedDropItem"/> (a pick up with "ID64, old serial -> serial, dropper, ,
    /// picker[name]"); equipment with "ID64,detail" (drop) or "ID64,dropper,detail, picker[name]"
    /// (pick up). The row takes the item's RefObjID, Data and serial, and the position for cash
    /// items, elixirs and equipment.
    /// </summary>
    /// <remarks>
    /// The original's item keeps its dropper, the ID64 it had (m_nID64) and its serial before the
    /// last database ID (m_nSerial) in the inventory. The port's ground object keeps them: the
    /// update's <see cref="StorageUpdate.ParamObject"/> names it. A stack the item merged into has
    /// none of them: its ID64, serial 0 and no dropper (the original's values for a stack loaded
    /// with the character).
    /// </remarks>
    private bool FillDropLog(ItemLogEntry entry, PlayerCharacter pc, object? item, object? param, InventoryItem? to, uint dwValue, ref string text)
    {
        byte byOperation = entry.Operation;
        bool bPicked = byOperation is 30 or 114;
        if (bPicked && entry.To == GroundItem.GoldSlot)
        {
            if (dwValue < 10000)
                return false;
            if (to != null)
                Util.Diagnostics.AssertFail("FillItemLog: picked gold with an item");
            entry.RefItemID = item is uint dwRefObjID ? dwRefObjID : 0;
            entry.Data = dwValue;
            text = pc.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
            if (dwValue > 100000)
                entry.Position = FormatPosition(pc);
            return true;
        }
        InventoryItem? dropItem = bPicked ? to : item as InventoryItem;
        if (dropItem == null)
        {
            text = bPicked ? "0,Unknown,picked item == NULL" : "0,failed to drop item";
            entry.RefItemID = dwValue;
            entry.Data = 0;
            return true;
        }
        GroundItem? ground = param as GroundItem;
        bool bSame = ground != null && ReferenceEquals(ground.Item, dropItem);
        string dropper = bSame ? ground!.Dropper : string.Empty;
        // m_nID64: the ID64 the record had before its last SetID64 (a picked item's 0 on the
        // ground; a dropped item's before the drop).
        long nReadID64 = bSame ? (bPicked ? 0 : ground!.DroppedID64) : dropItem.ID64;
        long nSerial64 = bSame && bPicked ? ground!.SerialBeforePick : 0;
        if (!dropItem.IsEquip)
        {
            if (!IsLoggedDropItem(dropItem))
                return false;
            if (bPicked)
            {
                text = string.Create(CultureInfo.InvariantCulture,
                    $"{nReadID64}, {nSerial64} -> {dropItem.Record.Serial64}, {dropper}, , picker[{pc.Name}]");
            }
        }
        else
        {
            string detail = RefData != null ? dropItem.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty;
            text = bPicked
                ? string.Create(CultureInfo.InvariantCulture, $"{nReadID64},{dropper},{detail}, picker[{pc.Name}]")
                : string.Create(CultureInfo.InvariantCulture, $"{nReadID64},{detail}");
        }
        entry.RefItemID = unchecked((uint)dropItem.Record.RefItemID);
        entry.Data = unchecked((uint)dropItem.Record.Data);
        entry.Serial = dropItem.Record.Serial64;
        if (dropItem.IsCashItem || RefTypeID.Is(dropItem.TypeID, 0, 3, 3, 1, 3) || dropItem.IsEquip)
            entry.Position = FormatPosition(pc);
        return true;
    }

    /// <summary>
    /// FillItemLog case 34 (gold dropped): logged from 10000 (the remaining gold, Data the amount,
    /// RefItemID 3; the position above 100000).
    /// </summary>
    private static bool FillDropGoldLog(ItemLogEntry entry, PlayerCharacter pc, ref string text)
    {
        if (entry.N68 < 10000)
            return false;
        text = pc.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
        entry.Data = unchecked((uint)entry.N68);
        entry.RefItemID = 3;
        if (entry.Data > 100000)
            entry.Position = FormatPosition(pc);
        return true;
    }
}
