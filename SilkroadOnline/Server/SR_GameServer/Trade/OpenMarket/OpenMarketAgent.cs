using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Trade.OpenMarket;

/// <summary>
/// The goods of a player in the open market (COpenMarketAgent, OpenMarketAgent.cpp; CGObjPC +
/// 0x21DC): the goods the select (0x750E) loaded and the ones the player puts on sale.
/// </summary>
public sealed class OpenMarketAgent
{
    /// <summary>+04 the goods, in the order they were added.</summary>
    public List<OpenMarketGoods> Goods { get; } = [];

    /// <summary>COpenMarketAgent::Clear (sub_477FA0): every goods reset, the list emptied.</summary>
    public void Clear()
    {
        foreach (OpenMarketGoods goods in Goods)
            goods.Reset();
        Goods.Clear();
    }

    /// <summary>COpenMarketAgent::AddGoods (sub_477FE0): a goods with the record at the end of the list.</summary>
    public OpenMarketGoods AddGoods(PlayerCharacter pc, InstanceOpenMarket record)
    {
        OpenMarketGoods goods = new();
        goods.CopyFromRecord(pc.CharID, record);
        Goods.Add(goods);
        return goods;
    }

    /// <summary>
    /// COpenMarketAgent::CalcFreeSlots (sub_478C00): the goods the player can still register on the
    /// current page of 10; the limit is 10 plus Data1 of his open market ticket. 0 at the limit.
    /// </summary>
    public byte CalcFreeSlots(PlayerCharacter pc)
    {
        int nCount = Goods.Count;
        int nLimit = 10;
        if (pc.FindTimedJob(PlayerCharacter.TimedJobOpenMarketTicket) is { } ticket)
            nLimit = ticket.Data1 + 10;
        if (nCount >= nLimit)
            return 0;
        int nPage = 10 * (nCount / 10);
        if (nPage == 0)
            return (byte)(10 - nCount);
        return unchecked((byte)(nPage - nCount + 10));
    }

    /// <summary>COpenMarketAgent::FindGoods (sub_478D50): the goods with the PersnalID, null when there is none.</summary>
    public OpenMarketGoods? FindGoods(int nPersnalID) => Goods.Find(g => g.PersnalID == nPersnalID);

    /// <summary>COpenMarketAgent::RemoveGoods (sub_478DB0): the goods leaves the list (not reset); false when there is none.</summary>
    public bool RemoveGoods(int nPersnalID)
    {
        int nIndex = Goods.FindIndex(g => g.PersnalID == nPersnalID);
        if (nIndex < 0)
            return false;
        Goods.RemoveAt(nIndex);
        return true;
    }

    /// <summary>
    /// COpenMarketAgent::RegisterGoods (sub_478050): UseCash is the job ID of the player's ticket,
    /// the sell fee, RegDate now, EndDate now + 3 days + Data2 of the ticket (seconds), status 0;
    /// the goods at the end of the list. Always true.
    /// </summary>
    public bool RegisterGoods(PlayerCharacter pc, OpenMarketGoods goods, OpenMarketManager manager, DateTime now)
    {
        int nExtra = 0;
        int nUseCash = 0;
        if (pc.FindTimedJob(PlayerCharacter.TimedJobOpenMarketTicket) is { } ticket)
        {
            nExtra = ticket.Data2;
            nUseCash = ticket.JobID;
        }
        goods.UseCash = nUseCash;
        goods.SellFee = manager.CalcSellFee(pc, goods.Price);
        goods.RegDate = OpenMarketGoods.ToTimestamp(now);
        goods.EndDate = OpenMarketGoods.ToTimestamp(now.AddSeconds((long)nExtra + OpenMarketGoods.SaleSeconds));
        goods.Status = OpenMarketStatus.OnSale;
        Goods.Add(goods);
        return true;
    }

