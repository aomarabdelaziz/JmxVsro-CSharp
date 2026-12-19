using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;

namespace OpenVSRO.Tests;

// Pure tests of ServerCommon (no database): table descriptions, generated SQL, the column setter
// and dirty-bit semantics, reference data built from in-memory rows. One partial file per area.
internal static partial class ServerCommonTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }
}

// The table layer (BSLib DB) and the shard DB registration.
internal static partial class ServerCommonTests
{
    public static void CoreSqlFormat()
    {
        Check(SqlFormat.Format("a=%u,b=%d,c=%I64d,d=%f,e='%s',%%", [(uint)200, -5, 1234567890123L, 1.5, "x"]) ==
              "a=200,b=-5,c=1234567890123,d=1.500000,e='x',%", "printf subset");
        Check(SqlFormat.Format("%d %u", [-1L, -1]) == "-1 4294967295", "%d / %u truncation");
        Check(!SqlFormat.TryFormatStatement("%s", [new string('a', 0xC00)], out _), "statement over 3 KB fails");
        Check(SqlFormat.TryFormatStatement("%s", [new string('a', 0xBFF)], out _), "statement of 3 KB - 1 fits");
    }

    public static void CoreAutoDescription()
    {
        // A reference table: no declared column, everything into group 1, SELECT *.
        DBTable table = new();
        Check(table.OpenDescribed(RefTables.Get(RefTableSlot.Climate)!,
        [
            DBDescribedColumn.Of("ID", DBColumnType.Int, 1),
            DBDescribedColumn.Of("Name", DBColumnType.String, 2, 129),
        ]), "describe");
        Check(table.Info.Select == "SELECT * FROM _REFCLIMATE" && table.Info.KeyWhere.Length == 0 && table.Info.Count.Length == 0,
              "select without key");
        Check(table.Info.FetchByOrdinal && table.Info.Cells.Count == 2 && table.Info.RowSize == 133, "ordinal fetch, row size");
        Check(table.BuildSelectAllSql() == "SELECT * FROM _REFCLIMATE", "select all");
        Check(table.BuildSelectWhereSql("WHERE ID=1", 1) == "SELECT * FROM _REFCLIMATE WITH (NOLOCK) WHERE ID=1", "select where nolock");
        Check(table.BuildSelectCustomSql("FROM x", 0) == "SELECT * FROM x", "select custom");
        Check(table.BuildSelectCustomSql("SELECT 1", 0) == "SELECT 1", "custom select kept");
        DBRow row = table.CreateRecord<DBRow>();
        Check(row.CellCount == 2 && row.Owner == table, "row cells");
        table.FreeRecord(row);
        Check(row.Owner == null, "freed");
        table.GetRecordUsage(out uint used, out uint total);
        Check(used == 0 && total == 1, "usage");
        Check(!new DBTable().OpenDescribed(RefTables.Get(RefTableSlot.Climate)!, []), "no columns fails");
    }

    public static void CoreDeclaredDescription()
    {
        // Declared Slot only (group 2), the table has three columns: explicit select list.
        DBRecordDescription desc = new("_T", DBTableFlags.Update | DBTableFlags.Insert | DBTableFlags.Delete, () => new InstanceUser(),
            [DBColumnDef.Int("UserJID", 0), DBColumnDef.Int("CharID", 2)]);
        DBTable table = new();
        Check(table.OpenDescribed(desc,
        [
            DBDescribedColumn.Of("UserJID", DBColumnType.Int, 1),
            DBDescribedColumn.Of("Other", DBColumnType.Byte, 2),
            DBDescribedColumn.Of("CharID", DBColumnType.Int, 3, bIdentity: true),
        ]), "describe");
        DBTableInfo info = table.Info;
        Check(info.Select == "SELECT UserJID,CharID FROM _T WHERE UserJID=%d", "select list");
        Check(info.SelectNoLock == "SELECT UserJID,CharID FROM _T WITH (NOLOCK) WHERE UserJID=%d", "nolock");
        Check(!info.FetchByOrdinal, "sequential fetch");
        Check(info.Groups[2].Update == "UPDATE _T SET CharID=%d WHERE UserJID=%d", "group update");
        Check(info.UpdateAll == "UPDATE _T SET CharID=%d WHERE UserJID=%d", "update all");
        Check(info.Insert == "INSERT INTO _T(UserJID ) VALUES(%d )", "insert skips identity");
        Check(info.Count == "SELECT COUNT(UserJID) FROM _T WHERE UserJID=%d", "count");
        Check(table.BuildSelectByKeySql(0, 7) == "SELECT UserJID,CharID FROM _T WHERE UserJID=7", "select by key");
        Check(table.BuildSelectByKeySql(0) == null && table.BuildSelectByKeySql(0, 1, 2) == null, "key count");
        Check(table.BuildDeleteSql(7) == "DELETE FROM _T WHERE UserJID=7", "delete");
        Check(table.BuildCountSql(7) == "SELECT COUNT(UserJID) FROM _T WHERE UserJID=7", "count by key");

        InstanceUser user = table.CreateRecord<InstanceUser>();
        Check(user.BuildUpdate(out string sql, -1) == 1 && sql.Length == 0, "nothing dirty: 1 and no text");
        Check(user.BuildUpdate(out _, 2) == 0 && user.BuildUpdate(out _, 1) == 0 && user.BuildUpdate(out _, 0) == 0, "clean / read-only groups");
        user.UserJID = 7;
        Check(user.Dirty == 0, "key column has no dirty bit");
        user.CharID = 11;
        Check(user.IsDirty(2), "dirty group 2");
        Check(user.BuildUpdate(out sql, 2) == 1 && sql == "UPDATE _T SET CharID=11 WHERE UserJID=7" && !user.IsDirty(2), "group update text");
        user.CharID = 12;
        Check(user.BuildUpdate(out sql, -1) == 1 && sql == "UPDATE _T SET CharID=12 WHERE UserJID=7" && user.Dirty == 0, "all groups text");
        user.CharID = 12;
        Check(user.Dirty == 0, "same value: no dirty bit");
    }

    public static void CoreShardDbRegistration()
    {
        ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
        Check(db.RegisterInstanceTables(), "register instance tables");
        Check(db.GetTable(ShardTableSlot.User)?.Name == "_USER" && db.GetTable(ShardTableSlot.PC)?.Name == "_CHAR", "instance slots");
        Check(db.GetTable(ShardTableSlot.DeletedChar) != null && db.GetTable(ShardTableSlot.Quot) == null, "mode-1 slot set, mode-2 slot empty");
        Check(db.GetLogTable(ShardLogTableSlot.LogSchedule)?.Name == "_LogSchedule", "log slot");
        Check(!db.RegisterInstanceTables(), "a second registration fails (keeper not empty)");
        Check(ShardTableLists.InstanceCommon.Length == 31 && ShardTableLists.InstanceMode1.Length == 5 &&
              ShardTableLists.LogMode1.Length == 5 && ShardTableLists.RefMode1.Length == 26, "list sizes");

        Check(ShardDb.CheckSqlInjection("Hello World", out string found) == 0 && found.Length == 0, "clean text");
        Check(ShardDb.CheckSqlInjection("a'b", out found) == 1 && found == "quotation", "quote");
        Check(ShardDb.CheckSqlInjection("a\"b", out found) == 1 && found == "dbl quotation", "double quote");
        Check(ShardDb.CheckSqlInjection("x; DROP", out found) == 1 && found == ";", "keyword");
        Check(ShardDb.CheckSqlInjection("my_CHARacter", out found) == 1 && found == "_char", "lower-cased keyword");
    }
}
