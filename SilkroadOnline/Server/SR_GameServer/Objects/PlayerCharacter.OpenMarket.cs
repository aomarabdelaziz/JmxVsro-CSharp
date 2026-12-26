using JmxVsro.GameServer.Trade.OpenMarket;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects;

/// <summary>The open market goods of the player and his services (timed jobs) the market reads.</summary>
public sealed partial class PlayerCharacter
{
    /// <summary>TIMED_JOB_OPEN_MARKET_TICKET: the category of the open market ticket (CTJ_OpenMarketTicketKeeper).</summary>
    public const byte TimedJobOpenMarketTicket = 11;

    /// <summary>+0x21DC m_OpenMarketAgent: the player's goods in the open market.</summary>
    public OpenMarketAgent OpenMarket { get; } = new();

    /// <summary>
    /// CTimedJobManager::FindByCategory (OpenMarketAgent.cpp:667): the first timed job of the
    /// category, null when there is none.
    /// </summary>
    /// <remarks>
    /// The original walks the jobs of the player's timed job manager; the manager comes with the
    /// timed jobs of a later phase, so the port reads the loaded _TIMEDJOB records, which are the
    /// records those jobs keep.
    /// </remarks>
    public InstanceTimedJob? FindTimedJob(byte byCategory) => TimedJobs.Find(job => job.Category == byCategory);

    /// <summary>CGObjPC::GetOpenMarketTicketDays (GObjPC.cpp:11180): Data2 of the open market ticket in days, 0 without one.</summary>
    public int GetOpenMarketTicketDays() =>
        FindTimedJob(TimedJobOpenMarketTicket) is { } ticket ? ticket.Data2 / (24 * 60 * 60) : 0;
}
