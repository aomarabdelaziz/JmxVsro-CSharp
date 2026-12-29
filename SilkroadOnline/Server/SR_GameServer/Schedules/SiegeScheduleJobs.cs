using JmxVsro.BSLib.Util;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Schedules;

// The siege periods (GameSJ_TempleOfSelkisAndNeithGate.cpp: CGameSJ_SiegeRequestPeriod,
// CGameSJ_SiegePeriod, CGame_SiegeTaxPeriod). Each notice is 0x385F {kind} to every player of
// the game worlds (CSiegeFortressMgr::Broadcast).

/// <summary>The siege notices of the period jobs (0x385F {kind}).</summary>
internal static class SiegeScheduleNotice
{
    /// <summary>SIEGE_NOTIFY_TAX_PERIOD_BEGIN.</summary>
    public const byte TaxPeriodBegin = 0x31;
    /// <summary>SIEGE_NOTIFY_TAX_PERIOD_END.</summary>
    public const byte TaxPeriodEnd = 0x32;
    /// <summary>SIEGE_NOTIFY_REQUEST_PERIOD_BEGIN.</summary>
    public const byte RequestPeriodBegin = 0x33;
    /// <summary>SIEGE_NOTIFY_REQUEST_PERIOD_END.</summary>
    public const byte RequestPeriodEnd = 0x34;
    /// <summary>The war period begins.</summary>
    public const byte WarPeriodBegin = 1;
    /// <summary>The siege starts (the update kind that also starts it here).</summary>
    public const byte SiegeStarted = 2;
    /// <summary>The war period ends.</summary>
    public const byte WarPeriodEnd = 6;

    /// <summary>0x385F {kind} to every player of the game worlds.</summary>
    public static void Broadcast(Game game, byte byKind) =>
        game.Siege.Broadcast(game, new Msg(SiegeFortress.MsgSiegeNotify).WriteByte(byKind));
}

/// <summary>
/// CGameSJ_SiegeRequestPeriod (SCHEDULE_DEF_SIEGE_REQUEST_PERIOD): the period in which guilds
/// request a fortress siege. Its end message carries the begin and end of the next period.
/// </summary>
public sealed class SiegeRequestPeriodJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_SIEGE_REQUEST_PERIOD")
{
    /// <summary>+70 m_stPeriodBegin (from the end message).</summary>
    public SystemTime PeriodBegin;
    /// <summary>+80 m_stPeriodEnd.</summary>
    public SystemTime PeriodEnd;

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new SiegeRequestPeriodJob(Game);

    /// <summary>vf05 (0x679320): bRequestPeriod 1 and the notice 0x33; true.</summary>
    public override bool OnBegin()
    {
        Game.Siege.ShardInfo.RequestPeriod = 1;
        SiegeScheduleNotice.Broadcast(Game, SiegeScheduleNotice.RequestPeriodBegin);
        LogState("Scheduleing : CGameSJ_SiegeRequestPeriod is Start !");
        return true;
    }

    /// <summary>vf07 (0x6794C0): bRequestPeriod 0, the times of the end message become the shard's period, the notice 0x34.</summary>
    public override void OnEnd(DateTime32 now)
    {
        ShardInfo info = Game.Siege.ShardInfo;
        info.RequestPeriod = 0;
        info.PeriodBegin = PeriodBegin;
        info.PeriodEnd = PeriodEnd;
        SiegeScheduleNotice.Broadcast(Game, SiegeScheduleNotice.RequestPeriodEnd);
        LogState("Scheduleing : CGameSJ_SiegeRequestPeriod is End !");
    }

    /// <summary>0x6796A0: the two SYSTEMTIMEs of the end message; without a message the "Msg is NULL - End" log.</summary>
    public override void OnEndMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "End");
            return;
        }
        PeriodBegin = SystemTime.Read(msg);
        PeriodEnd = SystemTime.Read(msg);
    }
}

/// <summary>
/// CGameSJ_SiegePeriod (SCHEDULE_DEF_SIEGE_PERIOD): the fortress war period. Its updates pass the
/// siege's steps to the players (kind 2 starts the siege); its end message carries the begin and
/// end of the next siege.
/// </summary>
public sealed class SiegePeriodJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_SIEGE_PERIOD")
{
    /// <summary>+70 m_stPeriodBegin (from the end message).</summary>
    public SystemTime PeriodBegin;
    /// <summary>+80 m_stPeriodEnd.</summary>
    public SystemTime PeriodEnd;

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new SiegePeriodJob(Game);

    /// <summary>vf05 (0x679720): the notice 1 and the fortress manager's +3C 0; true.</summary>
    public override bool OnBegin()
    {
        SiegeScheduleNotice.Broadcast(Game, SiegeScheduleNotice.WarPeriodBegin);
        Game.Siege.BeginWarPeriod();
        LogState("Scheduleing : CGameSJ_SiegePeriod is Start !");
        return true;
    }

    /// <summary>vf07 (0x6798B0): the notice 6 and CSiegeFortressMgr::OnSiegeEnded with the end and begin of the end message.</summary>
    public override void OnEnd(DateTime32 now)
    {
        SiegeScheduleNotice.Broadcast(Game, SiegeScheduleNotice.WarPeriodEnd);
        Game.Siege.OnSiegeEnded(PeriodEnd, PeriodBegin);
        LogState("Scheduleing : CGameSJ_SiegePeriod is End !");
    }

    /// <summary>vf09 (0x679A50): the kind byte goes to every player; kind 2 starts the siege (OnSiegeStarted).</summary>
    public override void OnUpdateMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "Update");
            return;
        }
        byte byKind = msg.ReadByte();
        SiegeScheduleNotice.Broadcast(Game, byKind);
        if (byKind == SiegeScheduleNotice.SiegeStarted)
            Game.Siege.OnSiegeStarted();
    }

    /// <summary>0x6796A0: the two SYSTEMTIMEs of the end message; without a message the "Msg is NULL - End" log.</summary>
    public override void OnEndMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "End");
            return;
        }
        PeriodBegin = SystemTime.Read(msg);
        PeriodEnd = SystemTime.Read(msg);
    }
}

/// <summary>CGame_SiegeTaxPeriod (SCHEDULE_DEF_SIEGE_TAX_PERIOD): the period in which the fortress owners collect taxes.</summary>
public sealed class SiegeTaxPeriodJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_SIEGE_TAX_PERIOD")
{
    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new SiegeTaxPeriodJob(Game);

    /// <summary>vf05 (0x679B00): bTaxPeriod 1 and the notice 0x31; true.</summary>
    public override bool OnBegin()
    {
        Game.Siege.ShardInfo.TaxPeriod = 1;
        SiegeScheduleNotice.Broadcast(Game, SiegeScheduleNotice.TaxPeriodBegin);
        LogState("Scheduleing : CGame_SiegeTaxPeriod is Start !");
        return true;
    }

    /// <summary>vf07 (0x679CA0): bTaxPeriod 0 and the notice 0x32.</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Siege.ShardInfo.TaxPeriod = 0;
        SiegeScheduleNotice.Broadcast(Game, SiegeScheduleNotice.TaxPeriodEnd);
        LogState("Scheduleing : CGame_SiegeTaxPeriod is End !");
    }
}
