using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.Login;

/// <summary>
/// The selects and calls the loaders of the game server run on the shard database (CDBTable on
/// connection 1, CDatabase::ExecDirectWithReturnValue) and the statements of the save (connection
/// 0). The jobs run them on their overlap task; tests answer them from memory.
/// </summary>
public interface IShardQueries
{
    /// <summary>The table of the slot is registered.</summary>
    bool HasTable(ShardTableSlot slot);
    /// <summary>CDBTable::SelectCustom: a full SELECT (or a condition after the table's columns); true when every row was read.</summary>
    bool SelectCustom<T>(ShardTableSlot slot, string sql, List<T> list) where T : DBRecord;
    /// <summary>CDBTable::SelectWhere: the table's SELECT with the clause; true when every row was read.</summary>
    bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord;
    /// <summary>CDBTable::SelectByKey: the rows of the key values; true when every row was read.</summary>
    bool SelectByKey<T>(ShardTableSlot slot, List<T> list, params object[] keys) where T : DBRecord;
    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue: a "{?=CALL ...}" with an int return value (a bigint one
    /// with <paramref name="bInt64"/>); the ODBC result (0 / 1 success, 100 no data).
    /// </summary>
    int CallWithReturnValue(string sql, bool bInt64, out long value);
    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue without a return value on connection 0 (the statements
    /// of the character data save): the ODBC result (0 / 1 success).
    /// </summary>
    int Execute(string sql);
    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue (flag 3) on connection 0: a "{?=CALL ...}" of the storage
    /// statements with an int return value; the ODBC result (0 / 1 success).
    /// </summary>
    int ExecuteWithReturnValue(string sql, out int value);
    /// <summary>
    /// CDatabase::ExecDirectWithParams on connection 0: the statement with bound parameters, whose
    /// output values are written back; the ODBC result (0 / 1 success).
    /// </summary>
    int ExecuteWithParams(string sql, IList<DBParam> parameters);
    /// <summary>
    /// CDatabase::ExecDirectWithParams on the given connection (the GM command's
    /// _GetNPCPosByCodename runs on connection 1); by default the statement of
    /// <see cref="ExecuteWithParams(string, IList{DBParam})"/>.
    /// </summary>
    int ExecuteWithParams(int nConnection, string sql, IList<DBParam> parameters) => ExecuteWithParams(sql, parameters);
}

/// <summary>The queries on the tables of the shard database (connection 1, the default template).</summary>
public sealed class ShardDbQueries(ShardDb db) : IShardQueries
{
    private const int Connection = 1;

    /// <inheritdoc/>
    public bool HasTable(ShardTableSlot slot) => db.GetTable(slot) != null;

    /// <inheritdoc/>
    public bool SelectCustom<T>(ShardTableSlot slot, string sql, List<T> list) where T : DBRecord =>
        db.GetTable(slot)?.SelectCustom(sql, Connection, list, 0) == 1;

    /// <inheritdoc/>
    public bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord =>
        db.GetTable(slot)?.SelectWhere(clause, Connection, list, 0) == 1;

    /// <inheritdoc/>
    public bool SelectByKey<T>(ShardTableSlot slot, List<T> list, params object[] keys) where T : DBRecord =>
        db.GetTable(slot)?.SelectByKey(Connection, list, 0, keys) == 1;

    /// <inheritdoc/>
    public int CallWithReturnValue(string sql, bool bInt64, out long value) =>
        Database.ExecDirectWithReturnValue(db.Session, Connection, sql, true, bInt64, out value);

    /// <inheritdoc/>
    public int Execute(string sql) =>
        Database.ExecDirectWithReturnValue(db.Session, 0, sql, false, false, out _);

    /// <inheritdoc/>
    public int ExecuteWithReturnValue(string sql, out int value)
    {
        int nResult = Database.ExecDirectWithReturnValue(db.Session, 0, sql, true, false, out long nValue);
        value = unchecked((int)nValue);
        return nResult;
    }

    /// <inheritdoc/>
    public int ExecuteWithParams(string sql, IList<DBParam> parameters) =>
        Database.ExecDirectWithParams(db.Session, 0, sql, parameters);

    /// <inheritdoc/>
    public int ExecuteWithParams(int nConnection, string sql, IList<DBParam> parameters) =>
        Database.ExecDirectWithParams(db.Session, nConnection, sql, parameters);
}
