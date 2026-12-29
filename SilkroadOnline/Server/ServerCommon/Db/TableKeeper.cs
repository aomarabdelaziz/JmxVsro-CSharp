using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Db;

/// <summary>
/// The rows of one reference table read at startup (RefTableEntry, 16 bytes in the original): the
/// table and its records in the order the database returned them. The reference data builders
/// read the rows; afterwards the entries and the table are dropped.
/// </summary>
public sealed class RefTableEntry
{
    /// <summary>An entry of the table with no rows yet.</summary>
    public RefTableEntry(DBTable table)
    {
        Table = table;
    }

    /// <summary>An entry with the given rows (tests and in-memory builds).</summary>
    public RefTableEntry(DBTable table, IEnumerable<DBRecord> rows)
    {
        Table = table;
        Rows.AddRange(rows);
    }

    /// <summary>m_pTable: the table the rows come from.</summary>
    public DBTable Table { get; }

    /// <summary>m_listRows: the rows.</summary>
    public List<DBRecord> Rows { get; } = [];

    /// <summary>The table name (TableKeeper_GetEntryNameCStr).</summary>
    public string TableName => Table.Name;

    /// <summary>RefTableEntry::Delete: the rows back to their table, the list emptied.</summary>
    public void Delete() => Table.FreeRecords(Rows);
}

/// <summary>
/// The table keeper of the shard DB (CTableKeeper, 0x18 bytes): a session pool and one
/// <see cref="DBTable"/> per slot. <see cref="ShardDb"/> keeps two (the instance tables and the
/// log tables); RegisterRefTables uses a local one for the reference tables. Registration happens
/// once at startup on one thread; <see cref="GetTable"/> may then be called from any thread.
/// </summary>
public sealed class TableKeeper
{
    private DBTable?[] _tables = [];

    /// <summary>m_pSession: the pool the tables are described and read on.</summary>
    public DBSessionMgr? Session { get; private set; }

    /// <summary>The slots (null: not registered).</summary>
    public IReadOnlyList<DBTable?> Tables => _tables;

    /// <summary>
    /// For tests: describe the registered tables from their declared columns instead of the
    /// database (<see cref="DBDescribedColumn.Of"/> per declared column). Set before
    /// <see cref="Init"/> with a null session.
    /// </summary>
    public bool DescribeFromDeclaration { get; init; }

    /// <summary>
    /// CTableKeeper::Init (0x61b150): requires a session (unless <see cref="DescribeFromDeclaration"/>)
    /// and an empty keeper; then <paramref name="nCount"/> empty slots.
    /// </summary>
    public bool Init(DBSessionMgr? session, int nCount)
    {
        if ((session == null && !DescribeFromDeclaration) || _tables.Length != 0)
            return false;
        Session = session;
        _tables = new DBTable?[nCount];
        return true;
    }

    /// <summary>
    /// CTableKeeper::RegisterTable_&lt;T&gt; (e.g. CRefClimate 0x532c60, CInstanceUser 0x541fd0):
    /// opens the table of the description in slot <paramref name="nSlot"/>, describing its columns
    /// on the keeper's session when <paramref name="bDescribe"/> is set. A slot out of range or
    /// already taken asserts and fails; a failed open shows "DBTable Registering Failed: &lt;table&gt;";
    /// an exception shows "... (exception catched... maybe code's table define differ with DB's one)".
    /// </summary>
    public bool RegisterTable(DBRecordDescription description, int nSlot, bool bMultiThreaded, bool bDescribe)
    {
        DBTable? table = null;
        try
        {
            if (_tables.Length == 0 || nSlot < 0 || nSlot >= _tables.Length || _tables[nSlot] != null)
            {
                ServerCommonDiagnostics.AssertFail("CTableKeeper::RegisterTable slot " + nSlot);
                return false;
            }
            if (Session == null && !DescribeFromDeclaration)
                return false;

            table = new DBTable();
            bool bOpen;
            if (Session == null)
                bOpen = !bDescribe ? table.Open(description, null, bMultiThreaded) : table.OpenDescribed(description, Declared(description));
            else
                bOpen = table.Open(description, bDescribe ? Session : null, bMultiThreaded);
            if (!bOpen)
            {
                ServerCommonDiagnostics.MessageBox("DBTable Registering Failed: " + description.TableName);
                return false;
            }
            _tables[nSlot] = table;
            return true;
        }
        catch (Exception)
        {
            ServerCommonDiagnostics.MessageBox("DBTable Registering Failed: " + description.TableName +
                                               " (exception catched... maybe code's table define differ with DB's one)");
        }
        return false;
    }

    private static IEnumerable<DBDescribedColumn> Declared(DBRecordDescription description)
    {
        for (int i = 0; i < description.Columns.Count; ++i)
        {
            DBColumnDef def = description.Columns[i];
            yield return DBDescribedColumn.Of(def.Name, def.Type, i + 1, def.Size);
        }
    }

    /// <summary>
    /// CTableKeeper::LoadAllTables (0x61ac50): one entry per registered slot (null for an empty
    /// slot), filled with SelectAll on connection 0. The first table that cannot be read shows
    /// "DBTable Loading Failed: &lt;table&gt;" (or "...(exception catched)") and fails; the entries
    /// made so far stay in <paramref name="entries"/>.
    /// </summary>
    public bool LoadAllTables(List<RefTableEntry?> entries)
    {
        entries.Clear();
        for (int i = 0; i < _tables.Length; ++i)
            entries.Add(null);
        for (int i = 0; i < _tables.Length; ++i)
        {
            if (_tables[i] is not { } table)
                continue;
            try
            {
                RefTableEntry entry = new(table);
                entries[i] = entry;
                if (table.SelectAll(0, entry.Rows) == 0)
                {
                    ServerCommonDiagnostics.MessageBox("DBTable Loading Failed: " + table.Name);
                    return false;
                }
            }
            catch (Exception)
            {
                ServerCommonDiagnostics.MessageBox("DBTable Loading Failed: " + table.Name + "(exception catched)");
                return false;
            }
        }
        return true;
    }

    /// <summary>CTableKeeper::DeleteAllTables (0x61a8c0): closes every table and empties the slots.</summary>
    public void DeleteAllTables()
    {
        foreach (DBTable? table in _tables)
            table?.Close();
        _tables = [];
    }

    /// <summary>
    /// CDBConnPool_GetConnAt (0x4013d0) / CDBManager_GetSessionByIndex (0x46fd00): the table of a
    /// slot; asserts and returns null when the slot vector is shorter. A registered-but-empty slot is null.
    /// </summary>
    public DBTable? GetTable(int nSlot)
    {
        DBTable?[] tables = _tables;
        if (tables.Length != 0 && nSlot >= 0 && nSlot < tables.Length)
            return tables[nSlot];
        ServerCommonDiagnostics.AssertFail("CTableKeeper::GetTable " + nSlot);
        return null;
    }

    /// <summary><see cref="GetTable"/> without the assert: null when no table was registered (a server without its database, tests).</summary>
    public DBTable? FindTable(int nSlot)
    {
        DBTable?[] tables = _tables;
        return nSlot >= 0 && nSlot < tables.Length ? tables[nSlot] : null;
    }
}
