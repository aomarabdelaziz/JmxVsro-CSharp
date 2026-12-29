using JmxVsro.BSNet;

namespace JmxVsro.BSLib.DB;

// Query object of the server code (CDBQuery).
//
// Result rows are read column by column with SQLGetData as raw data (SQL_C_BINARY; timestamps
// as SQL_C_TIMESTAMP) and packed one after the other into a row of RowSize bytes: fixed-size
// values take their natural size, CHAR / VARCHAR / LONGVARCHAR the column size (trailing blanks
// cleared to 0), WCHAR types twice the column size, NULL values are zero-filled. Read the rows
// with DBRowReader.
//
// Without a trigger row n goes to Buffer[BufferOffset + n * RowSize], up to BufferSize bytes.
// With a trigger every row goes to Buffer[BufferOffset], and the trigger is called twice per row:
// before it with RowFetched false (may replace Buffer / BufferOffset) and after it with
// RowFetched true (takes the row). The trigger returns false to stop the query.
//
// When the first result set has no row, the following result sets are searched for one with
// columns (procedures that run other statements first).
//
// Execute results:
//     0   rows were read (all of them, or until SQLFetch ended)
//     1   no row; the row buffer is full; the trigger returned false; no further result set
//    -1   no connection SessionIndex in Session ("cannot occupy db session : %s"), or no
//         statement handle ("failed : SQLAllocHandle : %s")
//    -2   SQLExecDirect failed ("execute query error : %s"), SQLMoreResults or
//         SQLNumResultCols failed, or the result has no columns
//    -3   SQLGetData failed
//    -4   a row needs more than RowSize bytes
//    -5   SQLDescribeCol failed
// The lines are logged with LogPrintf(0x2000000) (DBLayer.LogPrintf); statement errors also go
// through Database.HandleSQLError.
public sealed class DBQuery
{
    public const int MaxQueryLength = 0x2800;

    public DBSessionMgr? Session;
    public byte[] Buffer = [];
    public int BufferOffset;
    public int BufferSize;
    public int RowSize;
    public Func<DBQuery, bool>? Trigger;
    public string Query = string.Empty;
    public bool RowFetched;
    public uint Param;
    public object? UserData;
    public int SessionIndex;

    public DBQuery()
    {
    }

    // Query with a row buffer of nRows rows of nRowSize bytes.
    public DBQuery(DBSessionMgr? session, int nSession, int nRowSize, int nRows = 1)
    {
        Session = session;
        SessionIndex = nSession;
        RowSize = nRowSize;
        BufferSize = nRowSize * nRows;
        Buffer = new byte[BufferSize];
    }

    // Reader of row n of the buffer (no trigger).
    public DBRowReader Row(int n = 0) => new(Buffer, BufferOffset + n * RowSize, RowSize);

    public int Execute() => ExecuteInternal(false);

    // For one SELECT only. An empty result returns 1, a failed fetch returns -2.
    public int ExecuteSingleSelect() => ExecuteInternal(true);

    // Sets the query (cut to 0x27FF bytes) and executes it.
    public int ExecuteFormat(string query)
    {
        if (Ansi.Encoding.GetByteCount(query) > MaxQueryLength - 1)
        {
            byte[] bytes = Ansi.Encoding.GetBytes(query);
            query = Ansi.Encoding.GetString(bytes, 0, MaxQueryLength - 1);
        }
        Query = query;
        return Execute();
    }

    // Not in the original: an error of this query is logged without its text ("[Unknown query]", as
    // the 2008 library logged every error). For queries that carry a password.
    public bool HideQueryText { get; init; }

    // The query text HandleSQLError logs.
    private string? ErrorText => HideQueryText ? null : Query;

    public static int SqlTypeToByteSize(int nSqlType) => nSqlType switch
    {
        Odbc.SQL_INTEGER or Odbc.SQL_REAL => 4,
        Odbc.SQL_SMALLINT => 2,
        Odbc.SQL_FLOAT or Odbc.SQL_DOUBLE or Odbc.SQL_BIGINT => 8,
        Odbc.SQL_TYPE_DATE or Odbc.SQL_TYPE_TIME => 6,
        Odbc.SQL_TYPE_TIMESTAMP => 16,
        Odbc.SQL_TINYINT => 1,
        _ => 0,
    };

    // Clears trailing blanks of the first nLen bytes to 0; the first byte is never touched.
    private static void TrimRightSpaces(Span<byte> field, int nLen)
    {
        int i = nLen - 1;
        while (i > 0 && field[i] == (byte)' ')
        {
            field[i] = 0;
            --i;
        }
    }

    private static bool IsWideCharType(short nType) =>
        nType == Odbc.SQL_WCHAR || nType == Odbc.SQL_WVARCHAR || nType == Odbc.SQL_WLONGVARCHAR;

    private static bool IsCharType(short nType) =>
        nType == Odbc.SQL_CHAR || nType == Odbc.SQL_VARCHAR || nType == Odbc.SQL_LONGVARCHAR;

