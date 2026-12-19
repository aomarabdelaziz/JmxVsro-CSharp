using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ServerCommon.Guilds;

/// <summary>
/// The guild manager base (CGuildMgrCommon, ServerCommon\GuildCommon.h; 0x28 bytes, ctor 0x441060):
/// the guilds, alliances and guild wars by ID. The shard manager's CGuildManager derives from it.
/// </summary>
/// <remarks>
/// Hooks the shard manager supplies (SR_ShardManager\GuildCommonShard.cpp and Guild.cpp):
/// <list type="bullet">
/// <item><see cref="Load"/> (vf01 0x441260) / <see cref="Clear"/> (vf02 0x4416e0): the guilds,
/// alliances and wars from / back to the shard DB;</item>
/// <item><see cref="CreateGuild"/>, <see cref="AddHostileGuilds"/>, <see cref="RemoveHostileGuilds"/>,
/// <see cref="OnCombatResult"/> (vf04 .. vf07, pure in the original);</item>
/// <item><see cref="RemoveAlliance"/> (vf10 0x4420f0) and <see cref="RemoveGuildWar"/> (0x441a70),
/// which release records;</item>
/// <item><see cref="CreateAlliance"/>: the alliance object of a new map entry (the shard manager's
/// alliance subclass with its DB functions).</item>
/// </list>
/// The static DB loads LoadGuildById / LoadAllianceById (0x441b50 / 0x441d20) are the shard
/// manager's and are not declared here.
/// </remarks>
public abstract class GuildMgrCommon
{
    /// <summary>+04 m_mapGuild: guild ID -> guild, in ID order.</summary>
    public SortedDictionary<uint, GuildCommon> Guilds { get; } = [];

    /// <summary>+10 m_mapAlliance: alliance ID -> alliance, in ID order.</summary>
    public SortedDictionary<uint, Alliance> Alliances { get; } = [];

    /// <summary>+1C m_mapGuildWar: war ID -> war record, in ID order.</summary>
    public SortedDictionary<uint, InstanceGuildWar> GuildWars { get; } = [];

    // -- hooks ------------------------------------------------------------------------------------

    /// <summary>CGuildMgrCommon::vf01 (0x441260): every guild (ID &lt;&gt; 0), alliance (ID &lt;&gt; 0) and guild war, then <see cref="LinkGuildWars"/>.</summary>
    public abstract bool Load();

    /// <summary>CGuildMgrCommon::vf02 (0x4416e0): clears and drops the guilds, releases the alliance and war records.</summary>
    public abstract void Clear();

    /// <summary>
    /// MgrCommon_Reset_441900 (0x441900, slot 3): <see cref="Clear"/>, then <see cref="Load"/>;
    /// Load's result. The shard manager's CGuildManager::vf03 overrides it (always true).
    /// </summary>
    public virtual bool Reset()
    {
        Clear();
        return Load();
    }

    /// <summary>vf04: a guild of the record (added to <see cref="Guilds"/> by the implementation).</summary>
    public abstract GuildCommon? CreateGuild(InstanceGuild record);

    /// <summary>vf05: the hostile entries of both guilds of the war.</summary>
    public abstract bool AddHostileGuilds(InstanceGuildWar war);

    /// <summary>vf06: removes the hostile entries of both guilds of the war.</summary>
    public abstract bool RemoveHostileGuilds(InstanceGuildWar war);

    /// <summary>vf07: a kill of a guild war; the error code.</summary>
    public abstract ushort OnCombatResult(InstanceGuildWar war, GuildMember? killer, GuildMember? victim, int nPoint,
                                          string killerName, string victimName);

    /// <summary>
    /// CGuildMgrCommon::vf10 (0x4420f0): releases the alliance's record
    /// (<see cref="Alliance.ReleaseRecord"/>) and removes it; nothing for an unknown alliance.
    /// </summary>
    public abstract void RemoveAlliance(uint dwAllianceID);

    /// <summary>CGuildMgrCommon::RemoveGuildWar (0x441a70): unlinks (<see cref="RemoveHostileGuilds"/>), removes and releases the record; false for an unknown war.</summary>
    public abstract bool RemoveGuildWar(InstanceGuildWar war);

    /// <summary>
    /// The alliance object of a new map entry (CAlliance_MakeMapValue 0x4432a0 builds it from a
    /// temporary CAlliance). The default is a plain <see cref="Alliance"/>.
    /// </summary>
    protected virtual Alliance CreateAlliance() => new();

    // -- alliances --------------------------------------------------------------------------------

    /// <summary>CGuildMgrCommon::vf08 (0x441ef0): the alliance of the record's ID (a new one when there is none), bound to the record.</summary>
    public virtual Alliance AddAlliance(InstanceAlliedClan record)
    {
        uint dwAllianceID = (uint)record.ID;
        if (!Alliances.TryGetValue(dwAllianceID, out Alliance? alliance))
        {
            alliance = CreateAlliance();
            Alliances.Add(dwAllianceID, alliance);
        }
        alliance.Record = record;
        return alliance;
    }

    /// <summary>CGuildMgrCommon::vf09 (0x442030): null for ID 0 or an unknown alliance.</summary>
    public virtual Alliance? FindAlliance(uint dwAllianceID)
    {
        if (dwAllianceID == 0)
            return null;
        return Alliances.TryGetValue(dwAllianceID, out Alliance? alliance) ? alliance : null;
    }

    /// <summary>CGuildMgrCommon::vf11 (0x442090): the alliance has the guild (false when unknown).</summary>
    public virtual bool AllianceHasGuild(uint dwAllianceID, uint dwGuildID) =>
        Alliances.TryGetValue(dwAllianceID, out Alliance? alliance) && alliance.HasGuild(dwGuildID);

    // -- guilds and wars ----------------------------------------------------------------------------

    /// <summary>CGuildMgrCommon::FindGuild (0x40bf10): null for ID 0 or an unknown guild.</summary>
    public GuildCommon? FindGuild(uint dwGuildID)
    {
        if (dwGuildID == 0)
            return null;
        return Guilds.TryGetValue(dwGuildID, out GuildCommon? guild) ? guild : null;
    }

    /// <summary>CGuildMgrCommon::LinkGuildWars (0x441920): <see cref="AddHostileGuilds"/> for every war, in war ID order.</summary>
    public void LinkGuildWars()
    {
        foreach (InstanceGuildWar war in GuildWars.Values)
            AddHostileGuilds(war);
    }

    /// <summary>CGuildMgrCommon::AddGuildWar (0x441990): false when the war ID is known; else links the guilds (<see cref="AddHostileGuilds"/>) and adds it.</summary>
    public bool AddGuildWar(InstanceGuildWar war)
    {
        uint dwWarID = (uint)war.ID;
        if (GuildWars.ContainsKey(dwWarID))
            return false;
        AddHostileGuilds(war);
        GuildWars.Add(dwWarID, war);
        return true;
    }

    /// <summary>CGuildMgrCommon::FindGuildWar (0x441a10): null for an unknown war.</summary>
    public InstanceGuildWar? FindGuildWar(uint dwWarID) =>
        GuildWars.TryGetValue(dwWarID, out InstanceGuildWar? war) ? war : null;
}
