using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Trade.OpenMarket;

/// <summary>The status values of a goods (openmarket_goods::Status).</summary>
public static class OpenMarketStatus
{
    /// <summary>On sale.</summary>
    public const byte OnSale = 0;
    /// <summary>Bought; the money waits for its owner.</summary>
    public const byte Sold = 1;
    /// <summary>Over its end; the item waits for its owner.</summary>
    public const byte Expired = 2;
    /// <summary>None (taken back, received or gone).</summary>
    public const byte None = 0xFF;
}

/// <summary>
/// One entry of the open market (openmarket_goods, OpenMarketAgent.h; 0xE0 bytes): the columns of
/// _OpenMarket, the inventory slot of a request or an answer, and the records of its item (item,
/// binding options, COS) while a job carries them.
/// </summary>
/// <remarks>
/// The original takes the goods from a pool (0xCCED50) and gives the records back to their tables;
/// the port's goods and records are plain objects for the GC, so New / Delete / Release and the
/// detach of the record lists become a new object and the clearing of the lists.
/// </remarks>
public sealed class OpenMarketGoods
{
    /// <summary>The sale time of a new goods (3 days, plus Data2 of the player's ticket), in seconds.</summary>
    public const int SaleSeconds = 3 * 24 * 60 * 60;
    /// <summary>The time a goods over its end is kept for its owner (28 days), in seconds.</summary>
    public const int KeepSeconds = 28 * 24 * 60 * 60;

    /// <summary>+09 the inventory slot.</summary>
    public byte Slot { get; set; } = 0xFF;
    /// <summary>+0C the CharID of the owner (or, after a purchase, of the seller).</summary>
    public uint SellerCharID { get; set; }
    /// <summary>+10 JID.</summary>
    public int JID { get; set; }
    /// <summary>+14 PersnalID (the column name's spelling).</summary>
    public int PersnalID { get; set; }
    /// <summary>+18 CharName16.</summary>
    public string CharName16 { get; set; } = string.Empty;
    /// <summary>+34 Status (<see cref="OpenMarketStatus"/>).</summary>
    public byte Status { get; set; } = OpenMarketStatus.None;
    /// <summary>+38 RefItemID.</summary>
    public int RefItemID { get; set; }
    /// <summary>+3C TidGroupID.</summary>
    public int TidGroupID { get; set; }
    /// <summary>+40 ItemClass (the degree of the item).</summary>
    public byte ItemClass { get; set; }
    /// <summary>+48 ItemID (the ID64 of the item).</summary>
    public long ItemID { get; set; }
    /// <summary>+50 SellCnt.</summary>
    public int SellCnt { get; set; }
    /// <summary>+58 Price.</summary>
    public long Price { get; set; }
    /// <summary>+60 Deposit (the set fee).</summary>
    public long Deposit { get; set; }
    /// <summary>+68 SellFee.</summary>
    public long SellFee { get; set; }
    /// <summary>+70 RegDate.</summary>
    public DBTimestamp RegDate { get; set; }
    /// <summary>+80 EndDate.</summary>
    public DBTimestamp EndDate { get; set; }
    /// <summary>+90 UseCash (the job ID of the ticket the goods was registered with, 0 without one).</summary>
    public int UseCash { get; set; }
    /// <summary>+98 Serial64.</summary>
    public long Serial64 { get; set; }
    /// <summary>+A0 the item record (CInstanceItem) of a job.</summary>
    public List<InstanceItem> Items { get; } = [];
    /// <summary>+AC the binding options of the item.</summary>
    public List<InstanceBindingOptionWithItem> BindingOptions { get; } = [];
    /// <summary>+B8 the COS of a summon item.</summary>
    public List<InstanceCOS> Cos { get; } = [];
    /// <summary>+C4 the text of an equipment (CGItem::GetText 8) for the item log.</summary>
    public string ItemText { get; set; } = string.Empty;