    private unsafe int ExecuteInternal(bool bSingleSelect)
    {
        using DBConnectionLock connLock = Database.LockConnection(Session, SessionIndex);
        nint dbc = DBSessionMgr.GetConnection(Session, SessionIndex);
        if (dbc == 0)
        {
            DBLayer.LogPrintf(0x2000000, $"cannot occupy db session : {Query}");
            return -1;
        }
        if (!Odbc.Succeeded(Odbc.SQLAllocHandle(Odbc.SQL_HANDLE_STMT, dbc, out nint stmt)))
        {
            DBLayer.LogPrintf(0x2000000, $"failed : SQLAllocHandle : {Query}");
            return -1;
        }
        try
        {
            return Run(stmt, bSingleSelect);
        }
        finally
        {
            Database.FreeStmt(stmt);
        }
    }

    private unsafe int Run(nint stmt, bool bSingleSelect)
    {
        short nRet = Database.ExecText(stmt, Query);
        short nLastRet = nRet;
        if (!Odbc.Succeeded(nRet) && nRet != Odbc.SQL_NO_DATA)
        {
            DBLayer.LogPrintf(0x2000000, $"execute query error : {Query}");
            Database.HandleSQLError(nRet, stmt, ErrorText);
            return -2;
        }

        short nColumns = 0;
        nRet = Odbc.SQLFetch(stmt);
        nLastRet = nRet;
        if (!Odbc.Succeeded(nRet))
        {
            if (bSingleSelect)
            {
                if (nRet != Odbc.SQL_NO_DATA)
                    Database.HandleSQLError(nRet, stmt, ErrorText);
                return nRet == Odbc.SQL_NO_DATA ? 1 : -2;
            }
            // no row: look for a later result set with columns
            for (;;)
            {
                nRet = Odbc.SQLMoreResults(stmt);
                nLastRet = nRet;
                if (!Odbc.Succeeded(nRet))
                {
                    if (nRet != Odbc.SQL_NO_DATA)
                    {
                        Database.HandleSQLError(nRet, stmt, ErrorText);
                        return -2;
                    }
                    return 1;
                }
                nRet = Odbc.SQLNumResultCols(stmt, out nColumns);
                nLastRet = nRet;
                if (nColumns != 0)
                    break;
            }
            if (!Odbc.Succeeded(nRet))
                return 1;
            nRet = Odbc.SQLFetch(stmt);
            nLastRet = nRet;
            if (!Odbc.Succeeded(nRet))
            {
                Database.HandleSQLError(nRet, stmt, ErrorText);
                return 1;
            }
        }

        nRet = Odbc.SQLNumResultCols(stmt, out nColumns);
        nLastRet = nRet;
        if (!Odbc.Succeeded(nRet) || nColumns == 0)
        {
            Database.HandleSQLError(nRet, stmt, ErrorText);
            return -2;
        }

        int nRow = 0;
        for (;;)
        {
            int nOffset;
            if (Trigger != null)
            {
                RowFetched = false;
                if (!Trigger(this))
                {
                    Database.HandleSQLError(nLastRet, stmt, ErrorText);
                    return 1;
                }
                nOffset = BufferOffset;
            }
            else
            {
                if (RowSize <= 0 || nRow >= BufferSize / RowSize)
                {
                    Database.HandleSQLError(nLastRet, stmt, ErrorText);
                    return 1;
                }
                nOffset = BufferOffset + nRow * RowSize;
            }

            // The row must lie in the buffer.
            if (nOffset < 0 || nOffset + RowSize > Buffer.Length)
                throw new InvalidOperationException("DBQuery row outside of the buffer");

            int nUsed = 0;
            fixed (byte* pBuffer = Buffer)
            {
                byte* p = pBuffer + nOffset;
                for (int nColumn = 1; nColumn <= nColumns; ++nColumn)
                {
                    nRet = Odbc.SQLDescribeCol(stmt, (ushort)nColumn, null, 0, null, out short nDataType,
                                               out nuint nColumnSize, null, out short nNullable);
                    nLastRet = nRet;
                    if (!Odbc.Succeeded(nRet))
                    {
                        Database.HandleSQLError(nRet, stmt, ErrorText);
                        return -5;
                    }
                    nRet = Odbc.SQLGetData(stmt, (ushort)nColumn,
                                           nDataType != Odbc.SQL_TYPE_TIMESTAMP ? Odbc.SQL_C_BINARY : Odbc.SQL_TIMESTAMP,
                                           p, RowSize - nUsed, out nint nIndicator);
                    nLastRet = nRet;
                    if (!Odbc.Succeeded(nRet))
                    {
                        Database.HandleSQLError(nRet, stmt, ErrorText);
                        return -3;
                    }

                    int nColSize = (int)nColumnSize;
                    if (nIndicator == Odbc.SQL_NULL_DATA && nNullable == Odbc.SQL_NULLABLE)
                    {
                        int nSize = SqlTypeToByteSize(nDataType);
                        nIndicator = nSize;
                        if (IsWideCharType(nDataType))
                        {
                            *(ushort*)p = 0;
                            nIndicator = 2 * nColSize;
                        }
                        else if (IsCharType(nDataType))
                        {
                            *p = 0;
                            nIndicator = nColSize;
                        }
                        else
                        {
                            new Span<byte>(p, Math.Min(nSize, RowSize - nUsed)).Clear();
                        }
                    }
                    else if (IsWideCharType(nDataType))
                    {
                        nIndicator = 2 * nColSize;
                    }
                    else if (IsCharType(nDataType))
                    {
                        // At most the bytes written: a truncated value reports its full length
                        // (or SQL_NO_TOTAL).
                        long nWritten = nIndicator;
                        if (nWritten < 0 || nWritten > RowSize - nUsed - 1)
                            nWritten = RowSize - nUsed - 1;
                        if (nWritten > 0)
                            TrimRightSpaces(new Span<byte>(p, (int)nWritten), (int)nWritten);
                        nIndicator = nColSize;
                    }
                    nUsed += (int)nIndicator;
                    p += nIndicator;
                    if (nColumn + 1 <= nColumns && nUsed > RowSize - 1)
                    {
                        Database.HandleSQLError(nLastRet, stmt, ErrorText);
                        return -4;
                    }
                }
            }

            ++nRow;
            if (Trigger != null)
            {
                RowFetched = true;
                if (!Trigger(this))
                {
                    Database.HandleSQLError(nLastRet, stmt, ErrorText);
                    return 1;
                }
            }
            nRet = Odbc.SQLFetch(stmt);
            if (!Odbc.Succeeded(nRet))
            {
                if (bSingleSelect && nRet != Odbc.SQL_NO_DATA)
                {
                    Database.HandleSQLError(nRet, stmt, ErrorText);
                    return -2;
                }
                return 0;
            }
        }
    }
}

