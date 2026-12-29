using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// CGuildManager (Guild.cpp; the singleton 0xCF6F68; a CGuildMgrCommon): the game server's copies
/// of the shard's guilds, alliances and guild wars, loaded from the shard DB and kept by the
/// shard manager's notices 0x38F5 (<see cref="OnShardMsg"/>); the guild requests of the players
/// (GuildManager.Requests.cs), the guild jobs to the shard manager and the wait-response
/// questions 5 / 6 / 10 (GuildManager.Jobs.cs).
/// </summary>
public sealed partial class GuildManager : GuildMgrCommon
{
    private readonly Game _game;
    private readonly Dictionary<string, Guild> _guildsByName = new(StringComparer.Ordinal);
    private IGuildStore? _store;

    /// <summary>The manager of the game; the guild questions 5, 6 and 10 join the transactions.</summary>
    public GuildManager(Game game)
    {
        _game = game;
        GuildWaitQuery query = new();
        game.Transactions.RegisterQuery(QueryGuildInvite, query);
        game.Transactions.RegisterQuery(QueryAllianceInvite, query);
        game.Transactions.RegisterQuery(QueryGuildWar, query);
    }

    /// <summary>The wait-response query types of the guilds (trs_wait_response 5 / 6 / 10).</summary>
    public const byte QueryGuildInvite = 5, QueryAllianceInvite = 6, QueryGuildWar = 10;

    /// <summary>The shard DB statements of the guild tables (the shard DB of the services unless a test sets its own).</summary>
    public IGuildStore Store
    {
        get => _store ??= new ShardGuildStore(_game.Services.Db);
        set => _store = value;
    }

    /// <summary>The guild of the ID as the game server's guild (null for none).</summary>
    public new Guild? FindGuild(uint dwGuildID) => base.FindGuild(dwGuildID) as Guild;

    /// <summary>The alliance of the ID as the game server's alliance (null for none).</summary>
    public GuildAlliance? FindGuildAlliance(uint dwAllianceID) => FindAlliance(dwAllianceID) as GuildAlliance;

    /// <summary>
    /// CGuildManager::FindGuildByMember (sub_5DCC10): the first guild (by ID) with a member of the
    /// CharID; null for 0 or none.
    /// </summary>
    public Guild? FindGuildByMember(uint dwCharID)
    {
        if (dwCharID == 0)
            return null;
        foreach (GuildCommon guild in Guilds.Values)
        {
            if (guild.FindMember(dwCharID) != null)
                return guild as Guild;
        }
        return null;
    }

    /// <summary>CGuildManager::FindGuildByName: the guild of the name hash (exact name).</summary>
    public Guild? FindGuildByName(string name) => _guildsByName.GetValueOrDefault(name);

    /// <inheritdoc/>
    protected override Alliance CreateAlliance() => new GuildAlliance();

    /// <summary>
    /// CGuildMgrCommon::vf01 (0x5D17C0): every guild ("WHERE ID &lt;&gt; 0"), every alliance with an ID
    /// and every guild war of the shard DB (select connection 6), then the hostile guilds of the
    /// wars. A failed select asserts (not the alliances') and gives false.
    /// </summary>
    public override bool Load()
    {
        List<InstanceGuild> guilds = [];
        if (!Store.LoadGuilds(guilds))
        {
            FreeAll(guilds);
            Diagnostics.AssertFail("CGuildMgrCommon::Load: guilds");
            return false;
        }
        foreach (InstanceGuild record in guilds)
            CreateGuild(record);
        List<InstanceAlliedClan> alliances = [];
        if (!Store.LoadAlliances(alliances))
        {
            FreeAll(alliances);
            return false;
        }
        foreach (InstanceAlliedClan record in alliances)
        {
            if (record.ID != 0)
                AddAlliance(record);
        }
        List<InstanceGuildWar> wars = [];
        if (!Store.LoadWars(wars))
        {
            FreeAll(wars);
            Diagnostics.AssertFail("CGuildMgrCommon::Load: wars");
            return false;
        }
        foreach (InstanceGuildWar war in wars)
            GuildWars.TryAdd((uint)war.ID, war);
        LinkGuildWars();
        return true;
    }

    private static void FreeAll<T>(List<T> list) where T : DBRecord
    {
        foreach (T record in list)
            record.Owner?.FreeRecord(record);
        list.Clear();
    }

    /// <summary>CGuildMgrCommon::vf02 (0x5D1C40): the guilds are cleared and dropped, the alliance and war records released.</summary>
    public override void Clear()
    {
        foreach (GuildCommon guild in Guilds.Values)
            guild.Clear();
        Guilds.Clear();
        foreach (Alliance alliance in Alliances.Values)
            alliance.ReleaseRecord();
        Alliances.Clear();
        foreach (InstanceGuildWar war in GuildWars.Values)
            war.Owner?.FreeRecord(war);
        GuildWars.Clear();
    }

