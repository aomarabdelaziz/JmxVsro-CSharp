using System.Runtime.InteropServices;
using JmxVsro.BSNet;

namespace JmxVsro.BSLib.DB;

/// <summary>
/// A table binding (CDBTable): a record description, its completed <see cref="DBTableInfo"/>, the
/// session pool and the record factory. <see cref="Open"/> describes the columns with SQLColumns
/// when a session is given; the Select functions read rows into new records of the description.
/// </summary>
/// <remarks>
/// Rows are read with SQLFetch / SQLGetData column by column (the original binds a row-wise
/// buffer of 8 KB): result column n of the SELECT * goes to the declared column of ordinal n when
/// every table column is declared (FetchBoundByOrdinal), otherwise result column n is the n-th
/// declared column in group order (FetchBoundSequential). The values reach the record through
/// <see cref="DBRecord.SetField"/> in group order. A string is fetched into a buffer of its
/// BUFFER_LENGTH, its last byte cleared and the blanks before it trimmed (CDBRecord::TrimTrailingSpaces);
/// a CDBRecStream record (<see cref="DBRecordDescription.StreamStrings"/>) also cuts it to the
/// column size - 4 bytes. NULL gives 0 / "". Creating and freeing records is thread-safe; a select
/// runs on the caller's connection index.
/// </remarks>
public sealed class DBTable
{
    private long _created;
    private long _freed;

    /// <summary>m_pSession: the pool (null when the table was opened without a session).</summary>
    public DBSessionMgr? Session { get; private set; }

    /// <summary>m_pInfo: the description of the table (null until opened).</summary>
    public DBTableInfo Info { get; private set; } = null!;

    /// <summary>The record pool of the original was the multi-threaded one (bMT); informational here.</summary>
    public bool MultiThreaded { get; private set; }

    /// <summary>The table name.</summary>
    public string Name => Info?.Table ?? string.Empty;

    /// <summary>
    /// CDBTable::Open (0x476f50): binds a new description built from <paramref name="description"/>
    /// and, with a session, describes the columns (<see cref="DescribeColumns"/>'s result); true
    /// without a session (no SQL templates then).
    /// </summary>
    public bool Open(DBRecordDescription description, DBSessionMgr? session, bool bMultiThreaded = true)
    {
        Session = session;
        Info = new DBTableInfo(description);
        MultiThreaded = bMultiThreaded;
        return session == null || DescribeColumns();
    }

    /// <summary>
    /// Opens the table without a database and describes it from the given SQLColumns rows (tests
    /// and tools; <see cref="DBDescribedColumn.Of"/> builds them).
    /// </summary>
    public bool OpenDescribed(DBRecordDescription description, IEnumerable<DBDescribedColumn> described)
    {
        Session = null;
        Info = new DBTableInfo(description);
        return Info.ApplyDescription(described);
    }

    /// <summary>CDBTable_ReleaseBinding (0x476f20).</summary>
    public void Close() => Session = null;