    /// <summary>
    /// COpenMarketAgent::PutonGoods (sub_4781C0): every goods of the request takes its item out of
    /// the inventory: JID, CharID, RegisterGoods, the item's ID64, serial and degree (for an
    /// equipment also its text); the item leaves its slot. False when a slot is empty (the goods
    /// before it stay registered).
    /// </summary>
    public bool PutonGoods(List<OpenMarketGoods> list, PlayerCharacter pc, OpenMarketManager manager, ReferenceData? refData, DateTime now)
    {
        foreach (OpenMarketGoods goods in list)
        {
            InventoryItem? item = pc.Inventory[goods.Slot];
            if (item == null)
                return false;
            goods.JID = unchecked((int)pc.JID);
            goods.SellerCharID = pc.CharID;
            if (!RegisterGoods(pc, goods, manager, now))
                return false;
            goods.ItemID = item.ID64;
            goods.Serial64 = item.Record.Serial64;
            goods.ItemClass = unchecked((byte)item.GetDegree());
            if (item.IsEquip && refData != null)
                goods.ItemText = item.GetText(refData, InventoryItem.TextParts.Detail);
            // CGStorage::PopItem, then CGame::RemoveObject: the port's item has no world object.
            pc.Inventory.PopItem(goods.Slot);
        }
        return true;
    }

    // The ID64 and serial of a goods taken out: 0 < value < 0x7FFFFFFFFFFFFFFF.
    private static bool IsValidDBValue(long nValue) => nValue > 0 && nValue < long.MaxValue;

    /// <summary>
    /// COpenMarketAgent::PutoutItemWithDBIDX (sub_478380): the goods with the PersnalID (on sale or
    /// expired) gets the first free inventory slot and moves to <paramref name="output"/>. 1, 0x700E
    /// without a free slot, 3 when there is none or its ID64 / serial is invalid (logged), 0x7020 for
    /// another status.
    /// </summary>
    public ushort PutoutItemWithDBIDX(PlayerCharacter pc, int nPersnalID, List<OpenMarketGoods> output)
    {
        byte bySlot = pc.Inventory.FindFirstEmptySlot(PlayerCharacter.FirstBagSlot);
        if (bySlot == 0xFF)
            return OpenMarketError.InventoryFull;
        int nIndex = Goods.FindIndex(g => g.PersnalID == nPersnalID);
        if (nIndex < 0)
            return OpenMarketError.NotFound;
        OpenMarketGoods goods = Goods[nIndex];
        if (goods.Status is not (OpenMarketStatus.OnSale or OpenMarketStatus.Expired))
            return OpenMarketError.CannotPutout;
        if (!IsValidDBValue(goods.ItemID))
        {
            Diagnostics.Log(LogFlags.Warning, $"##COpenMarketAgent::PutoutItemWithDBIDX 429## Put out requested item db id is invalid value({goods.ItemID})");
            return OpenMarketError.NotFound;
        }
        if (!IsValidDBValue(goods.Serial64))
        {
            Diagnostics.Log(LogFlags.Warning, $"##COpenMarketAgent::PutoutItemWithDBIDX 435## Put out requested item serial is invalid value({goods.Serial64})");
            return OpenMarketError.NotFound;
        }
        goods.Slot = bySlot;
        output.Add(goods);
        Goods.RemoveAt(nIndex);
        return 1;
    }