    /// <summary>
    /// CGuildManager::vf03: the name hash is emptied, then Clear and Load. A failed load ends the
    /// original's process (exit(0)); the port logs it as fatal and keeps running.
    /// </summary>
    public override bool Reset()
    {
        _guildsByName.Clear();
        if (!base.Reset())
        {
            Diagnostics.AssertFail("CGuildManager::Reset: Load failed (the original exits)");
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGuildManager::vf04: a new guild of the record (<see cref="Guild.Initialize"/>; null when it
    /// fails) under its ID and its name (a known ID or name asserts).
    /// </summary>
    public override GuildCommon? CreateGuild(InstanceGuild record)
    {
        Guild guild = new(Store, _game.Votes) { AllianceLookup = FindGuildAlliance };
        if (!guild.Initialize(record))
            return null;
        if (Guilds.ContainsKey((uint)record.ID))
            Diagnostics.AssertFail("CGuildManager::CreateGuild: known ID " + record.ID);
        if (_guildsByName.ContainsKey(record.Name))
            Diagnostics.AssertFail("CGuildManager::CreateGuild: known name");
        Guilds.TryAdd((uint)record.ID, guild);
        _guildsByName.TryAdd(record.Name, guild);
        return guild;
    }

    // 0x30EF {state, guild ID} to the regions of the members.
    private static void SendWarState(Guild guild, byte byState)
    {
        Msg msg = new(GuildOpcodes.WarStateRegion);
        msg.WriteByte(byState);
        msg.WriteUInt32(guild.GetID());
        guild.BroadcastToMemberRegions(msg);
    }

    /// <summary>
    /// CGuildManager::vf05: both guilds of the war get the hostile entry; a guild whose first
    /// hostile guild it is sends 0x30EF {0, guild ID} to the regions of its members. A guild not
    /// loaded stops it (false).
    /// </summary>
    public override bool AddHostileGuilds(InstanceGuildWar war)
    {
        for (int i = 0; i < 2; ++i)
        {
            if (FindGuild(unchecked((uint)war.GetGuild(i))) is not { } guild)
                return false;
            byte byOld = guild.HostileCount;
            guild.AddHostileGuild(war);
            if (guild.HostileCount == 1 && byOld == 0)
                SendWarState(guild, 0);
        }
        return true;
    }

    /// <summary>
    /// CGuildManager::vf06: the hostile entries of both guilds go; a guild without hostile guilds
    /// left sends 0x30EF {1, guild ID}. A guild not loaded or without the entry stops it (false).
    /// </summary>
    public override bool RemoveHostileGuilds(InstanceGuildWar war)
    {
        for (int i = 0; i < 2; ++i)
        {
            if (FindGuild(unchecked((uint)war.GetGuild(i))) is not { } guild || !guild.RemoveHostileGuild(war))
                return false;
            if (guild.HostileCount == 0)
                SendWarState(guild, 1);
        }
        return true;
    }

    /// <summary>CGuildManager::vf07: only asserts (the shard manager counts the kills); 1.</summary>
    public override ushort OnCombatResult(InstanceGuildWar war, GuildMember? killer, GuildMember? victim, int nPoint,
                                          string killerName, string victimName)
    {
        Diagnostics.AssertFail("CGuildManager::OnCombatResult");
        return 1;
    }

    /// <summary>CGuildMgrCommon::vf10 (0x5D2480): the alliance's record is released and the alliance goes.</summary>
    public override void RemoveAlliance(uint dwAllianceID)
    {
        if (!Alliances.TryGetValue(dwAllianceID, out Alliance? alliance))
            return;
        alliance.ReleaseRecord();
        Alliances.Remove(dwAllianceID);
    }

    /// <summary>CGuildMgrCommon::RemoveGuildWar (0x5D1FD0): the hostile guilds are unlinked, the war goes and its record is freed.</summary>
    public override bool RemoveGuildWar(InstanceGuildWar war)
    {
        if (!GuildWars.ContainsKey((uint)war.ID))
            return false;
        RemoveHostileGuilds(war);
        GuildWars.Remove((uint)war.ID);
        war.Owner?.FreeRecord(war);
        return true;
    }

    /// <summary>
    /// CGuildMgrCommon::LoadGuildById (0x5D20B0): the guild record of the ID ("WHERE ID = %d");
    /// more than one row asserts (the first is taken); null (asserted) when the select fails.
    /// </summary>
    public InstanceGuild? LoadGuildById(uint dwGuildID)
    {
        List<InstanceGuild> list = [];
        if (!Store.LoadGuildById(dwGuildID, list))
        {
            FreeAll(list);
            Diagnostics.AssertFail("CGuildMgrCommon::LoadGuildById: select");
            return null;
        }
        if (list.Count > 1)
            Diagnostics.AssertFail("CGuildMgrCommon::LoadGuildById: rows");
        return list.Count > 0 ? list[0] : null;
    }

    /// <summary>The player of an online guild member, as the original's casts (null for none).</summary>
    internal static PlayerCharacter? MemberPC(GuildMember? member) => Guild.MemberPC(member);
}
