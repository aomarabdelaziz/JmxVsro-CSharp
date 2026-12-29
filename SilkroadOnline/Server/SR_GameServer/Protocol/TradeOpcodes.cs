namespace JmxVsro.GameServer.Protocol;

/// <summary>
/// The messages of the player exchange (TradeMgr.cpp, GObjPC_MsgHandler.cpp) and of the stalls
/// (FleaMarket.cpp, the MSG_FMARKET_* constants of GObjPC_MsgHandler.cpp).
/// </summary>
public static class TradeOpcodes
{
    /// <summary>The answer of a client to a wait-response question (CGObjPC::OnOverlappedJobResultReq).</summary>
    public const ushort JobResultReq = 0x7080;
    /// <summary>The question of a wait-response transaction to its target (trs_wait_response::Request).</summary>
    public const ushort WaitResponseNotice = 0x3080;

    /// <summary>The exchange invitation (CGObjPC::OnTradeReq) and its answer MSG_TRADE_REQUEST_ACK.</summary>
    public const ushort TradeReq = 0x7081, TradeRequestAck = 0xB081;
    /// <summary>The confirm step (OnTradeConfirmReq) and MSG_TRADE_CONFIRM_ACK.</summary>
    public const ushort TradeConfirmReq = 0x7082, TradeConfirmAck = 0xB082;
    /// <summary>The exchange step (OnTradeExchangeReq) and MSG_TRADE_EXCHANGE_ACK.</summary>
    public const ushort TradeExchangeReq = 0x7083, TradeExchangeAck = 0xB083;
    /// <summary>The cancel (OnTradeCancelReq) and MSG_TRADE_CANCEL_ACK.</summary>
    public const ushort TradeCancelReq = 0x7084, TradeCancelAck = 0xB084;

    /// <summary>EstablishTradeSession: the invited player is told the trade is open {requester ID}.</summary>
    public const ushort TradeOpened = 0x3085;
    /// <summary>ConfirmTrade: the other player confirmed (empty).</summary>
    public const ushort TradeConfirmed = 0x3086;
    /// <summary>CloseTradeSession: the exchange is done (empty).</summary>
    public const ushort TradeDone = 0x3087;
    /// <summary>CloseTradeSession: the trade is closed {WORD error}.</summary>
    public const ushort TradeClosed = 0x3088;
    /// <summary>ConfirmTrade: {2, INT64 gold} of the confirming side to the other player.</summary>
    public const ushort TradeGold = 0x3089;
    /// <summary>SendSideItems: the items of a side {DWORD side ID, BYTE count, items}.</summary>
    public const ushort TradeItems = 0x308C;

    /// <summary>CGObjPC::SendStatUpdate (sub_4E3FB0).</summary>
    public const ushort StatUpdate = 0x304E;

    /// <summary>The stall requests (OnFMarketOpenReq ... OnFMarketChangeReq).</summary>
    public const ushort FMarketOpenReq = 0x70B1, FMarketCloseReq = 0x70B2, FMarketEnterReq = 0x70B3,
                        FMarketBuyReq = 0x70B4, FMarketLeaveReq = 0x70B5, FMarketChangeReq = 0x70BA;
    /// <summary>MSG_FMARKET_OPEN_ACK .. MSG_FMARKET_CHANGE_ACK.</summary>
    public const ushort FMarketOpenAck = 0xB0B1, FMarketCloseAck = 0xB0B2, FMarketEnterAck = 0xB0B3,
                        FMarketBuyAck = 0xB0B4, FMarketLeaveAck = 0xB0B5, FMarketChangeAck = 0xB0BA;
    /// <summary>The notices to the stall's participants (1 left, 2 entered, 3 sold, 4 bought).</summary>
    public const ushort FMarketParticipants = 0x30B7;
    /// <summary>CFleaMarket::Open: {owner ID, title, DWORD avatar parameter} around the owner.</summary>
    public const ushort FMarketOpened = 0x30B8;
    /// <summary>CFleaMarket::Close: {owner ID, WORD reason} around the owner.</summary>
    public const ushort FMarketClosed = 0x30B9;
    /// <summary>CFleaMarket::OnChangeRequest (7): {owner ID, title} around the owner.</summary>
    public const ushort FMarketTitle = 0x30BB;
}