    /// <summary>
    /// COpenMarketAgent::PutoutItemOverTime (sub_478590): every expired goods (status 2) gets the next
    /// free inventory slot and moves to <paramref name="output"/>, until the inventory is full. 1; 2
    /// (logged) for an invalid ID64 / serial.
    /// </summary>
    public ushort PutoutItemOverTime(PlayerCharacter pc, List<OpenMarketGoods> output)
    {
        int nFrom = PlayerCharacter.FirstBagSlot;
        int i = 0;
        while (i < Goods.Count)
        {
            OpenMarketGoods goods = Goods[i];
            if (goods.Status != OpenMarketStatus.Expired)
            {
                ++i;
                continue;
            }
            if (!IsValidDBValue(goods.ItemID))
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"##COpenMarketAgent::PutoutItemOverTime 486## Put out requested item db id is invalid value({goods.ItemID}) / PersnalID({goods.PersnalID}) / status({goods.Status}) / JID({pc.JID})");
                return OpenMarketError.Internal;
            }
            if (!IsValidDBValue(goods.Serial64))
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"##COpenMarketAgent::PutoutItemOverTime 493## Put out requested item serial is invalid value({goods.Serial64}) / PersnalID({goods.PersnalID}) / status({goods.Status}) / JID({pc.JID})");
                return OpenMarketError.Internal;
            }
            byte bySlot = pc.Inventory.FindFirstEmptySlot(nFrom);
            if (bySlot == 0xFF)
                return 1;
            goods.Slot = bySlot;
            nFrom = bySlot + 1;
            output.Add(goods);
            Goods.RemoveAt(i);
        }
        return 1;
    }

    /// <summary>
    /// COpenMarketAgent::OnServiceEnded (sub_4787F0): the ticket of the reference ID ended. The goods
    /// on sale registered with it lose its extra time (Params[2] of the ticket's reference item,
    /// seconds); the ones that are then over get 28 more days with status 2. All of them go to
    /// <paramref name="output"/>. False for an unknown ticket.
    /// </summary>
    /// <remarks>Takes over the OpenVSRO fix GS-4131 (the original takes Params[1] off every goods of the ticket).</remarks>
    public bool OnServiceEnded(List<OpenMarketGoods> output, uint dwServiceRefID, ReferenceData refData, DateTime now)
    {
        if (refData.FindRefObj(unchecked((int)dwServiceRefID)) is not RefObjItem refItem)
            return false;
        int nServiceSeconds = refItem.Params[2].Param;
        foreach (OpenMarketGoods goods in Goods)
        {
            if (goods.Status != OpenMarketStatus.OnSale || dwServiceRefID != unchecked((uint)goods.UseCash))
                continue;
            DateTime end = OpenMarketGoods.ToDateTime(goods.EndDate).AddSeconds(-nServiceSeconds);
            goods.EndDate = OpenMarketGoods.ToTimestamp(end);
            if (goods.IsExpiredAt(now))
            {
                goods.EndDate = OpenMarketGoods.ToTimestamp(end.AddSeconds(OpenMarketGoods.KeepSeconds));
                goods.Status = OpenMarketStatus.Expired;
            }
            output.Add(goods);
        }
        return true;
    }

    /// <summary>
    /// COpenMarketAgent::CheckExpired (sub_4789D0): the goods on sale that are over get 28 more days
    /// with status 2; sold and expired goods that are over get status 0xFF and leave the list. Both
    /// go to <paramref name="output"/>.
    /// </summary>
    public bool CheckExpired(List<OpenMarketGoods> output, DateTime now)
    {
        int i = 0;
        while (i < Goods.Count)
        {
            OpenMarketGoods goods = Goods[i];
            if (goods.Status == OpenMarketStatus.OnSale)
            {
                if (goods.IsExpiredAt(now))
                {
                    DateTime end = OpenMarketGoods.ToDateTime(goods.EndDate).AddSeconds(OpenMarketGoods.KeepSeconds);
                    goods.EndDate = OpenMarketGoods.ToTimestamp(end);
                    goods.Status = OpenMarketStatus.Expired;
                    output.Add(goods);
                }
            }
            else if ((goods.Status is OpenMarketStatus.Expired or OpenMarketStatus.Sold) && goods.IsExpiredAt(now))
            {
                goods.Status = OpenMarketStatus.None;
                output.Add(goods);
                Goods.RemoveAt(i);
                continue;
            }
            ++i;
        }
        return true;
    }

    /// <summary>
    /// COpenMarketAgent::ReceiptGoods (sub_478C60): a sold goods gets status 0xFF, its price and
    /// deposit less the sell fee go to <paramref name="nGold"/> and it goes to
    /// <paramref name="output"/> (it stays in the list). 1, 0x701E when there is none or it has status
    /// 0xFF, 2 otherwise.
    /// </summary>
    public ushort ReceiptGoods(int nPersnalID, ref long nGold, List<OpenMarketGoods> output)
    {
        if (FindGoods(nPersnalID) is not { } goods)
            return OpenMarketError.NotSold;
        switch (goods.Status)
        {
            case OpenMarketStatus.Sold:
                goods.Status = OpenMarketStatus.None;
                nGold += goods.Deposit - goods.SellFee + goods.Price;
                output.Add(goods);
                return 1;
            case OpenMarketStatus.None:
                return OpenMarketError.NotSold;
            default:
                return OpenMarketError.Internal;
        }
    }
}
