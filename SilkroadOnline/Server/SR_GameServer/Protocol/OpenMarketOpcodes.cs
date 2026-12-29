namespace JmxVsro.GameServer.Protocol;

/// <summary>
/// The messages of the open market, the consignment trade (OpenMarketMgr.cpp, the handlers of
/// GObjPC_MsgHandler.cpp:2310 .. 2317 and MainProcess.cpp:159).
/// </summary>
public static class OpenMarketOpcodes
{
    /// <summary>The items of one goods (COpenMarketMgr::OnGoodsDetailDataReq) and its answer.</summary>
    public const ushort GoodsDetailReq = 0x7506, GoodsDetailAck = 0xB506;
    /// <summary>The end of the search (CGObjPC::OnOpenMarketSearchEndReq) and MSG_OPEN_MARKET_SEARCH_END_ACK.</summary>
    public const ushort SearchEndReq = 0x7507, SearchEndAck = 0xB507;
    /// <summary>Goods go on sale (COpenMarketMgr::OnPutonGoodsReq) and the answer.</summary>
    public const ushort PutonReq = 0x7508, PutonAck = 0xB508;
    /// <summary>Goods are taken back (COpenMarketMgr::OnPutoutGoodsReq) and the answer.</summary>
    public const ushort PutoutReq = 0x7509, PutoutAck = 0xB509;
    /// <summary>A goods of the search results is bought (COpenMarketMgr::OnPurchaseGoodsReq) and the answer.</summary>
    public const ushort PurchaseReq = 0x750A, PurchaseAck = 0xB50A;
    /// <summary>The money of sold goods is received (COpenMarketMgr::OnReceiptReq) and the answer.</summary>
    public const ushort ReceiptReq = 0x750B, ReceiptAck = 0xB50B;
    /// <summary>A search or a page of its results (COpenMarketMgr::OnSearchReq) and the answer.</summary>
    public const ushort SearchReq = 0x750C, SearchAck = 0xB50C;
    /// <summary>The goods of the player (COpenMarketMgr::OnSelectGoodsReq) and the answer.</summary>
    public const ushort SelectReq = 0x750E, SelectAck = 0xB50E;

    /// <summary>The goods of the player whose status changed (sold, expired, gone).</summary>
    public const ushort GoodsChanged = 0x350D;
    /// <summary>The sold notice: from the shard manager {JID, the goods}, and to it from the buyer's game server.</summary>
    public const ushort SoldItemNotice = 0x3510;

    /// <summary>The interaction mode of the open market (state byte 6; PC_STATE_OPEN_MARKET_SEARCH).</summary>
    public const byte StateSearch = 9;
    /// <summary>OPEN_MARKET_ERROR_STATE: the search cannot start (the player is blocked).</summary>
    public const ushort ErrorState = 0x7016;
}

/// <summary>The results of the open market requests (COpenMarketMgr, COpenMarketAgent).</summary>
public static class OpenMarketError
{
    /// <summary>An internal error: the player is disconnected.</summary>
    public const ushort Internal = 2;
    /// <summary>The goods or the item of a request is not there.</summary>
    public const ushort NotFound = 3;
    /// <summary>The gold does not cover the set fee (CheckSetFeePayable).</summary>
    public const ushort SetFeeNotPayable = 0x7008;
    /// <summary>The player is not in the open market mode.</summary>
    public const ushort NotInMode = 0x7009;
    /// <summary>A cash item.</summary>
    public const ushort CashItem = 0x700A;
    /// <summary>A rent item.</summary>
    public const ushort RentItem = 0x700B;
    /// <summary>An equipment slot.</summary>
    public const ushort EquipSlot = 0x700C;
    /// <summary>The gold does not cover the price.</summary>
    public const ushort NotEnoughGold = 0x700D;
    /// <summary>The inventory is full.</summary>
    public const ushort InventoryFull = 0x700E;
    /// <summary>The slot is outside the inventory.</summary>
    public const ushort BadSlot = 0x700F;
    /// <summary>An item that cannot be traded (or a trade good).</summary>
    public const ushort NotTradable = 0x7010;
    /// <summary>No free goods slot is left.</summary>
    public const ushort NoFreeSlot = 0x7017;
    /// <summary>A wrong count: the player is disconnected.</summary>
    public const ushort BadCount = 0x7018;
    /// <summary>The goods is over its end.</summary>
    public const ushort Expired = 0x7019;
    /// <summary>The goods is not on sale.</summary>
    public const ushort NotOnSale = 0x701A;
    /// <summary>A bad search (no group, a page of a new search, no results).</summary>
    public const ushort BadSearch = 0x701B;
    /// <summary>A price outside 1 .. 9 999 999 999.</summary>
    public const ushort BadPrice = 0x701C;
    /// <summary>Disconnects the player (OnRequestFailed).</summary>
    public const ushort Disconnect = 0x701D;
    /// <summary>The goods is not sold, or its money was received already.</summary>
    public const ushort NotSold = 0x701E;
    /// <summary>No expired goods to take back.</summary>
    public const ushort NothingExpired = 0x701F;
    /// <summary>Sold goods cannot be taken back.</summary>
    public const ushort CannotPutout = 0x7020;
    /// <summary>A summon item whose COS is out.</summary>
    public const ushort CosOut = 0x7022;
}
