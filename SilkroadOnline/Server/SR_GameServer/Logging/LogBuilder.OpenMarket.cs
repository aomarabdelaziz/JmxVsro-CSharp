using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade.OpenMarket;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Logging;

/// <summary>The item log rows of the open market goods (CLogBuilder::LogOpenMarketGoods, Transaction.cpp:1116).</summary>
public sealed partial class LogBuilder
{
    /// <summary>
    /// CLogBuilder::LogOpenMarketGoods (sub_468D60): the _LogItem of open market goods (0xA3 put on
    /// sale, 0xA4 taken back, 0xA5 sold (the seller's row), 0xA6 bought, 0xA7 received, 0xA8 gone):
    /// RefItemID, PersnalID as Data, the price as gold, the serial; the slot (0xA3 the source, 0xA4 ..
    /// 0xA7 the destination); the seller's CharID for 0xA5, the player's otherwise; then the text
    /// (FillOpenMarketLog; an exception writes "could not write by exception").
    /// </summary>
    public void LogOpenMarketGoods(byte byOperation, PlayerCharacter? pc, OpenMarketGoods goods)
    {
        if (pc == null)
            return;
        ItemLogEntry entry = new()
        {
            Storage = 0xFF,
            Operation = byOperation,
            RefItemID = unchecked((uint)goods.RefItemID),
            Data = unchecked((uint)goods.PersnalID),
            Dw64 = goods.SellCnt,
            Gold = goods.Price,
            Serial = goods.Serial64,
            N70 = goods.Deposit,
        };
        uint dwCharID;
        switch (byOperation)
        {
            case 0xA3:
                dwCharID = pc.CharID;
                entry.From = goods.Slot;
                break;
            case 0xA4:
            case 0xA6:
            case 0xA7:
                dwCharID = pc.CharID;
                entry.To = goods.Slot;
                break;
            case 0xA5:
                entry.To = goods.Slot;
                dwCharID = goods.SellerCharID;
                break;
            default:
                dwCharID = pc.CharID;
                break;
        }
        entry.CharID = dwCharID;
        bool bFilled;
        try
        {
            bFilled = FillOpenMarketLog(entry, goods, pc);
        }
        catch (Exception)
        {
            entry.Description = "could not write by exception";
            bFilled = true;
        }
        if (bFilled)
            PostItemLog(entry);
    }

    // GM_FormatTimestamp: "%d-%d-%d %d:%d:%d".
    private static string FormatStamp(in DBTimestamp t) =>
        string.Create(CultureInfo.InvariantCulture, $"{t.Year}-{t.Month}-{t.Day} {t.Hour}:{t.Minute}:{t.Second}");

    /// <summary>
    /// CLogBuilder::FillOpenMarketLog (Transaction.cpp:2066): the text of the operation: 0xA3 / 0xA4 /
    /// 0xA8 "RegDate(+N Day),item" (N the ticket days of a goods with a ticket; the item is the text of
    /// an equipment, else "count ea"), 0xA5 "RegDate,buyer", 0xA6 "RegDate,seller,gold,item", 0xA7
    /// "price,deposit,fee" with the gold the total received; the position of the player except for
    /// 0xA5. Another operation asserts (no text).
    /// </summary>
    private static bool FillOpenMarketLog(ItemLogEntry entry, OpenMarketGoods goods, PlayerCharacter pc)
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        string itemText = goods.ItemText.Length != 0 ? goods.ItemText : string.Create(ci, $"{goods.SellCnt} ea");
        string text;
        switch (entry.Operation)
        {
            case 0xA3:
            case 0xA4:
            case 0xA8:
            {
                int nDays = goods.UseCash != 0 ? pc.GetOpenMarketTicketDays() : 0;
                text = FormatStamp(goods.RegDate) + string.Create(ci, $"(+{nDays} Day),") + itemText;
                entry.Position = FormatPosition(pc);
                break;
            }
            case 0xA5:
                // No position for this operation.
                text = FormatStamp(goods.RegDate) + "," + pc.Name;
                break;
            case 0xA6:
                text = FormatStamp(goods.RegDate) + "," + goods.CharName16 + "," + string.Create(ci, $"{pc.Record.RemainGold},") + itemText;
                entry.Position = FormatPosition(pc);
                break;
            case 0xA7:
                entry.Gold = goods.Price + (goods.Deposit - goods.SellFee);
                text = string.Create(ci, $"{goods.Price},{goods.Deposit},{goods.SellFee}");
                entry.Position = FormatPosition(pc);
                break;
            default:
                Diagnostics.AssertFail("CLogBuilder::FillOpenMarketLog: operation " + entry.Operation);
                text = string.Empty;
                break;
        }
        // FinishOpenMarketLog: a text goes in when there is no description yet.
        if (text.Length > 0 && entry.Description.Length == 0)
            entry.Description = text;
        return true;
    }
}
