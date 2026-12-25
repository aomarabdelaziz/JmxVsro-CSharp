using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Trade.OpenMarket;

/// <summary>The operations of an <see cref="OpenMarketJob"/> (m_nKind, OPEN_MARKET_OP_*).</summary>
public enum OpenMarketOperation
{
    /// <summary>_OpenMarket_Insert per goods (DoWorkInsert).</summary>
    Insert = 0,
    /// <summary>_OpenMarket_Receipt (DoWorkReceipt).</summary>
    Receipt = 1,
    /// <summary>_OpenMarket_Cancle of the expired goods (DoWorkCancle).</summary>
    CancelExpired = 2,
    /// <summary>_OpenMarket_Cancle of one goods (DoWorkCancle).</summary>
    CancelOne = 3,
    /// <summary>SELECT TOP 500 of a group (DoWorkSearch).</summary>
    Search = 4,
    /// <summary>_OpenMarket_Purchase (DoWorkPurchase).</summary>
    Purchase = 5,
    /// <summary>The goods of the player (DoWorkSelect).</summary>
    Select = 6,
    /// <summary>The item, binding options and COS of one goods (DoWorkSelect).</summary>
    SelectItems = 7,
    /// <summary>_OpenMarket_Update (DoWorkUpdate).</summary>
    Update = 8,
}

/// <summary>
/// AQ_OpenMarket (AsyncQuery_OpenMarket.cpp; job type 30): the database side of the open market.
/// The fill builds one statement per goods; the answer goes to the manager
/// (<see cref="OpenMarketManager.OnQueryDone"/>).
/// </summary>
/// <remarks>
/// Deviation (thread safety): the original's DoWork functions run on the database thread and
/// look the player up there (CGame::FindPCByCharID), change his gold (ChangeGold of the purchase),
/// read it for the _Char update and write the item log rows. The port does none of that on the
/// database thread: the player is checked and the gold the update writes is worked out in
/// <see cref="Init"/> (the main thread; the gold of a receipt and a purchase is the gold after the
/// change the manager / OnComplete makes), and the log rows and the gold change of a purchase are
/// noted by Execute and made in OnComplete / OnFail. The statements, their order and the checks
/// are the original's; a player who leaves while the job runs no longer stops the statements.
/// </remarks>
public sealed class OpenMarketJob(Game game) : OverlapJobLocal
{
    private const int SqlSize = 0xC00;

    private readonly List<(byte Operation, OpenMarketGoods Goods)> _logs = [];
    private long _gold;
    private long _purchaseTotal;
    private bool _goldChanged;

    /// <summary>+28 m_nKind.</summary>
    public OpenMarketOperation Kind { get; private set; } = (OpenMarketOperation)9;
    /// <summary>+30 m_nResult: the return value of a failed purchase procedure.</summary>
    public long Result { get; private set; }
    /// <summary>+38 m_listQuery: the statements (or the select clauses).</summary>
    public List<string> Queries { get; } = [];
    /// <summary>+44 m_dwSearchArg: the page of a search.</summary>
    public uint SearchArg { get; private set; }
    /// <summary>+48 m_bySelectArg: the kind of a select of items (0 search results, 1 own goods).</summary>
    public byte SelectArg { get; private set; }
    /// <summary>+4C m_dwCharID: the player.</summary>
    public uint CharID { get; private set; }
    /// <summary>+50 m_listGoods: the goods of the statements (not owned).</summary>
    public List<OpenMarketGoods> Goods { get; } = [];
    /// <summary>+5C m_listRecord: the selected _OpenMarket rows.</summary>
    public List<InstanceOpenMarket> Records { get; } = [];

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // The parts of a timestamp in the statements: '%d-%d-%d %d:%d:%d'.
    private static string Stamp(in DBTimestamp t) => Format($"{t.Year}-{t.Month}-{t.Day} {t.Hour}:{t.Minute}:{t.Second}");