    /// <summary>
    /// CDBTable::DescribeColumns (0x478e40): SQLColumns on the table name (connection 0), then
    /// <see cref="DBTableInfo.ApplyDescription"/>. False when the table has no column or a column
    /// type is not supported.
    /// </summary>
    public unsafe bool DescribeColumns()
    {
        List<DBDescribedColumn> rows = [];
        using DBConnectionLock connLock = Database.LockConnection(Session, 0);
        nint stmt = Database.AllocStmt(Session, 0);
        if (stmt == 0)
            return false;
        try
        {
            byte[] table = Ansi.Encoding.GetBytes(Info.Table + "\0");
            short nRet;
            fixed (byte* pTable = table)
                nRet = Odbc.SQLColumns(stmt, null, 0, null, 0, pTable, (short)Odbc.SQL_NTS, null, 0);
            if (!Odbc.Succeeded(nRet))
                return false;
            // The bound values of the original keep the previous row's value for a NULL.
            string name = string.Empty;
            string typeName = string.Empty;
            short nType = 0;
            int nBufferLength = 0;
            short nNullable = 0;
            int nOrdinal = 0;
            byte* text = stackalloc byte[129];
            while (Odbc.Succeeded(Odbc.SQLFetch(stmt)))
            {
                if (GetText(stmt, 4, text) is { } n)
                    name = n;
                Odbc.SQLGetData(stmt, 5, Odbc.SQL_C_SSHORT, &nType, 2, out nint cb);
                if (GetText(stmt, 6, text) is { } t)
                    typeName = t;
                int nValue = 0;
                if (Odbc.Succeeded(Odbc.SQLGetData(stmt, 8, Odbc.SQL_C_SLONG, &nValue, 4, out cb)) && cb != Odbc.SQL_NULL_DATA)
                    nBufferLength = nValue;
                short sValue = 0;
                if (Odbc.Succeeded(Odbc.SQLGetData(stmt, 11, Odbc.SQL_C_SSHORT, &sValue, 2, out cb)) && cb != Odbc.SQL_NULL_DATA)
                    nNullable = sValue;
                if (Odbc.Succeeded(Odbc.SQLGetData(stmt, 17, Odbc.SQL_C_SLONG, &nValue, 4, out cb)) && cb != Odbc.SQL_NULL_DATA)
                    nOrdinal = nValue;
                if (name.Length == 0)
                    break;
                rows.Add(new DBDescribedColumn(name, nType, typeName, nBufferLength, nNullable != 0, nOrdinal));
            }
        }
        finally
        {
            Database.FreeStmt(stmt);
        }
        return Info.ApplyDescription(rows);
    }

    private static unsafe string? GetText(nint stmt, ushort nColumn, byte* buffer)
    {
        new Span<byte>(buffer, 129).Clear();
        if (!Odbc.Succeeded(Odbc.SQLGetData(stmt, nColumn, Odbc.SQL_C_CHAR, buffer, 129, out nint cb)) || cb == Odbc.SQL_NULL_DATA)
            return null;
        return Ansi.GetFixedString(new ReadOnlySpan<byte>(buffer, 129));
    }

    // -- records ------------------------------------------------------------------------------

    /// <summary>
    /// CreateBoundHelper (0x477c70): a new record of the description with the cells of the
    /// described columns, InitData called and this table as owner.
    /// </summary>
    public DBRecord CreateRecord()
    {
        DBRecord record = Info.Description.Create();
        record.EnsureCells(Info.Cells.Count);
        record.InitData();
        record.Owner = this;
        Interlocked.Increment(ref _created);
        return record;
    }

    /// <summary>A new record of the description as its record class.</summary>
    public T CreateRecord<T>() where T : DBRecord => (T)CreateRecord();

    /// <summary>
    /// CDBObject_DetachFromOwner (0x477ca0): a record of this table loses its owner (the pool of
    /// the original takes it back); a record of another table goes to that one. Null or ownerless
    /// records are ignored.
    /// </summary>
    public void FreeRecord(DBRecord? record)
    {
        if (record?.Owner is not { } owner)
            return;
        if (owner != this)
        {
            owner.FreeRecord(record);
            return;
        }
        record.Owner = null;
        Interlocked.Increment(ref _freed);
    }

    /// <summary>Every record of the list back to this table, the list emptied (CDBObjectList_DetachAndClear 0x40a7e0).</summary>
    public void FreeRecords<T>(ICollection<T> records) where T : DBRecord
    {
        foreach (T record in records)
            FreeRecord(record);
        records.Clear();
    }

    /// <summary>SR_GameServer 0x974290: the records created by the table and those still in use (not freed).</summary>
    public void GetRecordUsage(out uint dwUsed, out uint dwTotal)
    {
        long nCreated = Interlocked.Read(ref _created);
        dwTotal = (uint)nCreated;
        dwUsed = (uint)(nCreated - Interlocked.Read(ref _freed));
    }

    // -- SQL text -------------------------------------------------------------------------------

    /// <summary>The text of <see cref="SelectAll"/>: the select template without its WHERE part.</summary>
    public string BuildSelectAllSql()
    {
        string sql = Info.Select;
        if (Info.KeyWhere.Length != 0)
        {
            int nWhere = sql.IndexOf("WHERE", StringComparison.Ordinal);
            if (nWhere >= 0)
                sql = sql[..nWhere];
        }
        return sql;
    }

