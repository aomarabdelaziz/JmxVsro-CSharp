using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// The job classes of the categories (CTimedJobManager::vf01, 0x6565F0): 0 CTJ_SkillKeeper (only
/// when it can engage), 2 CTJ_PenaltyKeeper, 3 / 9 CTJ_PremiumKeeper, 4 CTJ_NoneSkillExpDateJob, 5
/// CTJ_CompositeItemKeeper, 6 CTJ_CoolTimeKeeper, 7 CTJ_SpecialTradeKeeper, 10
/// CTJ_CharParamKeeper, 11 CTJ_OpenMarketTicketKeeper, 12 CTJ_EnterWorldGroupKeeper; 1 none; any
/// other asserts and logs ("Oops, there is an unknown TimedJob!!! [Job Category: %d]").
/// </summary>
/// <remarks>
/// One factory belongs to the game (<see cref="Game.TimedJobKeepers"/>); every category's keeper
/// registers its maker (<see cref="Keepers.PlayerTimedJobKeepers"/>, 7 here). A factory without a
/// category's maker (tests) gives a <see cref="PendingTimedJob"/>: the record is kept and saved as it is.
/// </remarks>
public sealed class TimedJobFactory
{
    /// <summary>The keeper makers by category.</summary>
    private readonly Dictionary<byte, Func<Game?, CharacterObject?, int, TimedJob?>> _makers = [];

    /// <summary>The factory with the ported keepers: 7 CTJ_SpecialTradeKeeper.</summary>
    public TimedJobFactory()
    {
        SpecialTradeKeeper.Register(this);
    }

    /// <summary>Registers the maker of a category's keeper (the job ID and the owner are given; null refuses).</summary>
    public void Register(byte byCategory, Func<Game?, CharacterObject?, int, TimedJob?> maker) =>
        _makers[byCategory] = maker;

    /// <summary>CTimedJobManager::vf01: the job of the category for the owner.</summary>
    public TimedJob? Create(Game? game, CharacterObject? owner, byte byCategory, int nJobID)
    {
        switch (byCategory)
        {
            case TimedJobCategory.None:
                return null;
            case TimedJobCategory.Skill:
            case TimedJobCategory.Penalty:
            case TimedJobCategory.Premium:
            case TimedJobCategory.Premium9:
            case TimedJobCategory.NoneSkillExpDate:
            case TimedJobCategory.CompositeItem:
            case TimedJobCategory.CoolTime:
            case TimedJobCategory.SpecialTrade:
            case TimedJobCategory.CharParam:
            case TimedJobCategory.OpenMarketTicket:
            case TimedJobCategory.EnterWorldGroup:
                return _makers.TryGetValue(byCategory, out var maker) ? maker(game, owner, nJobID) : new PendingTimedJob(byCategory);
            default:
                Diagnostics.AssertFail("CTimedJobManager::CreateJob: category " + byCategory);
                Diagnostics.Log(LogFlags.Fatal, $"Oops, there is an unknown TimedJob!!! [Job Category: {byCategory}]");
                return null;
        }
    }
}

/// <summary>
/// A timed job of a category without a registered maker (only a bare factory, as in tests: the
/// game's registers every category): it starts, keeps its record unchanged (saved as it is) and
/// never ends.
/// </summary>
public sealed class PendingTimedJob(byte byCategory) : TimedJob
{
    private static readonly int[] s_noted = new int[13];

    /// <inheritdoc/>
    public override bool Start(Game game)
    {
        if (Interlocked.Exchange(ref s_noted[byCategory], 1) == 0)
            Diagnostics.Log(LogFlags.Notify, $"No timed job keeper registered for category {byCategory} (the record is kept as it is)");
        return true;
    }

    /// <inheritdoc/>
    public override bool Update(Game game, float fElapsed) => true;
}