    /// <summary>
    /// AQ_OpenMarket::Init (sub_4520E0): the owner task, the kind, the CharID, then the fill of the
    /// kind. False without the player (not asserted), for an unknown kind (asserted) or when the
    /// fill fails. <paramref name="nGoldOffset"/> is the gold change the caller makes after the
    /// post (the receipt), for the gold the _Char update writes.
    /// </summary>
    public bool Init(List<OpenMarketGoods> list, OpenMarketOperation kind, uint dwCharID, uint dwArg, long nGoldOffset = 0)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        Kind = kind;
        CharID = dwCharID;
        if (game.FindPlayerByCharID(dwCharID) is not { } pc)
            return false;
        _gold = OffsetGold(pc.Record.RemainGold, nGoldOffset);
        switch (kind)
        {
            case OpenMarketOperation.Insert:
                return FillEach(list, FormatInsert, true);
            case OpenMarketOperation.Receipt:
                return FillEach(list, FormatReceipt, false);
            case OpenMarketOperation.CancelExpired:
            case OpenMarketOperation.CancelOne:
                return FillEach(list, FormatCancel, true);
            case OpenMarketOperation.Search:
                return FillSearch(list, dwArg);
            case OpenMarketOperation.Purchase:
                if (!FillEach(list, FormatPurchase, true))
                    return false;
                foreach (OpenMarketGoods goods in Goods)
                    _purchaseTotal += goods.Price;
                _gold = OffsetGold(pc.Record.RemainGold, -_purchaseTotal);
                return true;
            case OpenMarketOperation.Select:
                return FillSelect(pc);
            case OpenMarketOperation.SelectItems:
                return FillSelectItems(list, unchecked((byte)dwArg));
            case OpenMarketOperation.Update:
                return FillEach(list, FormatUpdate, true);
            default:
                Diagnostics.AssertFail("AQ_OpenMarket::Init: kind " + kind);
                return false;
        }
    }

    // The gold CGObjPC::OffsetGold leaves: a negative gold counts as 0, the result at least 0 (an
    // amount of 0 changes nothing).
    private static long OffsetGold(long nGold, long nAmount)
    {
        if (nAmount == 0)
            return nGold;
        if (nGold < 0)
            nGold = 0;
        nGold += nAmount;
        return nGold < 0 ? 0 : nGold;
    }

    // The loop the per-goods fills share: false (asserted with bAssert) for a statement that does
    // not fit; the goods and statements before it stay.
    private bool FillEach(List<OpenMarketGoods> list, Func<OpenMarketGoods, string> format, bool bAssert)
    {
        foreach (OpenMarketGoods goods in list)
        {
            string sql = format(goods);
            if (sql.Length >= SqlSize)
            {
                if (bAssert)
                    Diagnostics.AssertFail("AQ_OpenMarket::FillEach: statement");
                return false;
            }
            Goods.Add(goods);
            Queries.Add(sql);
        }
        return true;
    }

    private string FormatInsert(OpenMarketGoods p) => Format(
        $"{{?=CALL _OpenMarket_Insert({p.JID},?,{unchecked((int)CharID)},{p.Slot},{p.Status},{p.RefItemID},{p.TidGroupID},{p.ItemClass},{p.ItemID},{p.Serial64},{p.SellCnt},'{Stamp(p.RegDate)}','{Stamp(p.EndDate)}',{p.Price},{p.Deposit},{p.SellFee},{p.UseCash})}}");

    private static string FormatReceipt(OpenMarketGoods p) => Format($"{{?=CALL _OpenMarket_Receipt({p.JID},{p.PersnalID},{p.Status})}}");

    private string FormatCancel(OpenMarketGoods p) => Format(
        $"{{?=CALL _OpenMarket_Cancle({unchecked((int)CharID)},{p.JID},{p.Slot},{p.PersnalID},{p.Status},{p.ItemID})}}");

    private string FormatPurchase(OpenMarketGoods p) => Format(
        $"{{?=CALL _OpenMarket_Purchase({unchecked((int)CharID)},{p.JID},?,{p.Slot},{p.PersnalID},{p.Status},{p.ItemID},{p.SellCnt},'{Stamp(p.EndDate)}')}}");

    private string FormatUpdate(OpenMarketGoods p) => Format(
        $"{{?=CALL _OpenMarket_Update({unchecked((int)CharID)},{p.JID},{p.PersnalID},{p.Status},'{Stamp(p.EndDate)}')}}");

    /// <summary>
    /// AQ_OpenMarket::FillSearch (sub_453E60): the select of the group of the only goods (with its
    /// item class when set) of the goods on sale before their end; the search goods is done with.
    /// False (asserted) for more than one goods.
    /// </summary>
    private bool FillSearch(List<OpenMarketGoods> list, uint dwArg)
    {
        // The original reads the first entry of a list of at most one (an empty list is not checked).
        if (list.Count == 1)
        {
            DBTimestamp now = OpenMarketGoods.ToTimestamp(game.LocalNow());
            SearchArg = dwArg;
            OpenMarketGoods p = list[0];
            string sql = p.ItemClass != 0
                ? Format($"SELECT TOP 500 * FROM [dbo].[_OpenMarket] \t\t\t   WHERE TidGroupID={p.TidGroupID} AND ItemClass={p.ItemClass} AND Status={0} AND (0 > DATEDIFF(minute, enddate, '{Stamp(now)}')) \t\t\t   ORDER BY RegDate DESC")
                : Format($"SELECT TOP 500 * FROM [dbo].[_OpenMarket] \t\t\t   WHERE TidGroupID={p.TidGroupID} AND Status={0} AND (0 > DATEDIFF(minute, enddate, '{Stamp(now)}')) \t\t\t   ORDER BY RegDate DESC");
            if (sql.Length < SqlSize)
            {
                Queries.Add(sql);
                return true;
            }
        }
        Diagnostics.AssertFail("AQ_OpenMarket::FillSearch");
        return false;
    }

    /// <summary>AQ_OpenMarket::FillSelect (sub_454070): the clause of the player's own goods.</summary>
    private bool FillSelect(PlayerCharacter pc)
    {
        Queries.Add(Format($"WHERE JID={unchecked((int)pc.JID)} AND Status<{0xFF}"));
        return true;
    }

    /// <summary>AQ_OpenMarket::FillSelectItems (sub_4541D0): the only goods; false for none or several.</summary>
    private bool FillSelectItems(List<OpenMarketGoods> list, byte byArg)
    {
        SelectArg = byArg;
        if (list.Count != 1)
            return false;
        Goods.Add(list[0]);
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_OpenMarket::Execute (vf06): the DoWork function of the kind; false (asserted) for an unknown kind.</summary>
    public override bool Execute()
    {
        switch (Kind)
        {
            case OpenMarketOperation.Insert:
                return DoWorkInsert();
            case OpenMarketOperation.Receipt:
                return DoWorkReceipt();
            case OpenMarketOperation.CancelExpired:
            case OpenMarketOperation.CancelOne:
                return DoWorkCancel();
            case OpenMarketOperation.Search:
                return DoWorkSearch();
            case OpenMarketOperation.Purchase:
                return DoWorkPurchase();
            case OpenMarketOperation.Select:
            case OpenMarketOperation.SelectItems:
                return DoWorkSelect();
            case OpenMarketOperation.Update:
                return DoWorkUpdate();
            default:
                Diagnostics.AssertFail("AQ_OpenMarket::Execute: kind " + Kind);
                return false;
        }
    }

    // OpenMarket_Exec: one statement with nCount int outputs of nValue on connection 0; a database
    // error and a negative return value (taken into Result with bResult) are logged. False on either.
    private bool Exec(string sql, DBParam[] parameters, string func, int nQueryLine, int nProcLine, bool bResult)
    {
        game.CountQuery();
        int nResult = game.Services.Queries.ExecuteWithParams(sql, parameters);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Warning, $"##{func} {nQueryLine}## DB Query Error({nResult}): {sql}");
            return false;
        }
        int nReturn = unchecked((int)parameters[0].Value);
        if (nReturn < 0)
        {
            if (bResult)
                Result = parameters[0].Value;
            Diagnostics.Log(LogFlags.Warning, $"##{func} {nProcLine}## Stored procedure Error({nReturn}): {sql}");
            return false;
        }
        return true;
    }

    private static DBParam[] Outputs(int nCount, int nValue)
    {
        DBParam[] parameters = new DBParam[nCount];
        for (int i = 0; i < nCount; ++i)
            parameters[i] = new DBParam { Type = DBParamType.Integer, IOType = DBParamIO.Output, Value = nValue };
        return parameters;
    }

    /// <summary>
    /// AQ_OpenMarket::DoWorkInsert (sub_452310): every statement with two int outputs; the second is
    /// the PersnalID of the goods (item log 0xA3); then the gold of the player.
    /// </summary>
    private bool DoWorkInsert()
    {
        if (Queries.Count == 0)
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkInsert: no statements");
            return false;
        }
        for (int i = 0; i < Queries.Count; ++i)
        {
            DBParam[] parameters = Outputs(2, -1);
            if (!Exec(Queries[i], parameters, "AQ_OpenMarket::DoWorkInsert", 194, 202, false))
                return false;
            Goods[i].PersnalID = unchecked((int)parameters[1].Value);
            _logs.Add((0xA3, Goods[i]));
        }
        if (!UpdateGold())
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkInsert: gold");
            return false;
        }
        return true;
    }

    /// <summary>AQ_OpenMarket::DoWorkReceipt (sub_452F90): every statement (item log 0xA7); then the gold of the player.</summary>
    private bool DoWorkReceipt()
    {
        if (Queries.Count == 0)
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkReceipt: no statements");
            return false;
        }
        for (int i = 0; i < Queries.Count; ++i)
        {
            if (!Exec(Queries[i], Outputs(1, -1), "AQ_OpenMarket::DoWorkReceipt", 563, 571, false))
                return false;
            _logs.Add((0xA7, Goods[i]));
        }
        if (!UpdateGold())
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkReceipt: gold");
            return false;
        }
        return true;
    }

    /// <summary>
    /// AQ_OpenMarket::DoWorkCancle (sub_452630): every statement, the item of the goods from the
    /// inventory (item log 0xA4). True for no statements (asserted).
    /// </summary>
    private bool DoWorkCancel()
    {
        if (Queries.Count == 0)
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkCancle: no statements");
            return true;
        }
        for (int i = 0; i < Queries.Count; ++i)
        {
            if (!Exec(Queries[i], Outputs(1, -1), "AQ_OpenMarket::DoWorkCancle", 274, 282, false))
                return false;
            if (!SelectItemsWithInventory(Goods[i]))
            {
                Diagnostics.AssertFail("AQ_OpenMarket::DoWorkCancle: items");
                return false;
            }
            _logs.Add((0xA4, Goods[i]));
        }
        return true;
    }

    /// <summary>
    /// AQ_OpenMarket::DoWorkPurchase (sub_452940): every statement with two int outputs; the second
    /// is the seller's CharID; the item of the goods from the buyer's inventory; then the prices are
    /// taken from the gold (reason 44, made by OnComplete / OnFail) and the gold written.
    /// </summary>
    private bool DoWorkPurchase()
    {
        if (Queries.Count == 0)
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkPurchase: no statements");
            return false;
        }
        for (int i = 0; i < Queries.Count; ++i)
        {
            DBParam[] parameters = Outputs(2, 0);
            if (!Exec(Queries[i], parameters, "AQ_OpenMarket::DoWorkPurchase", 356, 365, true))
                return false;
            OpenMarketGoods goods = Goods[i];
            goods.SellerCharID = unchecked((uint)parameters[1].Value);
            if (goods.SellerCharID == 0)
            {
                Diagnostics.AssertFail("AQ_OpenMarket::DoWorkPurchase: seller");
                Diagnostics.Log(LogFlags.Warning,
                    $"##AQ_OpenMarket::DoWorkPurchase 377## Seller CharName is invalid!! [CharName:{goods.CharName16}] [Selected ID:{goods.SellerCharID}");
            }
            if (!SelectItemsWithInventory(goods))
            {
                Diagnostics.AssertFail("AQ_OpenMarket::DoWorkPurchase: items");
                return false;
            }
        }
        _goldChanged = true;
        if (!UpdateGold())
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkPurchase: gold");
            return false;
        }
        return true;
    }

    /// <summary>AQ_OpenMarket::DoWorkSearch (sub_452E90): every select into the records (table 0x38).</summary>
    private bool DoWorkSearch()
    {
        game.CountQuery();
        IShardQueries db = game.Services.Queries;
        if (!db.HasTable(ShardTableSlot.OpenMarket))
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkSearch: table");
            Diagnostics.Log(LogFlags.Warning, "LOADTARGET__OPEN_MARKET_SEARCH Get Table Failed (500)");
            return false;
        }
        foreach (string sql in Queries)
        {
            if (!db.SelectCustom(ShardTableSlot.OpenMarket, sql, Records))
            {
                Records.Clear();
                Diagnostics.Log(LogFlags.Warning, "LOADTARGET__OPEN_MARKET_SEARCH Get DB_RECORDS Failed (516)");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// AQ_OpenMarket::DoWorkSelect (sub_452D30): kind 7 the item of every goods from the market;
    /// kind 6 every clause into the records (table 0x38).
    /// </summary>
    private bool DoWorkSelect()
    {
        if (Kind == OpenMarketOperation.SelectItems)
        {
            game.CountQuery();
            foreach (OpenMarketGoods goods in Goods)
            {
                if (!SelectItemsWithMarket(goods))
                {
                    Diagnostics.AssertFail("AQ_OpenMarket::DoWorkSelect: items");
                    return false;
                }
            }
            return true;
        }
        game.CountQuery();
        IShardQueries db = game.Services.Queries;
        if (!db.HasTable(ShardTableSlot.OpenMarket))
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkSelect: table");
            Diagnostics.Log(LogFlags.Warning, "LOADTARGET__OPEN_MARKET_SELECT Get Table Failed (431)");
            return false;
        }
        foreach (string clause in Queries)
        {
            if (!db.SelectWhere(ShardTableSlot.OpenMarket, clause, Records))
            {
                Records.Clear();
                Diagnostics.Log(LogFlags.Warning, "LOADTARGET__OPEN_MARKET_SELECT Get DB_RECORDS Failed (447)");
                return false;
            }
        }
        return true;
    }

    /// <summary>AQ_OpenMarket::DoWorkUpdate (sub_453250): every statement. True for no statements (asserted).</summary>
    private bool DoWorkUpdate()
    {
        if (Queries.Count == 0)
        {
            Diagnostics.AssertFail("AQ_OpenMarket::DoWorkUpdate: no statements");
            return true;
        }
        foreach (string sql in Queries)
        {
            if (!Exec(sql, Outputs(1, -1), "AQ_OpenMarket::DoWorkUpdate", 635, 643, false))
                return false;
        }
        return true;
    }

    /// <summary>
    /// AQ_OpenMarket::SelectItemsWithOMarket (sub_454490): the item, binding options and (for a
    /// summon item) COS of the goods in the market.
    /// </summary>
    private bool SelectItemsWithMarket(OpenMarketGoods goods) => SelectGoodsItems(goods,
        Format($"SELECT IT.* FROM _OpenMarket OM JOIN _ITEMS IT ON OM.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\tWHERE OM.JID={goods.JID} AND OM.PersnalID={goods.PersnalID}"),
        Format($"SELECT BIND.* FROM _OpenMarket OM JOIN _ITEMS IT ON OM.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t  JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE OM.JID={goods.JID} AND OM.PersnalID={goods.PersnalID}"),
        false, "AQ_OpenMarket::_DoWork_Select__Items_With_OMarket", 1003, 1037, 1077);

    /// <summary>
    /// AQ_OpenMarket::SelectItemsWithInventory (sub_4548E0): the same from the player's inventory;
    /// exactly one item must be found.
    /// </summary>
    private bool SelectItemsWithInventory(OpenMarketGoods goods) => SelectGoodsItems(goods,
        Format($"SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID={unchecked((int)CharID)} AND INV.ItemID={goods.ItemID}"),
        Format($"SELECT BIND.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t  JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.CharID={unchecked((int)CharID)} AND INV.ItemID={goods.ItemID}"),
        true, "AQ_OpenMarket::_DoWork_Select__Items_With_Inventory", 1150, 1184, 1224);

    // OpenMarket_SelectGoodsItems: the item select (bExactlyOne: one row, otherwise at least one),
    // the binding options, and for a summon item (TypeID 3-2-1) with a COS ID the COS. On failure
    // the lists are cleared and false is returned.
    private bool SelectGoodsItems(OpenMarketGoods goods, string itemSql, string bindSql, bool bExactlyOne,
                                  string func, int nItemLine, int nBindLine, int nCosLine)
    {
        IShardQueries db = game.Services.Queries;
        bool bFailed;
        if (!db.SelectCustom(ShardTableSlot.Item, itemSql, goods.Items))
        {
            Diagnostics.Log(LogFlags.Warning, $"##{func} {nItemLine}## SelectCustomCondition fail! [{itemSql}]");
            bFailed = true;
        }
        else if (goods.Items.Count == 0 || (bExactlyOne && goods.Items.Count > 1))
        {
            bFailed = true;
        }
        else if (!db.SelectCustom(ShardTableSlot.BindingOptionWithItem, bindSql, goods.BindingOptions))
        {
            Diagnostics.Log(LogFlags.Warning, $"##{func} {nBindLine}## SelectCustomCondition fail! [{bindSql}]");
            bFailed = true;
        }
        else
        {
            InstanceItem item = goods.Items[0];
            RefObjCommon? refObj = game.Services.RefData.FindRefObj(item.RefItemID);
            if (refObj == null)
            {
                bFailed = true;
            }
            else if (!RefTypeID.Is(refObj.TypeID, 0, 3, 2, 1) || item.Data == 0)
            {
                return true;
            }
            else
            {
                string cosSql = Format($"SELECT * FROM _CharCOS WHERE ID = {item.Data}");
                if (db.SelectCustom(ShardTableSlot.COS, cosSql, goods.Cos))
                    return true;
                Diagnostics.Log(LogFlags.Warning, $"##{func} {nCosLine}## SelectCustomCondition fail! [{cosSql}]");
                bFailed = true;
            }
        }
        goods.Items.Clear();
        goods.BindingOptions.Clear();
        goods.Cos.Clear();
        return !bFailed;
    }

    /// <summary>
    /// DB_Update_Char (0x454d30): the RemainGold of the player written back (worked out by
    /// <see cref="Init"/>). False for a database error (logged).
    /// </summary>
    private bool UpdateGold()
    {
        string sql = Format($"UPDATE _Char SET RemainGold = {_gold} WHERE CharID = {unchecked((int)CharID)}");
        game.CountQuery();
        int nResult = game.Services.Queries.Execute(sql);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Warning, $"##AQ_OpenMarket::_DoWork_Update_Gold 1278## DB Query Error({nResult}): {sql}");
            return false;
        }
        return true;
    }

    /// <summary>AQ_OpenMarket::OnPost (vf09): the player of the CharID is busy.</summary>
    public void OnPost()
    {
        if (CharID != 0)
            game.FindPlayerByCharID(CharID)?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_OpenMarket::OnUnpost (vf10): the player of the CharID, when it is still that player, is free again.</summary>
    public void OnUnpost()
    {
        if (CharID == 0)
            return;
        if (game.FindPlayerByCharID(CharID) is { } pc && pc.CharID == CharID)
            pc.SetAsyncQueryPending(0);
    }

    // What the original did on the database thread: the item log rows of the statements that ran,
    // then the gold change of a purchase (CGObjPC::ChangeGold (-total, 44, 1, 0) and the record's
    // dirty bits 3 cleared).
    private void ApplyNoted()
    {
        PlayerCharacter? pc = game.FindPlayerByCharID(CharID);
        if (pc != null)
        {
            foreach ((byte byOperation, OpenMarketGoods goods) in _logs)
                game.Services.Log.LogOpenMarketGoods(byOperation, pc, goods);
            if (_goldChanged)
            {
                pc.OffsetGold(game.Services.Log, -_purchaseTotal, 44, 1, 0);
                pc.Record.ClearDirty(3);
            }
        }
        _logs.Clear();
        _goldChanged = false;
    }

    /// <summary>AQ_OpenMarket::OnComplete (vf07): OnUnpost, then the manager gets the answer.</summary>
    public override bool OnComplete()
    {
        OnUnpost();
        ApplyNoted();
        game.OpenMarket.OnQueryDone(this, true);
        return true;
    }

    /// <summary>AQ_OpenMarket::OnFail (vf08): OnUnpost, then the manager gets the failure.</summary>
    public override bool OnFail()
    {
        OnUnpost();
        ApplyNoted();
        game.OpenMarket.OnQueryDone(this, false);
        return true;
    }

    /// <summary>AQ_OpenMarket::ReleaseId (vf02): the values and the lists (the goods are not released).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        CharID = 0;
        Kind = (OpenMarketOperation)(-1);
        Result = 0;
        Goods.Clear();
        Records.Clear();
        Queries.Clear();
        _logs.Clear();
        _gold = 0;
        _purchaseTotal = 0;
        _goldChanged = false;
    }
}
