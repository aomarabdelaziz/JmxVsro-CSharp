using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Items;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// The item records the game server makes itself belong to the _ITEMS table, so their UPDATE can be
// built (a devil spirit bought in the session and activated at once answered 0x1811 and
// disconnected: its record had no table).
internal static partial class GameServerTests
{
    public static void ItemRecordsOwnTable()
    {
        DBTable table = SaveTable(InstanceItem.Table);

        InstanceItem bare = ItemRecords.Create(null);
        bare.Data = 1234;
        Check(bare.Owner == null, "a record without the table is detached");
        Check(bare.BuildUpdate(out _, -1) == 0, "a detached record builds no update");

        InstanceItem record = ItemRecords.Create(table);
        Check(record.Owner == table, "the new record belongs to the item table");
        Check(record.Dirty == 0, "InitData leaves no dirty bit");
        record.ID64 = 77;
        record.ClearAllDirty();
        record.Data = 1234;
        Check(record.BuildUpdate(out string sql, -1) == 1 && sql.Contains("1234") && sql.Contains("_ITEMS"),
            "the activation's update is built: " + sql);

        InstanceItem copy = ItemRecords.CreateLike(record);
        Check(copy.Owner == table, "a copy belongs to the source's table");
        Check(ItemRecords.CreateLike(bare).Owner == null, "a copy of a detached record stays detached");
    }
}
