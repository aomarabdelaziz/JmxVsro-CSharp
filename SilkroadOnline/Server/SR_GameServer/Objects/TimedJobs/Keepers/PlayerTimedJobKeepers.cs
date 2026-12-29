namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// The clocks a keeper reads: time(NULL) / _time32 (the seconds since 1970) and
/// CDateTime::GetCurrent (the local time). They are the game's (<see cref="Game.UnixNow"/>,
/// <see cref="Game.LocalNow"/>), taken when the keeper is made, so that the slots without a game
/// (Initialize, BuildSaveQuery) read the same clocks as the others.
/// </summary>
public sealed class TimedJobClock(Func<long> unixNow, Func<DateTime> localNow)
{
    /// <summary>The clocks of the system (a keeper made without a game).</summary>
    public static TimedJobClock System { get; } = new(static () => DateTimeOffset.UtcNow.ToUnixTimeSeconds(), static () => DateTime.Now);

    /// <summary>The clocks of the game; the system's without one.</summary>
    public static TimedJobClock Of(Game? game) => game == null ? System : new(game.UnixNow, game.LocalNow);

    /// <summary>time(NULL) / _time32(NULL): the seconds since 1970, as the 32-bit value the records keep.</summary>
    public int Now => unchecked((int)unixNow());

    /// <summary>CDateTime::GetCurrent: the local time.</summary>
    public DateTime LocalNow => localNow();
}

/// <summary>
/// The keepers of a player's timed job categories (CTimedJobManager::vf01, 0x6565F0): 0
/// <see cref="SkillKeeper"/> (only when the skill can engage), 2 <see cref="PenaltyKeeper"/>, 3 / 9
/// <see cref="PremiumKeeper"/>, 4 <see cref="NoneSkillExpDateJob"/>, 5
/// <see cref="CompositeItemKeeper"/>, 6 <see cref="CoolTimeKeeper"/>, 10
/// <see cref="CharParamKeeper"/>, 11 <see cref="OpenMarketTicketKeeper"/>, 12
/// <see cref="EnterWorldGroupKeeper"/>. Category 1 has no class (the factory gives none); 7
/// (CTJ_SpecialTradeKeeper) belongs to the trade jobs.
/// </summary>
public static class PlayerTimedJobKeepers
{
    /// <summary>Registers the makers of the categories above; the factory.</summary>
    public static TimedJobFactory Register(TimedJobFactory factory)
    {
        factory.Register(TimedJobCategory.Skill, static (game, owner, nJobID) =>
            game != null && owner != null && SkillKeeper.CanEngage(game, unchecked((uint)nJobID), owner) ? new SkillKeeper(TimedJobClock.Of(game)) : null);
        factory.Register(TimedJobCategory.Penalty, static (game, _, _) => new PenaltyKeeper(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.Premium, static (game, _, _) => new PremiumKeeper(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.Premium9, static (game, _, _) => new PremiumKeeper(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.NoneSkillExpDate, static (game, _, _) => new NoneSkillExpDateJob(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.CompositeItem, static (game, _, _) => new CompositeItemKeeper(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.CoolTime, static (_, _, _) => new CoolTimeKeeper());
        factory.Register(TimedJobCategory.CharParam, static (game, _, _) => new CharParamKeeper(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.OpenMarketTicket, static (game, _, _) => new OpenMarketTicketKeeper(TimedJobClock.Of(game)));
        factory.Register(TimedJobCategory.EnterWorldGroup, static (game, _, _) => new EnterWorldGroupKeeper(TimedJobClock.Of(game)));
        return factory;
    }
}
