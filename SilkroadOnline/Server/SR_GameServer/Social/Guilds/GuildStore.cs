using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// The shard DB statements of the game server's guild code (GuildMgrCommon.cpp, Guild.cpp's
/// CGuildCommon::Initialize): the selects of select connection 6, the call of connection 7, and
/// the records of the guild tables. Tests supply their own.
/// </summary>
public interface IGuildStore
{
    /// <summary>CGuildMgrCommon::Load: "WHERE ID &lt;&gt; 0" of _GUILD; false when the select fails.</summary>
    bool LoadGuilds(List<InstanceGuild> list);
    /// <summary>CGuildMgrCommon::Load: every row of _ALLIEDCLANS; false when the select fails.</summary>
    bool LoadAlliances(List<InstanceAlliedClan> list);
    /// <summary>CGuildMgrCommon::Load: every row of _GUILDWAR; false when the select fails.</summary>
    bool LoadWars(List<InstanceGuildWar> list);
    /// <summary>CGuildMgrCommon::LoadGuildById: "WHERE ID = %d"; false when the select fails.</summary>
    bool LoadGuildById(uint dwGuildID, List<InstanceGuild> list);
    /// <summary>CGuildCommon::Initialize: "WHERE GuildID = %d" of _GUILDMEMBER; false when the select fails.</summary>
    bool LoadMembers(uint dwGuildID, List<InstanceGuildMember> list);
    /// <summary>CGuildCommon::Initialize: "{?=CALL _DeleteGPHistory (%d)}"; the result of the execution, the return value in <paramref name="value"/>.</summary>
    int DeleteGPHistory(uint dwGuildID, out long value);
    /// <summary>CGuildCommon::Initialize: the GP history of the last 30 days (at most 100, newest first); false when the select fails.</summary>
    bool LoadGPHistory(uint dwGuildID, List<InstanceGPHistory> list);
    /// <summary>CDBTable::CreateRecord of the table slot (a plain record without the table).</summary>
    T CreateRecord<T>(ShardTableSlot slot) where T : DBRecord, new();
}

/// <summary>The guild statements on the shard DB (connections 6 and 7, as the original).</summary>
public sealed class ShardGuildStore(ShardDb db) : IGuildStore
{
    /// <summary>GUILD_DB_SELECT_CONN: the select connection of the guild statements.</summary>
    public const int SelectConnection = 6;
    /// <summary>GUILD_DB_CONN: the connection of the guild procedures.</summary>
    public const int CallConnection = 7;

    /// <inheritdoc/>
    public bool LoadGuilds(List<InstanceGuild> list) => Select(ShardTableSlot.Guild, "WHERE ID <> 0", list);

    /// <inheritdoc/>
    public bool LoadAlliances(List<InstanceAlliedClan> list) =>
        db.GetTable(ShardTableSlot.AlliedClan)?.SelectAll(SelectConnection, list) == 1;

    /// <inheritdoc/>
    public bool LoadWars(List<InstanceGuildWar> list) =>
        db.GetTable(ShardTableSlot.GuildWar)?.SelectAll(SelectConnection, list) == 1;

    /// <inheritdoc/>
    public bool LoadGuildById(uint dwGuildID, List<InstanceGuild> list) =>
        Select(ShardTableSlot.Guild, $"WHERE ID = {unchecked((int)dwGuildID)}", list);

    /// <inheritdoc/>
    public bool LoadMembers(uint dwGuildID, List<InstanceGuildMember> list) =>
        Select(ShardTableSlot.GuildMember, $"WHERE GuildID = {unchecked((int)dwGuildID)}", list);

    /// <inheritdoc/>
    public int DeleteGPHistory(uint dwGuildID, out long value) =>
        Database.ExecDirectWithReturnValue(db.Session, CallConnection, $"{{?=CALL _DeleteGPHistory ({unchecked((int)dwGuildID)})}}",
            true, false, out value);

    /// <inheritdoc/>
    public bool LoadGPHistory(uint dwGuildID, List<InstanceGPHistory> list) =>
        db.GetTable(ShardTableSlot.GPHistory)?.SelectCustom(
            $"SELECT TOP 100 * FROM _GPHistory WHERE GuildID = {unchecked((int)dwGuildID)} AND UsedTime >= ( GETDATE() - 30 ) ORDER BY ID DESC",
            SelectConnection, list, 0) == 1;

    /// <inheritdoc/>
    public T CreateRecord<T>(ShardTableSlot slot) where T : DBRecord, new() =>
        db.GetTable(slot)?.CreateRecord() as T ?? new T();

    private bool Select<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord =>
        db.GetTable(slot)?.SelectWhere(clause, SelectConnection, list, 0) == 1;
}
