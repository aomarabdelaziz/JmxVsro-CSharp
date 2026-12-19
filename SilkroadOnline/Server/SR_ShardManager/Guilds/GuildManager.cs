using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;

namespace OpenVSRO.ShardManager.Guilds;

/// <summary>
/// The guilds, alliances and guild wars of the shard (CGuildManager, Guild.cpp; g_pGuildManager):
/// the requests 0x78F7 and notifications 0x78FE of the game servers, the answers 0xB8F7 and the
/// notifications 0x38F5 to the game servers. The statements run on the main thread
/// (<see cref="Sql"/>), as the original does; the guilds are loaded at startup.
/// </summary>
/// <remarks>
/// Split by topic: this file has the records and the manager hooks (GuildCommonShard.cpp, the
/// DB helpers of Guild.cpp); <c>.Requests.cs</c> the guild and member requests,
/// <c>.Alliances.cs</c> the unions, <c>.Wars.cs</c> the guild wars, <c>.Crests.cs</c> the crests,
/// <c>.GPHistory.cs</c> the GP and its history, <c>.Notify.cs</c> the 0x38F5 notifications,
/// <c>.SiegeAuthority.cs</c> GuildSiegeAuthority.cpp.
/// </remarks>
public sealed partial class GuildManager : GuildMgrCommon
{
    private readonly ShardServices _services;

