using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Social.Votes;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer;

/// <summary>The guilds and the votes of the game (CGuildManager 0xCF6F68, CVoteManager 0xD6A9A0).</summary>
public sealed partial class Game
{
    private GuildManager? _guilds;
    private VoteManager? _votes;

    /// <summary>CGuildManager: the guilds, alliances and guild wars (made on first use; it registers the guild queries 5 / 6 / 10).</summary>
    public GuildManager Guilds => _guilds ??= new GuildManager(this);

    /// <summary>CVoteManager: the guild master votes.</summary>
    public VoteManager Votes => _votes ??= new VoteManager(this);

    /// <summary>
    /// CGame::IsValidCharName (Game.cpp:2157): no space, no SQL injection
    /// (<see cref="ShardDb.CheckSqlInjection"/>), and allowed by the name filter.
    /// </summary>
    public bool IsValidCharName(string name)
    {
        if (name.Contains(' '))
            return false;
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
            return false;
        return NameFilter.IsAllowedName(name);
    }
}