    /// <summary>
    /// The text of <see cref="SelectCustom"/>: the condition itself when it contains "select "
    /// (lower-cased), otherwise the select list of the template (NOLOCK for template 1) up to
    /// " FROM", a blank and the condition.
    /// </summary>
    public string BuildSelectCustomSql(string condition, int nTemplate)
    {
        if (LowerMbcs(condition).Contains("select ", StringComparison.Ordinal))
            return condition;
        string sql = nTemplate == 1 ? Info.SelectNoLock : Info.Select;
        int nFrom = sql.IndexOf(" FROM", StringComparison.Ordinal);
        if (nFrom >= 0)
            sql = sql[..nFrom];
        return sql + " " + condition;
    }

    /// <summary>The text of <see cref="SelectWhere"/>: the template without its WHERE part, a blank and the clause; null for "".</summary>
    public string? BuildSelectWhereSql(string clause, int nTemplate)
    {
        if (clause.Length == 0)
            return null;
        string sql = nTemplate == 1 ? Info.SelectNoLock : Info.Select;
        if (Info.KeyWhere.Length != 0)
        {
            int nWhere = sql.IndexOf("WHERE", StringComparison.Ordinal);
            if (nWhere >= 0)
                sql = sql[..nWhere];
        }
        return sql + " " + clause;
    }

    /// <summary>The text of <see cref="SelectByKey"/>: the template formatted with the keys; null for a wrong key count or a text over 3 KB.</summary>
    public string? BuildSelectByKeySql(int nTemplate, params object?[] keys)
    {
        if (!CheckKeyArgCount(keys.Length))
            return null;
        return SqlFormat.TryFormatStatement(nTemplate == 1 ? Info.SelectNoLock : Info.Select, keys, out string sql) ? sql : null;
    }

    /// <summary>The text of <see cref="CountByKey"/>; null for a wrong key count or a text over 3 KB.</summary>
    public string? BuildCountSql(params object?[] keys)
    {
        if (!CheckKeyArgCount(keys.Length))
            return null;
        return SqlFormat.TryFormatStatement(Info.Count, keys, out string sql) ? sql : null;
    }

    /// <summary>
    /// The text of <see cref="DeleteByKey"/>: "DELETE FROM t WHERE ..."; null without DBTABLE_DELETE,
    /// key group or key clause, for a wrong key count or a text over 3 KB.
    /// </summary>
    public string? BuildDeleteSql(params object?[] keys)
    {
        if ((Info.Flags & DBTableFlags.Delete) == 0 || Info.FindKeyGroup() == null || Info.KeyWhere.Length == 0 ||
            !CheckKeyArgCount(keys.Length))
        {
            return null;
        }
        return SqlFormat.TryFormatStatement(Info.KeyWhere, keys, out string where) ? Info.Delete + " " + where : null;
    }

    /// <summary>CDBTable_ColumnCountEquals (0x476810): the number of key values matches the key group.</summary>
    public bool CheckKeyArgCount(int nArgs)
    {
        DBFieldGroup? key = Info.FindKeyGroup();
        return key == null ? nArgs == 0 : key.Columns.Count == nArgs;
    }

