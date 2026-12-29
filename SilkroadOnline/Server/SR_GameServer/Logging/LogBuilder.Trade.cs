using System.Globalization;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Logging;

/// <summary>The item log cases of the exchange and the stalls (CLogBuilder::FillItemLog, Transaction.cpp).</summary>
public sealed partial class LogBuilder
{
    /// <summary>
    /// The FillItemLog cases 50 .. 60 (the exchange), 70 .. 77 (the stalls; 73 is shared and
    /// elsewhere), 80 (a gold change) and 141 / 143 (as 75 / 77): the row's values and the text.
    /// <paramref name="from"/> becomes the item for the rent info of 75 / 77 / 141 / 143. False (asserted where the original asserts)
    /// when there is no row.
    /// </summary>
    private bool FillTradeItemLog(ItemLogEntry entry, PlayerCharacter pc, GameObject? other, InventoryItem? item,
                                  ref InventoryItem? from, InventoryItem? to, ref string text)
    {
        switch (entry.Operation)
        {
            case 50:
            case 51:
                if (other is not PlayerCharacter otherPc)
                    return AssertFalse("FillItemLog: trade partner is no player");
                text = otherPc.Name;
                entry.Position = FormatPosition(pc);
                return true;

            case 53:
                entry.Data = unchecked((uint)entry.Dw64);
                goto case 52;
            case 52:
            case 70:
                entry.Position = FormatPosition(pc);
                return true;

            case 54:
                if (from == null)
                    return AssertFalse("FillItemLog: no source item");
                if (from.IsEquip)
                    entry.Description = ItemText(from);
                SetItemRefAndData(entry, from);
                return true;

            case 55:
                entry.RefItemID = unchecked((uint)entry.N68);
                return true;

            case 56:
            case 59:
            case 60:
                text = pc.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
                entry.Gold = entry.N68;
                return true;

            case 57:
                if (item != null && item.IsEquip)
                    entry.Description += ItemText(item);
                entry.RefItemID = unchecked((uint)entry.N68);
                if (item != null)
                    entry.Data = unchecked((uint)item.Record.Data);
                return true;

            case 58:
                if (to == null)
                    return AssertFalse("FillItemLog: no destination item");
                if (to.IsEquip)
                    entry.Description += ItemText(to);
                entry.RefItemID = unchecked((uint)entry.N68);
                entry.Data = unchecked((uint)to.Record.Data);
                return true;

            case 71:
                entry.Data = MakeLong(unchecked((ushort)entry.N68), unchecked((ushort)entry.Dw64));
                return true;

            case 72:
                if (from == null)
                    return AssertFalse("FillItemLog: no source item");
                text = from.IsEquip ? ItemText(from) : GetStockCount(from).ToString(CultureInfo.InvariantCulture);
                entry.RefItemID = unchecked((uint)from.Record.RefItemID);
                entry.Gold = entry.N68;
                return true;

            case 74:
                text = entry.N70.ToString(CultureInfo.InvariantCulture);
                entry.Gold = entry.N68;
                return true;

            case 75:
            case 77:
            case 141:
            case 143:
            {
                // The item replaces the from slot item for the rent info.
                if (item == null)
                    return AssertFalse("FillItemLog: no item");
                from = item;
                string name = other is PlayerCharacter partner ? partner.Name : "unknown(?)";
                long nRemain = pc.Record.RemainGold;
                if (entry.Operation is 75 or 141)
                    text = string.Create(CultureInfo.InvariantCulture, $"{nRemain},{name}");
                else if (item.IsEquip)
                    text = string.Create(CultureInfo.InvariantCulture, $"{nRemain},{name},{ItemText(item)}");
                else
                    text = string.Create(CultureInfo.InvariantCulture, $"{nRemain},{name},{entry.Dw64}");
                entry.RefItemID = unchecked((uint)item.Record.RefItemID);
                entry.Gold = entry.N68;
                return true;
            }

            case 80:
                text = pc.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
                entry.Gold = entry.N68;
                entry.RefItemID = unchecked((uint)entry.Dw64);
                return true;

            default:
                return AssertFalse("FillTradeItemLog: operation " + entry.Operation);
        }
    }

    // CGItem::GetText (8): the details of an item; empty without the reference data.
    private string ItemText(InventoryItem item) =>
        RefData is { } refData ? item.GetText(refData, InventoryItem.TextParts.Detail) : string.Empty;
}
