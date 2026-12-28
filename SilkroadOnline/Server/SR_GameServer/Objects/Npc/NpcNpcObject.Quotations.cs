using System.Globalization;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects.Relations;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>
/// NPC_ITEM_QUOTATION (GObjNPCNPC.h, 0x14 bytes): the price of one trade good a special merchant
/// buys at a fluctuating price. The bounds are the stock amounts at which the rate reaches
/// Quot_UB / Quot_LB.
/// </summary>
public sealed class NpcItemQuotation(InstanceQuot record)
{
    /// <summary>+00 pRecord: the _ItemQuotation row.</summary>
    public InstanceQuot Record { get; } = record;
    /// <summary>+04 dwBasePrice: the price of the reference item (1 when it has none).</summary>
    public uint BasePrice { get; internal set; }
    /// <summary>+08 dwPrice: the current price (<see cref="NpcNpcObject.UpdateQuotationPrice"/>).</summary>
    public uint Price { get; internal set; }
    /// <summary>+0C nLowerStock: the lowest CurStockAmount (the rate at Quot_UB).</summary>
    public int LowerStock { get; internal set; }
    /// <summary>+10 nUpperStock: the highest CurStockAmount (the rate at Quot_LB).</summary>
    public int UpperStock { get; internal set; }
}

// The quotations of the special merchants (GObjNPCNPC.cpp LoadQuotations 0x4C8220,
// UpdateQuotationPrice 0x4C8810, BroadcastQuotation 0x4C89D0, SendQuotation 0x4C8A60,
// UpdateQuotationStock 0x4C8B90, SaveQuotations 0x4C8F90).
public sealed partial class NpcNpcObject
{
    /// <summary>The quotations of the NPC to a player (0x30E0 {count, (RefItemID, price) ...}).</summary>
    public const ushort MsgQuotation = 0x30E0;

    // +1CE8 m_mapQuotation: by RefItemID (a std::map: the order reaches 0x30E0).
    private readonly SortedDictionary<uint, NpcItemQuotation> _quotations = [];

    /// <summary>+1CE8 m_mapQuotation: the quotations of the NPC by RefItemID.</summary>
    public IReadOnlyDictionary<uint, NpcItemQuotation> Quotations => _quotations;

    /// <summary>The NPC has quotations (the map's size, +0x1CF0, is not 0: CGObjPC::Field1CF0 of sub_413FB0).</summary>
    public bool HasQuotations => _quotations.Count != 0;

    /// <summary>CGObjNPCNPC::FindQuotation (sub_4C5D60): the quotation of the item, null without one.</summary>
    public NpcItemQuotation? FindQuotation(uint dwRefItemID) => _quotations.GetValueOrDefault(dwRefItemID);

    /// <summary>
    /// CGObjNPCNPC::LoadQuotations (sub_4C8220; InitShop): the _ItemQuotation rows of the NPC
    /// (table 9, "WHERE AssocNPC=%d"; none asserts). A row without Service or BaseStockAmount is
    /// dropped; the others become quotations (the bounds and the price asserted). An item of the
    /// specialty set (CReferenceData +0x22C) without a quotation that the shop does not list shows
    /// "Insert %s to the _ItemQuotation table" and asserts (line 1596).
    /// </summary>
    /// <remarks>
    /// The original then ends the process (exit(0)); the port answers false, so the NPC is not
    /// made. A row of a missing reference item (the original reads +0x9C of NULL) asserts and has
    /// the price 0; a row with FluctuateAmount 0 (an integer division by zero in the original)
    /// asserts and is dropped.
    /// </remarks>
    private bool LoadQuotations(Game game)
    {
        if (RefObjID == 0)
            Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: no RefObjID");
        List<InstanceQuot> records = [];
        string clause = string.Create(CultureInfo.InvariantCulture, $"WHERE AssocNPC={unchecked((int)RefObjID)}");
        game.Services.Queries.SelectWhere(ShardTableSlot.Quot, clause, records);
        if (records.Count == 0)
            Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: no record");

        ReferenceData refData = game.Services.RefData;
        foreach (InstanceQuot record in records)
        {
            if (record.Service == 0 || record.BaseStockAmount == 0)
                continue;
            if (record.AssocNPC != unchecked((int)RefObjID))
                Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: AssocNPC");
            if (record.FluctuateAmount == 0)
            {
                Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: FluctuateAmount 0");
                continue;
            }
            RefObjCommon? refItem = refData.FindRefObj(record.RefItemID);
            if (refItem == null)
                Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: no reference item");
            NpcItemQuotation? quot = CreateQuotation(record, unchecked((uint)(refItem?.Price ?? 0)));
            if (quot == null)
                continue;
            if (!_quotations.TryAdd(unchecked((uint)record.RefItemID), quot))
                Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: a second quotation");
        }

        // Every item of the specialty set needs a quotation unless the shop lists it (the set is a
        // std::set: the first missing item in RefItemID order is named). Startup only.
        int[] items = [.. refData.SpecialtyItemIDs];
        Array.Sort(items);
        foreach (int nRefItemID in items)
        {
            uint dwRefItemID = unchecked((uint)nRefItemID);
            if (_quotations.ContainsKey(dwRefItemID) || Shop!.HasRefItem(dwRefItemID))
                continue;
            string code = refData.FindRefObj(nRefItemID)?.CodeName128 ?? string.Empty;
            Diagnostics.MessageBox($"Insert {code} to the _ItemQuotation table");
            Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: FALSE (line 1596)");
            return false;
        }
        return true;
    }

