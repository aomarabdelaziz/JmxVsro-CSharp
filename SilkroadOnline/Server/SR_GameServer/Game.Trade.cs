using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The exchange and the stalls of the game: the trade manager (CTradeMgr), the stall manager
/// (CFMarketManager), the transactions (CGame::m_OverlappedJobMgr) and the player's parts of
/// them that reach the managers (CGObjPC::CloseTradeAndStall, CloseOwnFMarket, LeaveFMarket).
/// </summary>
public sealed partial class Game
{
    private TradeManager? _trades;
    private FleaMarketManager? _stalls;
    private TransactionManager? _transactions;

    /// <summary>CTradeMgr (the singleton 0xCCEE3C).</summary>
    public TradeManager Trades => _trades ??= new TradeManager(this);
    /// <summary>CFMarketManager (the singleton 0xCCECC8).</summary>
    public FleaMarketManager Stalls => _stalls ??= new FleaMarketManager(this);
    /// <summary>
    /// CGame::m_OverlappedJobMgr: the running transactions (made on first use; its clock starts
    /// then, where the original's starts with the game).
    /// </summary>
    public TransactionManager Transactions => _transactions ??= new TransactionManager(this);

    /// <summary>
    /// The post of an AQ_ItemXChanger to the second overlap task (PostJobToTask with
    /// m_apOverlapTask[1]); the main process sets it, tests run the job by hand. Null: nothing is
    /// posted (the caller disconnects both players).
    /// </summary>
    public Func<OverlapJobLocal, bool>? ExchangeJobPoster { get; set; }

    /// <summary>CDateTime::GetCurrent (_time32): the seconds since 1970 (tests replace it).</summary>
    public Func<long> UnixNow { get; set; } = static () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>CGame::FindObjectByID cast to the player: the player of the game ID, null for none.</summary>
    public PlayerCharacter? FindPlayerByGameID(uint dwGameID) => FindObject(dwGameID) as PlayerCharacter;

    /// <summary>Tests: the object becomes findable by its game ID as CGame::EnterWorld makes it.</summary>
    internal void IndexObject(GameObject obj) => _objects.TryAdd(obj.GameID, obj);

    /// <summary>
    /// The post of an exchange job: OnPost holds both players, then the job goes to the second
    /// overlap task; a job that is not posted lets them go again (OnUnpost).
    /// </summary>
    /// <remarks>
    /// The original's job framework calls OnPost when the job is posted; the port calls it just
    /// before, so a job that runs at once (tests) lets the players go in its OnComplete.
    /// </remarks>
    public bool PostExchangeJob(ItemExchangeJob job)
    {
        job.OnPost();
        if (ExchangeJobPoster?.Invoke(job) == true)
            return true;
        job.OnUnpost();
        return false;
    }

    /// <summary>
    /// CGObjPC::CloseOwnFMarket: the owner's stall closes with the error (the manager), his state
    /// byte 6 becomes 0 and the item log row 0x47 notes the kind (2 the world left, 1 by the
    /// owner, 4 sold out, else 0 with the error).
    /// </summary>
    public void CloseOwnFMarket(PlayerCharacter pc, ushort wError)
    {
        if (!pc.IsFMarketOwner)
            return;
        Stalls.Close(pc.GameID, wError);
        pc.SetTradeState(FMarketError.StateNone);
        uint dwKind;
        long nValue = 0;
        switch (wError)
        {
            case FMarketError.CloseLeaveWorld: dwKind = 2; break;
            case FMarketError.CloseByOwner: dwKind = 1; break;
            case FMarketError.CloseSoldOut: dwKind = 4; break;
            default:
                dwKind = 0;
                nValue = wError;
                break;
        }
        _services.Log.LogItem(pc, null, 0x47, 0xFF, 0xFF, dwKind, nValue, null, null, 0);
    }

    /// <summary>CGObjPC::LeaveFMarket: the player leaves the stall he is in (the owner loses his protection).</summary>
    public void LeaveFMarket(PlayerCharacter pc)
    {
        if (pc.Stall is not { } market)
            return;
        market.RemoveParticipant(pc);
        pc.SetFMarket(null, pc.StallState == FMarketError.StateOwner);
    }

    /// <summary>
    /// CGObjPC::CloseTradeAndStall (sub_4DEF00; LeaveWorldMembers, MoveTo, Logout): the open trade
    /// closes (0x182B) and the stall closes for its owner (0x3C15) or is left.
    /// </summary>
    /// <remarks>A player in the open market mode (state byte 6 is 9) ends his search too.</remarks>
    public void CloseTradeAndStall(PlayerCharacter pc)
    {
        if (pc.TradeID != 0)
        {
            Trades.CloseTradeSession(pc.GameID, pc.TradeID, TradeError.LeftWorld);
            pc.ClearTradeID();
        }
        if (pc.Stall != null)
        {
            if (pc.IsFMarketOwner)
                CloseOwnFMarket(pc, FMarketError.CloseLeaveWorld);
            else
                LeaveFMarket(pc);
            pc.ClearStall();
        }
        if (pc.StallState == OpenMarketOpcodes.StateSearch)
            EndOpenMarketSearch(pc);
    }

    /// <summary>
    /// CGObjPC::LeaveTradeStates (GObjPC_2.cpp:294), the trade part of the death of a player: the
    /// owner's stall closes (0x3C0E) or is left; then by state byte 6 a trade of state 1 / 2 / 7
    /// closes (0x182B).
    /// </summary>
    /// <remarks>
    /// The death that calls it comes with Phase 4; the states 5 / 6 (TerminateMenuReq of the NPC
    /// talk) and 9 (the open market search, Phase 9) assert until their features are there.
    /// </remarks>
    public void LeaveTradeStates(PlayerCharacter pc)
    {
        if (pc.IsFMarketOwner)
            CloseOwnFMarket(pc, FMarketError.CloseDead);
        else
            LeaveFMarket(pc);
        switch (pc.StallState)
        {
            case 0:
                return;
            case 1:
            case 2:
            case 7:
                if (pc.TradeID != 0)
                {
                    Trades.CloseTradeSession(pc.GameID, pc.TradeID, TradeError.LeftWorld);
                    pc.ClearTradeID();
                }
                break;
            case 4:
                break;
            case 5:
            case 6:
                // TerminateMenuReq comes with the NPC talk.
                Diagnostics.AssertFail("CGObjPC::LeaveTradeStates: TerminateMenuReq is not ported yet");
                break;
            case 9:
                // EndOpenMarketSearch comes with the open market (Phase 9).
                Diagnostics.AssertFail("CGObjPC::LeaveTradeStates: EndOpenMarketSearch is not ported yet");
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::LeaveTradeStates: state " + pc.StallState);
                break;
        }
    }
}