// SQL_TIMESTAMP_STRUCT of a row (16 bytes).
public readonly record struct DBTimestamp(short Year, ushort Month, ushort Day, ushort Hour, ushort Minute,
                                          ushort Second, uint Fraction)
{
    public const int Size = 16;

    public DateTime ToDateTime() =>
        Year <= 0 || Month == 0 || Day == 0
            ? DateTime.MinValue
            : new DateTime(Year, Month, Day, Hour, Minute, Second).AddTicks(Fraction / 100);

    public static DBTimestamp FromDateTime(DateTime t) =>
        new((short)t.Year, (ushort)t.Month, (ushort)t.Day, (ushort)t.Hour, (ushort)t.Minute, (ushort)t.Second,
            (uint)(t.Ticks % TimeSpan.TicksPerSecond * 100));
}

// Sequential reader of a packed DBQuery row: the columns in the order of the SELECT, each with
// the size its type takes in the row.
public ref struct DBRowReader
{
    private readonly ReadOnlySpan<byte> _row;

    public int Position { get; private set; }

    public DBRowReader(byte[] buffer, int nOffset, int nRowSize)
    {
        _row = buffer.AsSpan(nOffset, nRowSize);
        Position = 0;
    }

    public DBRowReader(ReadOnlySpan<byte> row)
    {
        _row = row;
        Position = 0;
    }

    private ReadOnlySpan<byte> Take(int n)
    {
        ReadOnlySpan<byte> s = _row.Slice(Position, n);
        Position += n;
        return s;
    }

    public byte ReadByte() => Take(1)[0];
    public short ReadInt16() => BitConverter.ToInt16(Take(2));
    public ushort ReadUInt16() => BitConverter.ToUInt16(Take(2));
    public int ReadInt32() => BitConverter.ToInt32(Take(4));
    public uint ReadUInt32() => BitConverter.ToUInt32(Take(4));
    public long ReadInt64() => BitConverter.ToInt64(Take(8));
    public float ReadSingle() => BitConverter.ToSingle(Take(4));
    public double ReadDouble() => BitConverter.ToDouble(Take(8));

    // CHAR / VARCHAR column of nColumnSize bytes (the column size, not the length of the value).
    public string ReadString(int nColumnSize) => Ansi.GetFixedString(Take(nColumnSize));

    // NCHAR / NVARCHAR column: twice the column size.
    public string ReadWideString(int nColumnSize)
    {
        ReadOnlySpan<char> chars = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(Take(2 * nColumnSize));
        int n = chars.IndexOf('\0');
        return new string(n < 0 ? chars : chars[..n]);
    }

    public DBTimestamp ReadTimestamp()
    {
        ReadOnlySpan<byte> s = Take(DBTimestamp.Size);
        return new DBTimestamp(BitConverter.ToInt16(s), BitConverter.ToUInt16(s[2..]), BitConverter.ToUInt16(s[4..]),
                               BitConverter.ToUInt16(s[6..]), BitConverter.ToUInt16(s[8..]), BitConverter.ToUInt16(s[10..]),
                               BitConverter.ToUInt32(s[12..]));
    }

    public void Skip(int n) => Position += n;
}