    /// <summary>
    /// The quotation of one row of LoadQuotations: the bounds from the rates
    /// (upper = BaseStock + (BaseQuot - Quot_LB) * Fluctuate / 0.01, lower = BaseStock - Fluctuate
    /// * (Quot_UB - BaseQuot) / 0.01; a stock outside them asserts), the first price, the base
    /// price (1 for a reference price of 0), then <see cref="UpdateQuotationPrice"/>. Null for a
    /// FluctuateAmount of 0.
    /// </summary>
    internal static NpcItemQuotation? CreateQuotation(InstanceQuot record, uint dwRefPrice)
    {
        if (record.FluctuateAmount == 0)
            return null;
        NpcItemQuotation quot = new(record) { BasePrice = dwRefPrice };
        float fFluctuate = record.FluctuateAmount;
        double dBaseStock = record.BaseStockAmount;
        quot.UpperStock = unchecked((int)(long)((float)((record.BaseQuot - record.Quot_LB) * fFluctuate) / 0.01 + dBaseStock));
        quot.LowerStock = unchecked((int)(long)(dBaseStock - (float)(fFluctuate * (record.Quot_UB - record.BaseQuot)) / 0.01));
        if (unchecked((uint)record.CurStockAmount < (uint)(quot.LowerStock - 1)))
            Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: below the lower stock");
        if (unchecked((uint)record.CurStockAmount > (uint)quot.UpperStock))
            Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: above the upper stock");

        float fRefPrice = dwRefPrice;
        int nSteps = (record.CurStockAmount - record.BaseStockAmount) / record.FluctuateAmount;
        double dPrice = fRefPrice - nSteps * (double)0.01f;
        if (dPrice <= 0.0)
            Diagnostics.AssertFail("CGObjNPCNPC::LoadQuotations: price");
        quot.Price = unchecked((uint)(long)dPrice);
        if (dwRefPrice == 0)
            quot.BasePrice = 1;
        UpdateQuotationPrice(quot);
        return quot;
    }

