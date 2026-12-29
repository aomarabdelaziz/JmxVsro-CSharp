using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>
/// The shard database of the training camps (g_pShardDB as the camp code uses it): the selects
/// of the camp, member, buff and honor rank tables on connection 6
/// (<see cref="TrainingCampCommon.SelectConn"/>), the new records of a table and the update
/// statements of AQ_TrainingCampQuery on connection 7. Tests answer them from memory.
/// </summary>
public interface ITrainingCampStore
{
    /// <summary>The shard DB the camps give their records back to (null: the records are only dropped).</summary>
    ShardDb? Db { get; }

    /// <summary>CDBTable::SelectWhere on connection 6: false when the table is missing or the select fails.</summary>
    bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord;

    /// <summary>CDBTable::CreateRecord of the table; null when the table is missing.</summary>
    T? CreateRecord<T>(ShardTableSlot slot) where T : DBRecord;

    /// <summary>CDBObjectList_DetachAndClear: the rows go back to their table and the list is emptied.</summary>
    void FreeRecords<T>(ShardTableSlot slot, List<T> list) where T : DBRecord;

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue (connection 7, no return value) of an update statement:
    /// the ODBC result (0 / 1 success).
    /// </summary>
    int Execute(string sql);
}

/// <summary>The training camp store of the shard DB (connections 6 and 7 of its session).</summary>
public sealed class ShardTrainingCampStore(ShardDb db) : ITrainingCampStore
{
    /// <summary>The connection of AQ_TrainingCampQuery's update statements.</summary>
    public const int UpdateConn = 7;

    /// <inheritdoc/>
    public ShardDb? Db => db;

    /// <inheritdoc/>
    public bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord =>
        db.GetTable(slot) is { } table && table.SelectWhere(clause, TrainingCampCommon.SelectConn, list, 0) != 0;

    /// <inheritdoc/>
    public T? CreateRecord<T>(ShardTableSlot slot) where T : DBRecord => db.GetTable(slot)?.CreateRecord<T>();

    /// <inheritdoc/>
    public void FreeRecords<T>(ShardTableSlot slot, List<T> list) where T : DBRecord
    {
        db.GetTable(slot)?.FreeRecords(list);
        list.Clear();
    }

    /// <inheritdoc/>
    public int Execute(string sql) =>
        Database.ExecDirectWithReturnValue(db.Session, UpdateConn, sql, false, false, out _);
}
