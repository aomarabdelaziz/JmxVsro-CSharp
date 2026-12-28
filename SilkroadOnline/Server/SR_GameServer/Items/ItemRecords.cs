using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// CDBTable::CreateRecord of the _ITEMS table (g_pShardDB-&gt;GetTable(TABLE_ITEM)) for the items the
/// game server makes itself (purchases, drops, splits, copies). Every item record of the original
/// comes from that table, so its later UPDATEs (<see cref="DBRecord.BuildUpdate(out string, int)"/>:
/// the avatar activation, the enchant, the repair, ...) find the table's columns. A record made
/// without the table builds no update.
/// </summary>
internal static class ItemRecords
{
    /// <summary>A new record of <paramref name="table"/> (InitData done); a detached record without one (tests).</summary>
    public static InstanceItem Create(DBTable? table)
    {
        if (table?.CreateRecord() is InstanceItem record)
            return record;
        InstanceItem detached = new();
        detached.InitData();
        return detached;
    }

    /// <summary>A new record of the table <paramref name="source"/> belongs to (for its copies).</summary>
    public static InstanceItem CreateLike(InstanceItem source) => Create(source.Owner);
}