    /// <summary>
    /// openmarket_goods::Reset (sub_477880): the slot and the status 0xFF, the values 0, the
    /// strings empty, the record lists cleared.
    /// </summary>
    public void Reset()
    {
        Slot = 0xFF;
        Status = OpenMarketStatus.None;
        SellFee = 0;
        SellerCharID = 0;
        JID = 0;
        PersnalID = 0;
        RefItemID = 0;
        TidGroupID = 0;
        ItemClass = 0;
        ItemID = 0;
        SellCnt = 0;
        Price = 0;
        Deposit = 0;
        UseCash = 0;
        Serial64 = 0;
        CharName16 = string.Empty;
        RegDate = default;
        EndDate = default;
        Items.Clear();
        BindingOptions.Clear();
        Cos.Clear();
        ItemText = string.Empty;
    }

    /// <summary>
    /// openmarket_goods::CopyFromRecord (sub_4776A0): the columns of the record and the CharID of
    /// the owner.
    /// </summary>
    public void CopyFromRecord(uint dwOwnerCharID, InstanceOpenMarket record)
    {
        CopyColumns(record);
        SellFee = record.SellFee;
        SellerCharID = dwOwnerCharID;
    }

    /// <summary>openmarket_goods::CopyFromSearchRecord (sub_4777A0): the columns of the record, SellFee 0.</summary>
    public void CopyFromSearchRecord(InstanceOpenMarket record)
    {
        CopyColumns(record);
        SellFee = 0;
    }

    private void CopyColumns(InstanceOpenMarket record)
    {
        JID = record.JID;
        PersnalID = record.PersnalID;
        CharName16 = record.CharName16;
        Status = record.Status;
        RefItemID = record.RefItemID;
        TidGroupID = record.TidGroupID;
        ItemClass = record.ItemClass;
        ItemID = record.ItemID;
        SellCnt = record.SellCnt;
        RegDate = record.RegDate;
        EndDate = record.EndDate;
        Price = record.Price;
        Deposit = record.Deposit;
        UseCash = record.UseCash;
        Serial64 = record.Serial64;
    }

    /// <summary>
    /// The (now - end) span in whole seconds (SecondsSinceEnd of sub_477AA0 / sub_477B30: the
    /// difference of two CDateTime values made of the parts).
    /// </summary>
    public static long SecondsSince(in DBTimestamp end, DateTime now) => (long)(Truncate(now) - ToDateTime(end)).TotalSeconds;

    /// <summary>openmarket_goods::IsBeforeEnd (sub_477AA0): (now - EndDate) is at most 1 second.</summary>
    public bool IsBeforeEnd(DateTime now) => SecondsSince(EndDate, now) <= 1;

    /// <summary>openmarket_goods::IsExpiredAt (sub_477B30): (time - EndDate) is more than 1 second.</summary>
    public bool IsExpiredAt(DateTime time) => SecondsSince(EndDate, time) > 1;

    /// <summary>OpenMarket_ToTimestamp (sub_47EC50): the parts of a local time, fraction 0.</summary>
    public static DBTimestamp ToTimestamp(DateTime time) =>
        new((short)time.Year, (ushort)time.Month, (ushort)time.Day, (ushort)time.Hour, (ushort)time.Minute, (ushort)time.Second, 0);

