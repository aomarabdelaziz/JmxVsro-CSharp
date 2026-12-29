using JmxVsro.BSLib.Util;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Schedules;

// The event jobs (GameSJ_TempleOfSelkisAndNeithGate.cpp): the Roc top world, Chin's tomb, the
// special goods sale and the European business event.

/// <summary>CGameSJ_Roc (SCHEDULE_DEF_MEET_ROC): the Roc top world opens with the layer of the begin message and closes at the end.</summary>
public sealed class RocJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_MEET_ROC")
{
    /// <summary>+70 m_wLayer (from the begin message).</summary>
    public ushort Layer { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new RocJob(Game);

    /// <summary>vf05 (0x679010): RocTopManager.Open with the layer; true.</summary>
    public override bool OnBegin()
    {
        Game.Worlds.RocTop.Open(Game, Layer);
        LogState("Scheduleing : CGameSJ_Roc is Start !");
        return true;
    }

    /// <summary>vf07 (0x679170): RocTopManager.Close with the layer.</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Worlds.RocTop.Close(Game, Layer);
        LogState("Scheduleing : CGameSJ_Roc is End !");
    }

    /// <summary>vf08 (0x6792D0): the WORD layer; without a message the "Msg is NULL - Start" log (0x1000000).</summary>
    public override void OnBeginMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x1000000, "Start");
            return;
        }
        Layer = msg.ReadUInt16();
    }
}

/// <summary>CGameSJ_ChinsTomb (SCHEDULE_DEF_CHINS_TOMB): the gate of Chin's tomb; the begin message carries the instances of floors 5 and 6.</summary>
public sealed class ChinsTombJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_CHINS_TOMB")
{
    /// <summary>+70 the instance (layer) of floor 5.</summary>
    public ushort Floor5Layer { get; private set; }
    /// <summary>+72 the instance (layer) of floor 6.</summary>
    public ushort Floor6Layer { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new ChinsTombJob(Game);

    /// <summary>vf05 (0x677CF0): the tomb opens (<see cref="World.GameWorldManager.OpenChinsTomb"/>); false when it cannot.</summary>
    public override bool OnBegin()
    {
        if (!Game.Worlds.OpenChinsTomb(Game, Floor5Layer, Floor6Layer, LogLevel, "Scheduleing :Chin's tomb gate is now opened!!"))
            return false;
        LogSchedule();
        return true;
    }

    /// <summary>vf07 (0x678210): the tomb closes (<see cref="World.GameWorldManager.CloseChinsTomb"/>).</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Worlds.CloseChinsTomb(Game, Floor5Layer, Floor6Layer, LogLevel, "Scheduleing : Chin's tomb gate is now closed!!");
        LogSchedule();
    }

    /// <summary>vf08 (0x678590): the two WORDs; without a message the "Msg is NULL - Start" log.</summary>
    public override void OnBeginMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "Start");
            return;
        }
        Floor5Layer = msg.ReadUInt16();
        Floor6Layer = msg.ReadUInt16();
    }
}

/// <summary>
/// CGameSJ_SpecialGoodsSelling (SCHEDULE_DEF_SPECIAL_GOODS_SELL): the sale of the special goods
/// (the item mall goods that need the shard's sale flag, sShardInfo::b05). The sale starts 30
/// minutes after the begin of the period and ends with it.
/// </summary>
public sealed class SpecialGoodsSellingJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_SPECIAL_GOODS_SELL")
{
    /// <summary>SPECIAL_GOODS_NOTICE.</summary>
    public const ushort NoticeAnnounced = 0x0C08;
    /// <summary>SPECIAL_GOODS_SELL_STARTED.</summary>
    public const ushort NoticeStarted = 0x0C09;
    /// <summary>SPECIAL_GOODS_SELL_FINISHED.</summary>
    public const ushort NoticeFinished = 0x0C0A;

    /// <summary>+70 m_dtSellBegin: the begin of the period plus 30 minutes.</summary>
    public DateTime32 SellBegin { get; private set; }
    /// <summary>+98 m_bSelling.</summary>
    public bool Selling { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new SpecialGoodsSellingJob(Game);

    /// <summary>vf01 (0x67A260): the info, then the sale begin (the local begin with 30 minutes added, normalised as mktime does) and no sale.</summary>
    public override bool SetScheduleInfo(BSLib.NewSchedule.ScheduleInfo info)
    {
        base.SetScheduleInfo(info);
        DateTime32 begin = new(unchecked((int)Info.Begin));
        SellBegin = new DateTime32(begin.GetYear(), begin.GetMonth(), begin.GetDay(), begin.GetHour(), begin.GetMinute() + 30, begin.GetSecond());
        Selling = false;
        return true;
    }

    /// <summary>vf05 (0x679E40): the notice 0x0C08 to every player; true.</summary>
    public override bool OnBegin()
    {
        BroadcastWorldNotify(NoticeAnnounced);
        LogState("Scheduleing : CGameSJ_SpecialGoodsSelling is Start !");
        return true;
    }

    /// <summary>vf06 (0x679FD0): once past the sale begin: the sale on, the shard's flag b05 1, the notice 0x0C09 and "Started Selling Special Goods".</summary>
    public override bool OnTick(DateTime32 now)
    {
        if (now > SellBegin && !Selling)
        {
            Selling = true;
            Game.Siege.ShardInfo.B05 = 1;
            BroadcastWorldNotify(NoticeStarted);
            Diagnostics.Log(LogLevel, "Started Selling Special Goods");
        }
        return true;
    }

    /// <summary>vf07 (0x67A0A0): the flag b05 0, "Finished Selling Special Goods" (0x1000000) and the notice 0x0C0A.</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Siege.ShardInfo.B05 = 0;
        Diagnostics.Log(0x1000000, "Finished Selling Special Goods");
        BroadcastWorldNotify(NoticeFinished);
        LogState("Scheduleing : CGameSJ_SpecialGoodsSelling is End !");
    }
}

/// <summary>
/// CGmaeSJ_EUBusinessEventUpdate (the original's spelling; SCHEDULE_DEF_EVENT_EUBUSINESS): the
/// European business event; both exp ratios are 1.2 while it runs.
/// </summary>
public sealed class EUBusinessEventJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_EVENT_EUBUSINESS")
{
    /// <summary>EU_BUSINESS_EVENT_STARTED.</summary>
    public const ushort NoticeStarted = 0x0C0E;
    /// <summary>EU_BUSINESS_EVENT_FINISHED.</summary>
    public const ushort NoticeFinished = 0x0C0F;
    /// <summary>The exp ratio of the event (flt_B45D90).</summary>
    public const float EventExpRatio = 1.2f;

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new EUBusinessEventJob(Game);

    /// <summary>vf05 (0x678600): both exp ratios 1.2 and the notice 0x0C0E; true.</summary>
    public override bool OnBegin()
    {
        Game.Config.SetExpRatios(EventExpRatio);
        BroadcastWorldNotify(NoticeStarted);
        LogState(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Scheduleing : CGmaeSJ_EUBusinessEventUpdate is Start !! CHANGE_EXP_RATIO ({(double)EventExpRatio:F6})"));
        return true;
    }

    /// <summary>vf07 (0x6787C0): both exp ratios 1.0 and the notice 0x0C0F.</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Config.SetExpRatios(1.0f);
        BroadcastWorldNotify(NoticeFinished);
        LogState("Scheduleing : CGmaeSJ_EUBusinessEventUpdate is End !!");
    }
}
