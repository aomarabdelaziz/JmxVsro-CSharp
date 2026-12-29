using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// A row of _STRG_ADD_PACKAGEITEM (PACKAGE_ITEM_ROW, AsyncQuery_Storage.h, 0x1B bytes): the
/// operation, a slot or value, two 64-bit values, a DWORD, the kind and the sub-kind.
/// </summary>
/// <param name="Operation">+00 byOperation: 8, 19, 24 or 43.</param>
/// <param name="Slot">+01 dwSlot: the slot of a new item (kind 0) or the result (kind 2).</param>
/// <param name="Ab05">+05 ab05: the serial of a new item (kind 0), the amount (kind 1).</param>
/// <param name="Value">+0D nValue: the ID64 of a new item (kind 0), the currency mask (kind 1).</param>
/// <param name="Ab15">+15 ab15: the RefObjID of a new item (kind 0).</param>
/// <param name="Kind">+19 byKind: 0 an item, 1 a price, 2 the result.</param>
/// <param name="SubKind">+1A bySubKind: kind 0: 1 a bought item, 2 a token stack.</param>
public readonly record struct PackageItemRow(byte Operation, uint Slot, long Ab05, long Value, uint Ab15, byte Kind, byte SubKind)
{
    /// <summary>sizeof(PACKAGE_ITEM_ROW).</summary>
    public const int Size = 0x1B;
}

/// <summary>
/// The statement of the package item job (AQ_StorageUpdaterForPacakageItem::Execute's
/// PackageItemQuery): the rows the statement returns, in order.
/// </summary>
public interface IPackageItemQueries
{
    /// <summary>
    /// CDBQuery::ExecuteFormat with the row trigger: the rows of the statement into
    /// <paramref name="rows"/>; the query's result (negative: failed).
    /// </summary>
    int Execute(string sql, List<PackageItemRow> rows);
}

/// <summary>
/// The package item statement on the shard database: connection 0, a row of 0x1B bytes, every row
/// taken by the trigger after it is fetched (OnQueryRow).
/// </summary>
public sealed class ShardDbPackageItemQueries(ShardDb db) : IPackageItemQueries
{
    /// <inheritdoc/>
    public int Execute(string sql, List<PackageItemRow> rows)
    {
        DBQuery query = new(db.Session, 0, PackageItemRow.Size);
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                // Before each row: a cleared row buffer.
                Array.Clear(q.Buffer);
                q.BufferOffset = 0;
                return true;
            }
            DBRowReader row = q.Row();
            byte byOperation = row.ReadByte();
            uint dwSlot = row.ReadUInt32();
            long nAb05 = row.ReadInt64();
            long nValue = row.ReadInt64();
            uint dwAb15 = row.ReadUInt32();
            byte byKind = row.ReadByte();
            byte bySubKind = row.ReadByte();
            rows.Add(new PackageItemRow(byOperation, dwSlot, nAb05, nValue, dwAb15, byKind, bySubKind));
            return true;
        };
        return query.ExecuteFormat(sql);
    }
}