    /// <summary>The local time of the parts of a timestamp (the CDateTime of the parts), without its fraction.</summary>
    public static DateTime ToDateTime(in DBTimestamp ts) =>
        ts.Year <= 0 || ts.Month == 0 || ts.Day == 0
            ? DateTime.MinValue
            : new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second, DateTimeKind.Local);

    private static DateTime Truncate(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, time.Kind);

    /// <summary>openmarket_goods::ReadPutonRequest (sub_47E830): the inventory slot, SellCnt, RefItemID, TidGroupID and Price.</summary>
    public void ReadPutonRequest(Msg msg)
    {
        Slot = msg.ReadByte();
        SellCnt = msg.ReadInt32();
        RefItemID = msg.ReadInt32();
        TidGroupID = msg.ReadInt32();
        Price = unchecked((long)msg.ReadUInt64());
    }

    /// <summary>
    /// openmarket_goods::WriteTo (sub_47E8C0): the fields of the goods the answer with the opcode
    /// carries; the end time is EndDate as a 32-bit time value. An unknown opcode asserts.
    /// </summary>
    public void WriteTo(ushort wOpcode, Msg msg)
    {
        switch (wOpcode)
        {
            case OpenMarketOpcodes.GoodsChanged:
            case OpenMarketOpcodes.SoldItemNotice:
                msg.WriteInt32(PersnalID).WriteInt32(RefItemID).WriteByte(Status).WriteInt32(EndTime());
                break;
            case OpenMarketOpcodes.GoodsDetailAck:
            case OpenMarketOpcodes.ReceiptAck:
                msg.WriteInt32(PersnalID);
                break;
            case OpenMarketOpcodes.PutonAck:
                msg.WriteByte(Slot).WriteByte(Status).WriteInt32(PersnalID).WriteInt32(RefItemID)
                   .WriteUInt64(unchecked((ulong)Deposit)).WriteUInt64(unchecked((ulong)SellFee)).WriteInt32(EndTime());
                break;
            case OpenMarketOpcodes.PutoutAck:
            case OpenMarketOpcodes.PurchaseAck:
                msg.WriteInt32(PersnalID).WriteByte(Slot);
                break;
            case OpenMarketOpcodes.SearchAck:
                msg.WriteInt32(PersnalID).WriteString(CharName16).WriteByte(Status).WriteInt32(RefItemID)
                   .WriteInt32(SellCnt).WriteUInt64(unchecked((ulong)Price)).WriteInt32(EndTime());
                break;
            case OpenMarketOpcodes.SelectAck:
                msg.WriteInt32(PersnalID).WriteByte(Status).WriteInt32(RefItemID).WriteInt32(SellCnt)
                   .WriteUInt64(unchecked((ulong)Price)).WriteUInt64(unchecked((ulong)Deposit)).WriteUInt64(unchecked((ulong)SellFee)).WriteInt32(EndTime());
                break;
            default:
                Diagnostics.AssertFail("openmarket_goods::WriteTo: opcode " + wOpcode);
                break;
        }
    }

    // CDateTime(EndDate parts).GetTime(): the 32-bit local time value (-1 outside its range).
    private int EndTime() => InstanceRecordUtil.MkTime32(EndDate);
}

/// <summary>
/// The search results of a player (OpenMarketContext, OpenMarketAgent.h; 0x18 bytes), the values
/// of the manager's map by CharID.
/// </summary>
public sealed class OpenMarketContext
{
    /// <summary>+05 the page of the results the player looks at.</summary>
    public byte Page { get; set; }
    /// <summary>+08 the goods of the results, in the order of the search.</summary>
    public List<OpenMarketGoods> Goods { get; } = [];

    /// <summary>OpenMarketContext::Clear (sub_477BC0): the page 0, every goods reset, the list emptied.</summary>
    public void Clear()
    {
        Page = 0;
        foreach (OpenMarketGoods goods in Goods)
            goods.Reset();
        Goods.Clear();
    }

    /// <summary>
    /// OpenMarketContext::FindItem (sub_477C70): the goods with the PersnalID whose CharName16
    /// equals the name (CompareStringA, locale 0x400: case-sensitive); null when there is none.
    /// </summary>
    public OpenMarketGoods? FindItem(string charName, int nPersnalID)
    {
        foreach (OpenMarketGoods goods in Goods)
        {
            if (goods.PersnalID == nPersnalID && string.Equals(charName, goods.CharName16, StringComparison.Ordinal))
                return goods;
        }
        return null;
    }

    /// <summary>
    /// OpenMarketContext::EraseItem (sub_477D40): the first goods with the PersnalID is reset and
    /// erased when the name matches (true). False when there is none or the name differs (logged).
    /// </summary>
    public bool EraseItem(int nPersnalID, string charName)
    {
        int nIndex = Goods.FindIndex(g => g.PersnalID == nPersnalID);
        if (nIndex < 0)
            return false;
        OpenMarketGoods goods = Goods[nIndex];
        if (!string.Equals(charName, goods.CharName16, StringComparison.Ordinal))
        {
            Diagnostics.Log(LogFlags.Warning,
                $"##OpenMarketContext::EraseItem 235## Invalid charname goods! [JID:{goods.JID}] [PersnalID:{goods.PersnalID}] [CharName:{goods.CharName16}] [Req CharName:{charName}]");
            return false;
        }
        goods.Reset();
        Goods.RemoveAt(nIndex);
        return true;
    }
}
