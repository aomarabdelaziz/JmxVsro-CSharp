using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// The shard DB of the siege fortresses (the tables 0x25 .. 0x2B of g_pShardDB and the statements
/// of AQ_Siege); tests answer it from memory.
/// </summary>
public interface ISiegeStore
{
    /// <summary>CShardDB::GetTable (slot) != NULL.</summary>
    bool HasTable(ShardTableSlot slot);

    /// <summary>CDBTable::SelectAll on connection 6: false when the table is missing or the select fails.</summary>
    bool SelectAll<T>(ShardTableSlot slot, List<T> list) where T : DBRecord;

    /// <summary>CDBTable::SelectWhere on connection 6: false when the table is missing or the select fails.</summary>
    bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord;

    /// <summary>CDBTable::CreateRecord of the table; null when the table is missing.</summary>
    T? CreateRecord<T>(ShardTableSlot slot) where T : DBRecord;

    /// <summary>CDBTable::FreeRecord: the record goes back to its table.</summary>
    void FreeRecord(ShardTableSlot slot, DBRecord? record);

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue (session of g_pShardDB, connection 0, no return value):
    /// the ODBC result.
    /// </summary>
    int Execute(string sql);

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue (connection 0, 1 | DBEXEC_RETURN_INT): the ODBC result,
    /// the procedure's return value in <paramref name="nValue"/>.
    /// </summary>
    int ExecuteWithReturnValue(string sql, out int nValue);

    /// <summary>CDatabase::ExecDirectWithParams (connection 0): the ODBC result; the outputs are written back.</summary>
    int ExecuteWithParams(string sql, IList<DBParam> parameters);
}

/// <summary>The siege store of the shard DB (connections 0 and 6 of its session).</summary>
public sealed class ShardSiegeStore(ShardDb db) : ISiegeStore
{
    /// <summary>The connection of the loads (SelectAll / SelectWhere of the siege tables).</summary>
    public const int SelectConn = 6;

    /// <inheritdoc/>
    public bool HasTable(ShardTableSlot slot) => db.GetTable(slot) != null;

    /// <inheritdoc/>
    public bool SelectAll<T>(ShardTableSlot slot, List<T> list) where T : DBRecord =>
        db.GetTable(slot) is { } table && table.SelectAll(SelectConn, list) != 0;

    /// <inheritdoc/>
    public bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord =>
        db.GetTable(slot) is { } table && table.SelectWhere(clause, SelectConn, list, 0) != 0;

    /// <inheritdoc/>
    public T? CreateRecord<T>(ShardTableSlot slot) where T : DBRecord => db.GetTable(slot)?.CreateRecord<T>();

    /// <inheritdoc/>
    public void FreeRecord(ShardTableSlot slot, DBRecord? record) => db.GetTable(slot)?.FreeRecord(record);

    /// <inheritdoc/>
    public int Execute(string sql) =>
        Database.ExecDirectWithReturnValue(db.Session, 0, sql, false, false, out _);

    /// <inheritdoc/>
    public int ExecuteWithReturnValue(string sql, out int nValue)
    {
        int nResult = Database.ExecDirectWithReturnValue(db.Session, 0, sql, true, false, out long lValue);
        nValue = unchecked((int)lValue);
        return nResult;
    }

    /// <inheritdoc/>
    public int ExecuteWithParams(string sql, IList<DBParam> parameters) =>
        Database.ExecDirectWithParams(db.Session, 0, sql, parameters);
}