    /// <summary>
    /// CGObjNPCNPC::UpdateQuotationPrice (sub_4C8810): the rate of the stock (BaseQuot minus 0.01
    /// per FluctuateAmount above BaseStockAmount, clamped to Quot_LB .. Quot_UB; line 1617 when the
    /// bounds are crossed), cut to two decimals, times the base price. True when the price changed.
    /// </summary>
    public static bool UpdateQuotationPrice(NpcItemQuotation quot)
    {
        if (quot.BasePrice == 0)
            Diagnostics.AssertFail("CGObjNPCNPC::UpdateQuotationPrice: no base price");
        InstanceQuot record = quot.Record;
        float fStep = (float)((double)(record.CurStockAmount - record.BaseStockAmount) / record.FluctuateAmount * 0.01);
        float fRate = record.BaseQuot - fStep;
        if (record.Quot_UB < record.Quot_LB)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CLAMP() ==> min({(double)record.Quot_LB:F3}) exceeded max({(double)record.Quot_UB:F3}) value), File: {GObjNpcNpcFile}, Line: 1617");
            fRate = record.Quot_LB;
        }
        if (record.Quot_LB > fRate)
            fRate = record.Quot_LB;
        else if (!(record.Quot_UB > fRate))
            fRate = record.Quot_UB;

        uint dwBasePrice = quot.BasePrice;
        uint dwOldPrice = quot.Price;
        float fBasePrice = dwBasePrice;
        uint dwRate = unchecked((uint)(long)(fRate * 100.0));
        float fRounded = (float)(dwRate / 100.0);
        int nDelta = unchecked((int)(float)(fRounded * fBasePrice - fBasePrice));
        if (unchecked(dwBasePrice + (uint)nDelta) == 0)
            Diagnostics.AssertFail("CGObjNPCNPC::UpdateQuotationPrice: price 0");
        quot.Price = unchecked(dwBasePrice + (uint)nDelta);
        return dwOldPrice != quot.Price;
    }

    /// <summary>CGObjNPCNPC::UpdateAllQuotationPrices (sub_4C8950): every price, then all quotations to the observers.</summary>
    public void UpdateAllQuotationPrices()
    {
        foreach (NpcItemQuotation quot in _quotations.Values)
            UpdateQuotationPrice(quot);
        BroadcastQuotation(null);
    }

    /// <summary>
    /// CGObjNPCNPC::BroadcastQuotation (sub_4C89D0): the quotation (null: all) to every player
    /// observing the NPC (the observers of the relation manager).
    /// </summary>
    public void BroadcastQuotation(NpcItemQuotation? quot)
    {
        foreach (ObjectRelation relation in Relations.Observers)
        {
            if (relation.Owner is PlayerCharacter pc)
                SendQuotation(pc, quot);
        }
    }

    /// <summary>
    /// CGObjNPCNPC::SendQuotation (sub_4C8A60): 0x30E0 to a player whose cart holds trade goods
    /// (slot 186): the count BYTE, then per quotation the RefItemID and the price (null: all of
    /// the map).
    /// </summary>
    public void SendQuotation(PlayerCharacter target, NpcItemQuotation? quot)
    {
        if (!target.CosMgr.CartHasTradeItem)
            return;
        if (target.AllocClientMsg(MsgQuotation) is not { } msg)
            return;
        WriteQuotations(msg, quot);
        target.SendClientMsg(msg);
    }

    /// <summary>The body of 0x30E0 (<see cref="SendQuotation"/>).</summary>
    internal void WriteQuotations(Msg msg, NpcItemQuotation? quot)
    {
        if (quot == null)
        {
            msg.WriteByte(unchecked((byte)_quotations.Count));
            foreach ((uint dwRefItemID, NpcItemQuotation item) in _quotations)
                msg.WriteUInt32(dwRefItemID).WriteUInt32(item.Price);
        }
        else
        {
            msg.WriteByte(1);
            msg.WriteUInt32(unchecked((uint)quot.Record.RefItemID)).WriteUInt32(quot.Price);
        }
    }

    /// <summary>
    /// CGObjNPCNPC::UpdateQuotationStock (sub_4C8B90; the 10 minute timer, sub_413FB0): each stock
    /// drops by FluctuateAmount (not below 0) and is clamped to the bounds (line 1759 when they are
    /// crossed: the stock becomes the lower bound first); then the prices and the save.
    /// </summary>
    public void UpdateQuotationStock(Game game)
    {
        foreach (NpcItemQuotation quot in _quotations.Values)
        {
            InstanceQuot record = quot.Record;
            if (record.CurStockAmount > record.FluctuateAmount)
                record.CurStockAmount -= record.FluctuateAmount;
            else
                record.CurStockAmount = 0;
            if (quot.LowerStock > quot.UpperStock)
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"CLAMP() ==> min({(double)quot.LowerStock:F3}) exceeded max({(double)quot.UpperStock:F3}) value), File: {GObjNpcNpcFile}, Line: 1759");
                record.CurStockAmount = quot.LowerStock;
            }
            int nStock = record.CurStockAmount;
            if (nStock < quot.LowerStock)
                nStock = quot.LowerStock;
            else if (nStock >= quot.UpperStock)
                nStock = quot.UpperStock;
            record.CurStockAmount = nStock;
        }
        UpdateAllQuotationPrices();
        SaveQuotations(game);
    }

    /// <summary>CGObjNPCNPC::SaveQuotations (sub_4C8F90): the UPDATE of every changed row (group 2) is posted (AQ_BrutalQuery::Post).</summary>
    private void SaveQuotations(Game game)
    {
        foreach (NpcItemQuotation quot in _quotations.Values)
        {
            InstanceQuot record = quot.Record;
            if (record.Dirty == 0)
                continue;
            if (record.BuildUpdate(out string sql, 2) == 1 && sql.Length != 0)
                game.PostTimedJobBrutalQuery(sql);
        }
    }

    /// <summary>Test hook: the quotation of a row (as LoadQuotations makes it) joins the map.</summary>
    internal bool AddQuotationForTest(InstanceQuot record, uint dwRefPrice)
    {
        NpcItemQuotation? quot = CreateQuotation(record, dwRefPrice);
        return quot != null && _quotations.TryAdd(unchecked((uint)record.RefItemID), quot);
    }
}
