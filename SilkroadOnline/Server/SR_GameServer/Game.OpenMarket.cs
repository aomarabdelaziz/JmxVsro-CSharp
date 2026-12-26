using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Trade.OpenMarket;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The open market of the game (COpenMarketMgr, 0xCCEE0C), its jobs, and the open market mode of
/// a player (CGObjPC::StartOpenMarketSearch / EndOpenMarketSearch).
/// </summary>
public sealed partial class Game
{
    private OpenMarketManager? _openMarket;

    /// <summary>
    /// The open market manager. Made on first use; the fee rates of the configuration
    /// (SET_FEE_RATE / SELL_FEE_RATE, GameConfig_LoadRates) are applied then.
    /// </summary>
    public OpenMarketManager OpenMarket
    {
        get
        {
            if (_openMarket == null)
            {
                _openMarket = new OpenMarketManager(this);
                OpenMarketManager.ParseFeeRates(_services.Config.SetFeeRates, _openMarket.SetFeeRates);
                OpenMarketManager.ParseFeeRates(_services.Config.SellFeeRates, _openMarket.SellFeeRates);
            }
            return _openMarket;
        }
    }

    /// <summary>
    /// The post of an AQ_OpenMarket (GameDBJob_Post (job, 1): the second overlap task); the main
    /// process sets it, tests run the job by hand. Null: nothing is posted.
    /// </summary>
    public Func<OverlapJobLocal, bool>? OpenMarketJobPoster { get; set; }

    /// <summary>
    /// The post of an open market job: OnPost holds the player, then the job goes to the second
    /// overlap task; a job that is not posted lets him go again (OnUnpost).
    /// </summary>
    /// <remarks>
    /// The original's job framework calls OnPost when the job is posted; the port calls it just
    /// before, so a job that runs at once (tests) lets the player go in its OnComplete.
    /// </remarks>
    public bool PostOpenMarketJob(OpenMarketJob job)
    {
        job.OnPost();
        if (OpenMarketJobPoster?.Invoke(job) == true)
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }

    /// <summary>
    /// The post of an AQ_ItemQuotation (GameDBJob_Post (job, 0): the first overlap task); the main
    /// process sets it, tests run the job by hand. Null: nothing is posted.
    /// </summary>
    public Func<OverlapJobLocal, bool>? QuotationJobPoster { get; set; }

    /// <summary>
    /// The post of a quotation job: OnPost holds the player, then the job goes to the first overlap
    /// task; a job that is not posted lets him go again.
    /// </summary>
    public bool PostQuotationJob(Items.ItemQuotationJob job)
    {
        job.OnPost();
        if (QuotationJobPoster?.Invoke(job) == true)
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }

    /// <summary>
    /// CGObjPC::StartOpenMarketSearch (GObjPC_MsgHandler.cpp:6804; the NPC talk of interaction
    /// 0x23, NPC_OPEN_MARKET_JUEL): a blocked player gets 0x7016; otherwise a sitting player stands
    /// up, the actions stop and state byte 6 becomes the open market mode (9). 1 on success.
    /// </summary>
    public ushort StartOpenMarketSearch(PlayerCharacter pc)
    {
        if (pc.NotifyIfBlocked(1))
            return OpenMarketOpcodes.ErrorState;
        if (pc.MotionState == 4)
            pc.ChangeMotion(4);
        pc.StopActions(SkillEngine);
        pc.SetTradeState(OpenMarketOpcodes.StateSearch);
        return 1;
    }

    /// <summary>
    /// CGObjPC::EndOpenMarketSearch (sub_51B5D0): state byte 6 becomes 0 and the player's search
    /// results are dropped.
    /// </summary>
    public void EndOpenMarketSearch(PlayerCharacter pc)
    {
        pc.SetTradeState(0);
        OpenMarket.RemoveContext(pc.CharID);
    }

    /// <summary>
    /// CMainProcess::OnOpenMarketSoldItemNotice (MainProcess.cpp:666; 0x3510 from the shard manager
    /// {JID, the goods}): the notice goes to the player of the JID (skipped when he is not here).
    /// </summary>
    public void OnOpenMarketSoldItemNotice(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (FindPlayerByJID(dwJID) is not { } pc)
        {
            msg.SkipRemaining();
            return;
        }
        OpenMarket.OnSoldItemNotice(msg, pc);
    }
}