    /// <summary>CGuildManager::CreateSingleton (0x437f10): no guilds yet.</summary>
    public GuildManager(ShardServices services)
    {
        _services = services;
        Sql = new GuildSql(services);
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;

    /// <summary>The guild statements (a test may replace it).</summary>
    public GuildSql Sql { get; set; }

    /// <summary>
    /// Every message the guild code sends, with the session it goes to (0: the broadcast to the
    /// game servers). Not in the original: an observer for the tests.
    /// </summary>
    internal Action<uint, Msg>? SentMessages { get; set; }

    /// <summary>BroadcastToGameServers (Guild.cpp): to the running game servers of the shard.</summary>
    internal void Broadcast(Msg msg)
    {
        SentMessages?.Invoke(0, msg);
        if (_services.HasMain)
            _services.Main.BroadcastToGameServers(msg, 0);
    }

    /// <summary>SendAck (Guild.cpp): the answer to the session the request came from.</summary>
    internal void SendAck(uint dwSessionID, Msg ack)
    {
        SentMessages?.Invoke(dwSessionID, ack);
        if (_services.HasMain)
            _services.Main.SendToSession(dwSessionID, ack);
    }

    /// <summary>SendAckResult (Guild.cpp): 0xB8F7 {request, 1} or {request, 2, WORD result}.</summary>
    internal void SendAckResult(uint dwSessionID, uint dwRequestID, ushort wResult) =>
        SendAck(dwSessionID, GuildMessages.AckResult(dwRequestID, wResult));

    private DBTable? Table(ShardTableSlot slot) => _services.Db.GetTable(slot);

    // -------------------------------------------------------------------------------------------
    // Load and clear (GuildCommonShard.cpp)

    /// <summary>
    /// CGuildManager::Load (0x438050) = CGuildMgrCommon::vf01 (0x441260): every guild (ID &lt;&gt; 0;
    /// <see cref="CreateGuild"/>), alliance (ID &lt;&gt; 0) and guild war, then the hostile entries.
    /// False when a table is missing or a select fails (OnLocalDataInitialized does not check it).
    /// </summary>
    public override bool Load()
    {
        DBTable? guildTable = Table(ShardTableSlot.Guild);
        if (guildTable == null)
        {
            Diagnostics.AssertFail("CGuildMgrCommon::Load: no guild table");
            return false;
        }
        List<InstanceGuild> guilds = [];
        if (guildTable.SelectWhere("WHERE ID <> 0", GuildSql.SelectConn, guilds, 0) == 0)
        {
            guildTable.FreeRecords(guilds);
            Diagnostics.AssertFail("CGuildMgrCommon::Load: guild select");
            return false;
        }
        foreach (InstanceGuild record in guilds)
            CreateGuild(record);

        DBTable? allianceTable = Table(ShardTableSlot.AlliedClan);
        if (allianceTable == null)
        {
            Diagnostics.AssertFail("CGuildMgrCommon::Load: no alliance table");
            return false;
        }
        List<InstanceAlliedClan> alliances = [];
        if (allianceTable.SelectAll(GuildSql.SelectConn, alliances) == 0)
        {
            allianceTable.FreeRecords(alliances);
            return false;
        }
        foreach (InstanceAlliedClan record in alliances)
        {
            if (record.ID != 0)
                AddAlliance(record);
        }

        DBTable? warTable = Table(ShardTableSlot.GuildWar);
        if (warTable == null)
        {
            Diagnostics.AssertFail("CGuildMgrCommon::Load: no guild war table");
            return false;
        }
        List<InstanceGuildWar> wars = [];
        if (warTable.SelectAll(GuildSql.SelectConn, wars) == 0)
        {
            warTable.FreeRecords(wars);
            Diagnostics.AssertFail("CGuildMgrCommon::Load: guild war select");
            return false;
        }
        foreach (InstanceGuildWar war in wars)
            GuildWars.TryAdd((uint)war.ID, war);
        LinkGuildWars();
        return true;
    }

    /// <summary>
    /// CGuildMgrCommon::vf02 (0x4416e0; CGuildManager::Clear, OnShutdown): every guild cleared and
    /// dropped, the alliance and war records released.
    /// </summary>
    public override void Clear()
    {
        foreach (GuildCommon guild in Guilds.Values)
            guild.Clear();
        Guilds.Clear();
        foreach (Alliance alliance in Alliances.Values)
            alliance.ReleaseRecord();
        Alliances.Clear();
        DBTable? warTable = Table(ShardTableSlot.GuildWar);
        foreach (InstanceGuildWar war in GuildWars.Values)
            warTable?.FreeRecord(war);
        GuildWars.Clear();
    }

    /// <summary>
    /// CGuildManager::vf03 (0x438060): <see cref="Clear"/>, <see cref="Load"/> (the process exits
    /// when it fails) and 0x38F5 subtype 32 to every game server of the shard. Always true.
    /// </summary>
    public override bool Reset()
    {
        Clear();
        if (!Load())
            Environment.Exit(0);
        Msg msg = GuildMessages.Notify(GuildNotifyTypes.Reloaded);
        SentMessages?.Invoke(0, msg);
        if (_services.HasMain)
            _services.Main.BroadcastToAllGameServers(msg);
        return true;
    }

    /// <summary>
    /// CGuildManager::vf04 (0x4380c0): a guild for the record (<see cref="Guild.Initialize"/>),
    /// added by its ID (a known ID asserts and keeps the old one); null when it cannot be
    /// initialised.
    /// </summary>
    public override GuildCommon? CreateGuild(InstanceGuild record)
    {
        Guild guild = new(_services);
        if (!guild.Initialize(record))
            return null;
        if (Guilds.ContainsKey((uint)record.ID))
            Diagnostics.AssertFail("CGuildManager::CreateGuild: known ID " + record.ID);
        Guilds.TryAdd((uint)record.ID, guild);
        return guild;
    }

    /// <summary>The alliance object of a new entry: the shard manager's alliance with its DB functions.</summary>
    protected override Alliance CreateAlliance() => new ShardAlliance(this);

    /// <summary>The shard alliance of the ID (<see cref="GuildMgrCommon.FindAlliance"/>), null if none.</summary>
    public ShardAlliance? FindShardAlliance(uint dwAllianceID) => FindAlliance(dwAllianceID) as ShardAlliance;

    /// <summary>CGuildManager::vf05 (0x43c260): the hostile entries of both guilds; false at the first guild that is missing or fails.</summary>
    public override bool AddHostileGuilds(InstanceGuildWar war)
    {
        for (int i = 0; i < 2; ++i)
        {
            Guild? guild = FindGuildT((uint)war.GetGuild(i));
            if (guild == null || !guild.AddHostileGuild(war))
                return false;
        }
        return true;
    }

    /// <summary>CGuildManager::vf06 (0x43c2c0): removes the hostile entries of both guilds; false at the first guild that is missing or fails.</summary>
    public override bool RemoveHostileGuilds(InstanceGuildWar war)
    {
        for (int i = 0; i < 2; ++i)
        {
            Guild? guild = FindGuildT((uint)war.GetGuild(i));
            if (guild == null || !guild.RemoveHostileGuild(war))
                return false;
        }
        return true;
    }

    /// <summary>CGuildMgrCommon::vf10 (0x4420f0): releases the alliance's record and removes it; nothing for an unknown alliance.</summary>
    public override void RemoveAlliance(uint dwAllianceID)
    {
        if (!Alliances.TryGetValue(dwAllianceID, out Alliance? alliance))
            return;
        alliance.ReleaseRecord();
        Alliances.Remove(dwAllianceID);
    }

    /// <summary>CGuildMgrCommon::RemoveGuildWar (0x441a70): unlinks, removes and releases the record; false for an unknown war.</summary>
    public override bool RemoveGuildWar(InstanceGuildWar war)
    {
        if (!GuildWars.Remove((uint)war.ID))
            return false;
        RemoveHostileGuilds(war);
        DBTable? table = Table(ShardTableSlot.GuildWar);
        if (table == null)
        {
            Diagnostics.AssertFail("CGuildMgrCommon::RemoveGuildWar: no table");
            return false;
        }
        table.FreeRecord(war);
        return true;
    }

    /// <summary>CGuildManager::FindGuildT: the guild of the ID as the shard's class, null if none.</summary>
    public Guild? FindGuildT(uint dwGuildID) => FindGuild(dwGuildID) as Guild;

    // -------------------------------------------------------------------------------------------
    // Record loads (GuildCommonShard.cpp)

    /// <summary>
    /// CGuildMgrCommon::LoadGuildById (0x441b50): the guild record of the ID; more than one row
    /// asserts (the first is used). Null when the select fails or finds nothing.
    /// </summary>
    public InstanceGuild? LoadGuildById(uint dwGuildID) =>
        LoadRecordById<InstanceGuild>(ShardTableSlot.Guild, dwGuildID, false);

    /// <summary>CGuildMgrCommon::LoadAllianceById (0x441d20): the alliance record of the ID; any count but one asserts.</summary>
    public InstanceAlliedClan? LoadAllianceById(uint dwAllianceID) =>
        LoadRecordById<InstanceAlliedClan>(ShardTableSlot.AlliedClan, dwAllianceID, true);

    /// <summary>
    /// LoadRecordById (GuildCommonShard.cpp). Deviation: an empty result gives null (the original
    /// reads the front of the empty list); further rows go back to the table.
    /// </summary>
    private T? LoadRecordById<T>(ShardTableSlot slot, uint dwID, bool bExactlyOne) where T : DBRecord
    {
        DBTable? table = Table(slot);
        if (table == null)
        {
            Diagnostics.AssertFail("LoadRecordById: no table");
            return null;
        }
        List<T> list = [];
        if (table.SelectWhere(GuildSql.WhereID((int)dwID), GuildSql.SelectConn, list, 0) == 0)
        {
            table.FreeRecords(list);
            Diagnostics.AssertFail("LoadRecordById: select");
            return null;
        }
        if (bExactlyOne ? list.Count != 1 : list.Count > 1)
            Diagnostics.AssertFail("LoadRecordById: row count " + list.Count);
        if (list.Count == 0)
            return null;
        for (int i = 1; i < list.Count; ++i)
            table.FreeRecord(list[i]);
        return list[0];
    }

    /// <summary>
    /// CGuildCommon::LoadMemberRecord (0x440b10): the member record of the character in the guild;
    /// null for ID 0, a failed select (asserted) or no row. Further rows go back to the table.
    /// </summary>
    public InstanceGuildMember? LoadMemberRecord(uint dwCharID, uint dwGuildID)
    {
        if (dwGuildID == 0 || dwCharID == 0)
            return null;
        DBTable? table = Table(ShardTableSlot.GuildMember);
        if (table == null)
        {
            Diagnostics.AssertFail("CGuildCommon::LoadMemberRecord: no table");
            return null;
        }
        List<InstanceGuildMember> list = [];
        if (table.SelectWhere(GuildSql.WhereGuildAndChar(dwGuildID, dwCharID), GuildSql.SelectConn, list, 0) == 0)
        {
            table.FreeRecords(list);
            Diagnostics.AssertFail("CGuildCommon::LoadMemberRecord: select");
            return null;
        }
        if (list.Count == 0)
            return null;
        for (int i = 1; i < list.Count; ++i)
            table.FreeRecord(list[i]);
        return list[0];
    }

    // -------------------------------------------------------------------------------------------
    // Guilds and members (DB helpers of Guild.cpp)

    /// <summary>
    /// GuildMgr_FindMemberSession_4386A0 (0x4386a0, CMainProcess::OnCharLobbyDelete): the
    /// character is the master of the guild; false without such a guild.
    /// </summary>
    public bool IsMemberMaster(uint dwGuildID, uint dwCharID) => FindGuild(dwGuildID)?.IsMemberMaster(dwCharID) ?? false;

    /// <summary>CGuildManager::DeleteGuild (0x4381c0): <see cref="Guild.DBDeleteGuild"/>, then the guild is dropped.</summary>
    public ushort DeleteGuild(uint dwGuildID, uint dwCharID)
    {
        if (FindGuildT(dwGuildID) is not { } guild)
            return GuildResults.GuildNotFound;
        ushort wResult = guild.DBDeleteGuild(dwCharID);
        if (wResult == GuildResults.Ok)
            Guilds.Remove(dwGuildID);
        return wResult;
    }

    /// <summary>
    /// CGuildManager::RemoveMember (0x43b2d0): <see cref="Guild.DBDeleteMember"/> (reason 3: the
    /// character is deleted for good, no statement), then 0x38F5 subtype 3.
    /// </summary>
    public ushort RemoveMember(uint dwGuildID, uint dwCharID, byte byReason)
    {
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
            return GuildResults.GuildNotFound;
        ushort wResult = guild.DBDeleteMember(dwGuildID, dwCharID, byReason);
        if (wResult == GuildResults.Ok)
            SendLeaveResult(dwGuildID, dwCharID, byReason);
        return wResult;
    }

    /// <summary>
    /// CGuildManager::IsValidGuildName (0x43b810, also 0x7450): 1 for a valid name, 0x4C18 not
    /// 2..12 bytes, 0x4C19 refused by the name check, 0x4C1A in use.
    /// </summary>
    public ushort IsValidGuildName(string name)
    {
        ushort wFormat = CheckGuildNameLength(name);
        if (wFormat != GuildResults.Ok)
            return wFormat;
        if (_services.HasMain && !_services.Main.IsValidCharName(name))
            return GuildResults.NameInvalid;
        if (DBIsExistingGuildName(name))
            return GuildResults.NameInUse;
        return GuildResults.Ok;
    }

    /// <summary>The length check of <see cref="IsValidGuildName"/>: 2..12 bytes (lstrlenA), else 0x4C18.</summary>
    public static ushort CheckGuildNameLength(string name) =>
        (uint)(Ansi.Encoding.GetByteCount(name) - 2) > 10 ? GuildResults.NameLength : GuildResults.Ok;

    /// <summary>CGuildManager::DBIsExistingGuildName (0x43b900): _Guild_IsExistingGuildName; false when the statement fails.</summary>
    public bool DBIsExistingGuildName(string name)
    {
        if (name.Length == 0)
            Diagnostics.AssertFail("CGuildManager::DBIsExistingGuildName: empty");
        if (!Sql.ExecProcedure(GuildSql.IsExistingGuildName(name), out int nResult))
            return false;
        return nResult != 0;
    }

    /// <summary>
    /// CGuildManager::DBCreateGuild (0x43b9d0): _Guild_Create; the new guild ID, or the error of
    /// the result (-5 / failure 0x4C1B, -1000 0x4C1A, -3 0x4C1C, -2 0x4C12, -1 no member).
    /// </summary>
    public ushort DBCreateGuild(uint dwCharID, out uint dwGuildID, string name)
    {
        dwGuildID = 0;
        if (!Sql.ExecProcedure(GuildSql.CreateGuild(name, dwCharID), out int nResult))
            return GuildResults.CreateFailed;
        if (nResult > 0)
        {
            dwGuildID = (uint)nResult;
            return GuildResults.Ok;
        }
        switch (nResult)
        {
            case -5:
                return GuildResults.CreateFailed;
            case -1000:
                return GuildResults.NameInUse;
            case -3:
                return GuildResults.DbFailed;
            case -2:
                return GuildResults.AlreadyInGuild;
            case -1:
                return GuildResults.MemberNotFound;
            default:
                Log.Printf(LogFlags.FatalToFile, $"Create Guild Failed!!! [UNKNOWN REASON:{nResult}]");
                return GuildResults.Failed;
        }
    }

    /// <summary>CGuildManager::DBAddMember (0x43ca00): _Guild_AddMember with member class 10.</summary>
    public ushort DBAddMember(uint dwGuildID, uint dwCharID)
    {
        if (!Sql.ExecProcedure(GuildSql.AddMember(dwGuildID, dwCharID), out int nResult))
            return GuildResults.DbFailed;
        if (nResult > 0)
            return GuildResults.Ok;
        return nResult switch
        {
            -1 => GuildResults.MemberNotFound,
            -2 => GuildResults.AlreadyInGuild,
            -3 => GuildResults.DbFailed,
            -1000 => GuildResults.GuildNotFound,
            _ => GuildResults.Failed,
        };
    }

    /// <summary>CGuildManager::BroadcastToGuild (0x43de80): the online members of the guild become participants of the call user job.</summary>
    public void BroadcastToGuild(uint dwGuildID, Transaction job) => FindGuildT(dwGuildID)?.BroadcastToOnlineMembers(job);
}