    /// <summary>StringToLowerMbcs: the text with its single-byte letters lower-cased.</summary>
    public static string LowerMbcs(string text)
    {
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int i = 0; i < source.Length; ++i)
            {
                char c = source[i];
                span[i] = c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
            }
        });
    }

    // -- selects ------------------------------------------------------------------------------

    /// <summary>ExecQueryStripWhere (0x477fb0): every row of the table. 1 when all rows were read, 0 otherwise.</summary>
    public int SelectAll<T>(int nConn, ICollection<T> list) where T : DBRecord => Fetch(nConn, BuildSelectAllSql(), list);

    /// <summary>CDBTable::SelectCustom (0x4780f0); see <see cref="BuildSelectCustomSql"/>.</summary>
    public int SelectCustom<T>(string condition, int nConn, ICollection<T> list, int nTemplate) where T : DBRecord =>
        Fetch(nConn, BuildSelectCustomSql(condition, nTemplate), list);

    /// <summary>CDBTable::SelectWhere (0x4782e0); 0 for an empty clause.</summary>
    public int SelectWhere<T>(string clause, int nConn, ICollection<T> list, int nTemplate) where T : DBRecord =>
        BuildSelectWhereSql(clause, nTemplate) is { } sql ? Fetch(nConn, sql, list) : 0;

    /// <summary>CDBTable::SelectByKey (0x478470): the template (NOLOCK for 1) with the key values in key order.</summary>
    public int SelectByKey<T>(int nConn, ICollection<T> list, int nTemplate, params object?[] keys) where T : DBRecord =>
        BuildSelectByKeySql(nTemplate, keys) is { } sql ? Fetch(nConn, sql, list) : 0;

    /// <summary>CDBTable::CountByKey (0x4785a0): the count of rows of the key values, 0 on failure.</summary>
    public unsafe uint CountByKey(int nConn, params object?[] keys)
    {
        if (BuildCountSql(keys) is not { } sql)
            return 0;
        using DBConnectionLock connLock = Database.LockConnection(Session, nConn);
        nint stmt = Database.AllocStmt(Session, nConn);
        if (stmt == 0)
            return 0;
        uint nCount = 0;
        if (Odbc.Succeeded(Database.ExecText(stmt, sql)) && Odbc.Succeeded(Odbc.SQLFetch(stmt)))
        {
            uint nValue = 0;
            if (Odbc.Succeeded(Odbc.SQLGetData(stmt, 1, Odbc.SQL_C_ULONG, &nValue, 4, out nint cb)) && cb != Odbc.SQL_NULL_DATA)
                nCount = nValue;
        }
        Database.FreeStmt(stmt);
        return nCount;
    }

    /// <summary>CDBTable::DeleteByKey (0x4786e0): the delete text executed with <see cref="Database.ExecDirect"/>; 0 when it cannot be built.</summary>
    public int DeleteByKey(int nConn, params object?[] keys) =>
        BuildDeleteSql(keys) is { } sql ? Database.ExecDirect(sql, Session, nConn) : 0;

    /// <summary>
    /// The row fetch of the Select functions (FetchBoundByOrdinal / FetchBoundSequential): the new
    /// records are appended to <paramref name="list"/>. 1 when all rows were read, 0 otherwise
    /// (statement errors are logged with <see cref="Database.HandleSQLError"/>).
    /// </summary>
    public unsafe int Fetch<T>(int nConn, string sql, ICollection<T> list) where T : DBRecord
    {
        DBTableInfo info = Info;
        // BoundRowSize: the row with a four-byte indicator per column must fit the 8 KB buffer.
        if (info.RowSize <= 0 || info.ColumnCount <= 0 || info.RowSize > 0x2000 ||
            info.ColumnCount > (0x2000 - info.RowSize) / 4)
        {
            // Not in the original (which fails without a word): the failure names the table.
            NetEngineLog.Write(0x2000001, $"Fetch: the row of {info.Description.TableName} does not fit (row size {info.RowSize}, columns {info.ColumnCount})");
            return 0;
        }

        // result column -> declared column
        List<DBColumnInfo> ordered = [.. info.ColumnsInGroupOrder()];
        int nResultColumns = 0;
        foreach (DBColumnInfo column in ordered)
            nResultColumns = Math.Max(nResultColumns, info.FetchByOrdinal ? column.Ordinal : ordered.Count);
        DBColumnInfo?[] byResult = new DBColumnInfo?[Math.Max(nResultColumns, 0)];
        for (int i = 0; i < ordered.Count; ++i)
        {
            int nColumn = info.FetchByOrdinal ? ordered[i].Ordinal : i + 1;
            if (nColumn < 1 || nColumn > byResult.Length)
            {
                NetEngineLog.Write(0x2000001, $"Fetch: column {ordered[i].Name} of {info.Description.TableName} has no result column ({nColumn})");
                return 0;
            }
            byResult[nColumn - 1] = ordered[i];
        }

        using DBConnectionLock connLock = Database.LockConnection(Session, nConn);
        nint stmt = Database.AllocStmt(Session, nConn);
        if (stmt == 0)
        {
            NetEngineLog.Write(0x2000001, $"Fetch: no statement on connection {nConn} for {info.Description.TableName}");
            return 0;
        }
        int nResult = 0;
        short nRet;
        DBCell[] values = new DBCell[byResult.Length];
        int nMaxSize = 16;
        foreach (DBColumnInfo column in ordered)
            nMaxSize = Math.Max(nMaxSize, column.Size);
        byte[] buffer = new byte[nMaxSize + 1];
        try
        {
            nRet = Database.ExecText(stmt, sql);
            if (Odbc.Succeeded(nRet))
            {
                for (nRet = Odbc.SQLFetch(stmt); nRet != Odbc.SQL_NO_DATA; nRet = Odbc.SQLFetch(stmt))
                {
                    if (!Odbc.Succeeded(nRet))
                        goto finish;
                    for (int i = 0; i < byResult.Length; ++i)
                    {
                        if (byResult[i] is not { } column)
                            continue;
                        nRet = ReadValue(stmt, (ushort)(i + 1), column, buffer, info.Description.StreamStrings, out values[i]);
                        if (!Odbc.Succeeded(nRet))
                        {
                            if (nRet == Odbc.SQL_NO_DATA)
                                nRet = Odbc.SQL_ERROR;
                            goto finish;
                        }
                    }
                    DBRecord record = CreateRecord();
                    for (int i = 0; i < ordered.Count; ++i)
                    {
                        int nColumn = info.FetchByOrdinal ? ordered[i].Ordinal : i + 1;
                        record.SetField(ordered[i], values[nColumn - 1]);
                    }
                    list.Add((T)record);
                }
                nResult = 1;
            }
        finish:
            if (!Odbc.Succeeded(nRet) && nRet != Odbc.SQL_NO_DATA)
                Database.HandleSQLError(nRet, stmt, sql);
            if (nRet == Odbc.SQL_NO_DATA)
                nResult = 1;
        }
        finally
        {
            Database.FreeStmt(stmt);
        }
        return nResult;
    }

    private static unsafe short ReadValue(nint stmt, ushort nColumn, DBColumnInfo column, byte[] buffer, bool bStream, out DBCell value)
    {
        value = default;
        short nCType = DBColumnTypes.CType(column.Type);
        if (nCType == -1)
            return Odbc.SQL_ERROR;
        nint cb;
        short nRet;
        fixed (byte* p = buffer)
        {
            if (column.Type == DBColumnType.String)
            {
                int nSize = column.Size;
                if (nSize <= 0)
                {
                    value.Text = string.Empty;
                    return Odbc.SQL_SUCCESS;
                }
                new Span<byte>(p, nSize).Clear();
                nRet = Odbc.SQLGetData(stmt, nColumn, Odbc.SQL_C_CHAR, p, nSize, out cb);
                if (!Odbc.Succeeded(nRet))
                    return nRet;
                if (cb == Odbc.SQL_NULL_DATA)
                    new Span<byte>(p, nSize).Clear();
                // CDBRecord::TrimTrailingSpaces (0x402c40)
                p[nSize - 1] = 0;
                for (int i = nSize - 2; i >= 0 && p[i] == (byte)' '; --i)
                    p[i] = 0;
                int nLength = new ReadOnlySpan<byte>(p, nSize).IndexOf((byte)0);
                if (nLength < 0)
                    nLength = nSize;
                // CDBRecStream::SetField (0x61a430): the length is cut to the column size - 4.
                if (bStream && nLength > nSize - 4)
                    nLength = Math.Max(nSize - 4, 0);
                value.Text = Ansi.Encoding.GetString(buffer, 0, nLength);
                return nRet;
            }

            new Span<byte>(p, 16).Clear();
            nRet = Odbc.SQLGetData(stmt, nColumn, nCType, p, 16, out cb);
            if (!Odbc.Succeeded(nRet))
                return nRet;
            if (cb == Odbc.SQL_NULL_DATA)
                new Span<byte>(p, 16).Clear();
            switch (column.Type)
            {
                case DBColumnType.Byte:
                    value.Int = *p;
                    break;
                case DBColumnType.Short:
                    value.Int = *(short*)p;
                    break;
                case DBColumnType.Int:
                    value.Int = *(int*)p;
                    break;
                case DBColumnType.Int64:
                    value.Int = *(long*)p;
                    break;
                case DBColumnType.Float:
                    value.Real = *(float*)p;
                    break;
                case DBColumnType.Timestamp:
                    value.Time = MemoryMarshal.Read<DBTimestamp>(new ReadOnlySpan<byte>(p, 16));
                    break;
            }
            return nRet;
        }
    }
}