/// <summary>The errors of the exchange (TRADE_ERROR_*, TradeMgr.cpp).</summary>
public static class TradeError
{
    /// <summary>The answer of success.</summary>
    public const ushort Ok = 1;
    /// <summary>TRADE_ERROR_CANNOT: the player may not trade.</summary>
    public const ushort Cannot = 0x181D;
    /// <summary>The target may not trade (OpenTradeSession).</summary>
    public const ushort TargetCannot = 0x181E;
    /// <summary>No trade of the player (FindTrade).</summary>
    public const ushort NoTrade = 0x181B;
    /// <summary>The trade has no content (Exchange: HasContent).</summary>
    public const ushort Empty = 0x1823;
    /// <summary>The player is no side of the trade.</summary>
    public const ushort NotSide = 0x1825;
    /// <summary>The trade is in another step.</summary>
    public const ushort WrongStep = 0x181F;
    /// <summary>The other player is gone.</summary>
    public const ushort OtherGone = 0x1820;
    /// <summary>The invitation timed out (trs_wait_response::OnTimeout).</summary>
    public const ushort TimedOut = 0x1826;
    /// <summary>A side is gone when the trade opens (EstablishTradeSession).</summary>
    public const ushort NotPresent = 0x1827;
    /// <summary>The invitation was declined.</summary>
    public const ushort Declined = 0x1828;
    /// <summary>CloseTradeSession could not undo a running exchange.</summary>
    public const ushort Irreversible = 0x182A;
    /// <summary>A side left the world (CloseTradeAndStall).</summary>
    public const ushort LeftWorld = 0x182B;
    /// <summary>TRADE_ERROR_CANCELLED.</summary>
    public const ushort Cancelled = 0x182C;
    /// <summary>TRADE_ERROR_STALL: the player is in a stall.</summary>
    public const ushort Stall = 0x1833;
    /// <summary>The target died before he answered.</summary>
    public const ushort TargetDead = 0x1840;
    /// <summary>The exchange cannot be made (slots, gold, items).</summary>
    public const ushort CannotExchange = 0x1841;
    /// <summary>TRADE_ERROR_BLOCKED: the quest block of the trade.</summary>
    public const ushort Blocked = 0x185F;
    /// <summary>SERVER_INTERNAL_ERROR.</summary>
    public const ushort Internal = 0x1811;
    /// <summary>The trade disappeared during the exchange (Exchange).</summary>
    public const ushort Lost = 0x181C;
}

/// <summary>The errors and states of the stalls (FMARKET_*, GObjPC_MsgHandler.cpp, FleaMarket.cpp).</summary>
public static class FMarketError
{
    /// <summary>FMARKET_STATE_NONE / VISITOR / OWNER: the values of state byte 6.</summary>
    public const byte StateNone = 0, StateVisitor = 2, StateOwner = 4;

    /// <summary>FMARKET_ERROR_NOT_IN: the player is in no stall.</summary>
    public const ushort NotIn = 0x3C0F;
    /// <summary>FMARKET_ERROR_NOT_HERE: no stall in this world or state.</summary>
    public const ushort NotHere = 0x3C16;
    /// <summary>FMARKET_ERROR_CLOSED: the stall is not open (or not the player's).</summary>
    public const ushort Closed = 0x3C2A;
    /// <summary>FMARKET_ERROR_BLOCKED / BLOCKED2: the quest block of the stall (open / enter).</summary>
    public const ushort Blocked = 0x3C32, Blocked2 = 0x3C33;
    /// <summary>FMARKET_ERROR_RIDING.</summary>
    public const ushort Riding = 0x3C34;
    /// <summary>FMARKET_ERROR_STATE_C: the PK state 2.</summary>
    public const ushort StatePK = 0x3C39;
    /// <summary>FMARKET_ERROR_JOB: the player wears a job suit.</summary>
    public const ushort Job = 0x3C3B;

    /// <summary>FMARKET_CLOSE_LEAVE_WORLD: the owner left the world.</summary>
    public const ushort CloseLeaveWorld = 0x3C15;
    /// <summary>FMARKET_CLOSE_BY_OWNER.</summary>
    public const ushort CloseByOwner = 0x3C17;
    /// <summary>FMARKET_CLOSE_SOLD_OUT: a sale failed (AQ_ItemXChanger, SellFMarketItem).</summary>
    public const ushort CloseSoldOut = 0x3C2F;
    /// <summary>The purchase of context 2 failed (AQ_ItemXChanger::OnFail).</summary>
    public const ushort CloseBoughtFailed = 0x3C48;
    /// <summary>The owner died (CGObjPC::LeaveTradeStates).</summary>
    public const ushort CloseDead = 0x3C0E;
}
