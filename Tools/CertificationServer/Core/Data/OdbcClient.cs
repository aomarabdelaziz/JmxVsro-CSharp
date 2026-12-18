using System.Runtime.InteropServices;
using System.Text;

namespace OpenVSRO.Certification.Data;

public sealed class OdbcException(string message) : Exception(message);

public sealed class ResultSet
{
    public string[] Columns { get; init; } = [];
    public List<string?[]> Rows { get; } = [];
}

// A minimal ODBC 3 client over odbc32.dll (Unicode entry points): one connection, text queries
// with optional parameters (int, long, string), every column read as text. Calls are serialized.
public sealed unsafe partial class OdbcClient : IDisposable
{
    private const string Lib = "odbc32.dll";

    private const short SQL_SUCCESS = 0;
    private const short SQL_SUCCESS_WITH_INFO = 1;
    private const short SQL_NO_DATA = 100;
    private const short SQL_HANDLE_ENV = 1;
    private const short SQL_HANDLE_DBC = 2;
    private const short SQL_HANDLE_STMT = 3;
    private const int SQL_ATTR_ODBC_VERSION = 200;
    private const int SQL_ATTR_LOGIN_TIMEOUT = 103;
    private const int SQL_OV_ODBC3 = 3;
    private const int SQL_IS_INTEGER = -6;
    private const int SQL_IS_UINTEGER = -5;
    private const int SQL_NTS = -3;
    private const ushort SQL_DRIVER_NOPROMPT = 0;
    private const nint SQL_NULL_DATA = -1;
    private const nint SQL_NO_TOTAL = -4;
    private const short SQL_PARAM_INPUT = 1;
    private const short SQL_C_WCHAR = -8;
    private const short SQL_C_SLONG = -16;
    private const short SQL_C_SBIGINT = -25;
    private const short SQL_INTEGER = 4;
    private const short SQL_BIGINT = -5;
    private const short SQL_WVARCHAR = -9;

    private static readonly object s_envSync = new();
    private static nint s_env;

    private readonly object _sync = new();
    private nint _dbc;

    private OdbcClient(nint dbc) => _dbc = dbc;

    public bool IsOpen => _dbc != 0;

    // Opens a connection with an ODBC connection string (Driver={...};Server=...). Blocks for up to
    // the login timeout.
    public static OdbcClient Open(string connectionString, int loginTimeoutSeconds = 15)
    {
        nint env = Environment();
        Check(SQLAllocHandle(SQL_HANDLE_DBC, env, out nint dbc), SQL_HANDLE_ENV, env, "SQLAllocHandle(DBC)");
        SQLSetConnectAttrW(dbc, SQL_ATTR_LOGIN_TIMEOUT, loginTimeoutSeconds, SQL_IS_UINTEGER);
        short ret;
        fixed (char* pIn = connectionString + "\0")
        {
            char* outBuf = stackalloc char[1024];
            ret = SQLDriverConnectW(dbc, 0, pIn, SQL_NTS, outBuf, 1024, out _, SQL_DRIVER_NOPROMPT);
        }
        if (!Succeeded(ret))
        {
            string error = Diagnostics(SQL_HANDLE_DBC, dbc);
            SQLFreeHandle(SQL_HANDLE_DBC, dbc);
            throw new OdbcException(error.Length > 0 ? error : $"SQLDriverConnect failed ({ret})");
        }
        return new OdbcClient(dbc);
    }

    private static nint Environment()
    {
        lock (s_envSync)
        {
            if (s_env != 0)
                return s_env;
            try
            {
                if (!Succeeded(SQLAllocHandle(SQL_HANDLE_ENV, 0, out nint env)))
                    throw new OdbcException("cannot allocate the ODBC environment");
                SQLSetEnvAttr(env, SQL_ATTR_ODBC_VERSION, SQL_OV_ODBC3, SQL_IS_INTEGER);
                s_env = env;
                return env;
            }
            catch (DllNotFoundException)
            {
                throw new OdbcException("odbc32.dll not found (no ODBC driver manager)");
            }
        }
    }

    // Every result set of the statement batch.
    public List<ResultSet> Query(string sql, params object[] args)
    {
        lock (_sync)
        {
            return Run(sql, args, stmt =>
            {
                List<ResultSet> sets = [];
                short ret;
                do
                {
                    SQLNumResultCols(stmt, out short cols);
                    if (cols > 0)
                        sets.Add(ReadSet(stmt, cols));
                    ret = SQLMoreResults(stmt);
                    if (!Succeeded(ret) && ret != SQL_NO_DATA)
                        Check(ret, SQL_HANDLE_STMT, stmt, "SQLMoreResults");
                }
                while (ret != SQL_NO_DATA);
                return sets;
            });
        }
    }

    // Rows changed by the last statement of the batch (SQLRowCount).
    public long Execute(string sql, params object[] args)
    {
        lock (_sync)
        {
            return Run(sql, args, stmt =>
            {
                SQLRowCount(stmt, out nint count);
                short ret;
                while ((ret = SQLMoreResults(stmt)) != SQL_NO_DATA)
                {
                    Check(ret, SQL_HANDLE_STMT, stmt, "SQLMoreResults");
                    SQLRowCount(stmt, out count);
                }
                return (long)count;
            });
        }
    }

    private T Run<T>(string sql, object[] args, Func<nint, T> read)
    {
        if (_dbc == 0)
            throw new OdbcException("connection closed");
        Check(SQLAllocHandle(SQL_HANDLE_STMT, _dbc, out nint stmt), SQL_HANDLE_DBC, _dbc, "SQLAllocHandle(STMT)");
        List<nint> memory = [];
        try
        {
            for (int i = 0; i < args.Length; ++i)
                Bind(stmt, (ushort)(i + 1), args[i], memory);
            short ret;
            fixed (char* pSql = sql)
                ret = SQLExecDirectW(stmt, pSql, sql.Length);
            if (ret != SQL_NO_DATA)
                Check(ret, SQL_HANDLE_STMT, stmt, "SQLExecDirect");
            return read(stmt);
        }
        finally
        {
            SQLFreeHandle(SQL_HANDLE_STMT, stmt);
            foreach (nint p in memory)
                NativeMemory.Free((void*)p);
        }
    }

    // The value and its length indicator live in native memory until the statement is freed.
    private static void Bind(nint stmt, ushort n, object arg, List<nint> memory)
    {
        nint* ind = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        memory.Add((nint)ind);
        short ret;
        switch (arg)
        {
            case int v:
            {
                int* p = (int*)NativeMemory.Alloc(4);
                memory.Add((nint)p);
                *p = v;
                ret = SQLBindParameter(stmt, n, SQL_PARAM_INPUT, SQL_C_SLONG, SQL_INTEGER, 0, 0, p, 0, ind);
                break;
            }
            case long v:
            {
                long* p = (long*)NativeMemory.Alloc(8);
                memory.Add((nint)p);
                *p = v;
                ret = SQLBindParameter(stmt, n, SQL_PARAM_INPUT, SQL_C_SBIGINT, SQL_BIGINT, 0, 0, p, 0, ind);
                break;
            }
            case string s:
            {
                int bytes = (s.Length + 1) * 2;
                char* p = (char*)NativeMemory.Alloc((nuint)bytes);
                memory.Add((nint)p);
                s.AsSpan().CopyTo(new Span<char>(p, s.Length));
                p[s.Length] = '\0';
                *ind = s.Length * 2;
                ret = SQLBindParameter(stmt, n, SQL_PARAM_INPUT, SQL_C_WCHAR, SQL_WVARCHAR,
                    (nuint)Math.Max(1, s.Length), 0, p, bytes, ind);
                break;
            }
            default:
                throw new ArgumentException($"parameter {n}: type {arg.GetType().Name} not supported");
        }
        Check(ret, SQL_HANDLE_STMT, stmt, "SQLBindParameter");
    }

    private static ResultSet ReadSet(nint stmt, short cols)
    {
        string[] names = new string[cols];
        char* name = stackalloc char[256];
        for (ushort c = 1; c <= cols; ++c)
        {
            short len = 0;
            SQLDescribeColW(stmt, c, name, 256, &len, out _, out _, null, out _);
            names[c - 1] = new string(name, 0, Math.Clamp((int)len, 0, 255));
        }
        ResultSet set = new() { Columns = names };
        const int bufChars = 2048;
        char* buf = stackalloc char[bufChars];
        while (true)
        {
            short ret = SQLFetch(stmt);
            if (ret == SQL_NO_DATA)
                break;
            Check(ret, SQL_HANDLE_STMT, stmt, "SQLFetch");
            string?[] row = new string?[cols];
            for (ushort c = 1; c <= cols; ++c)
            {
                StringBuilder? sb = null;
                bool isNull = false;
                while (true)
                {
                    short r = SQLGetData(stmt, c, SQL_C_WCHAR, buf, bufChars * 2, out nint ind);
                    if (r == SQL_NO_DATA)
                        break;
                    Check(r, SQL_HANDLE_STMT, stmt, "SQLGetData");
                    if (ind == SQL_NULL_DATA)
                    {
                        isNull = true;
                        break;
                    }
                    sb ??= new StringBuilder();
                    bool truncated = r == SQL_SUCCESS_WITH_INFO && (ind == SQL_NO_TOTAL || ind >= bufChars * 2);
                    int chars = truncated ? bufChars - 1 : (int)Math.Min(ind / 2, bufChars - 1);
                    sb.Append(buf, chars);
                    if (!truncated)
                        break;
                }
                row[c - 1] = isNull ? null : sb?.ToString() ?? "";
            }
            set.Rows.Add(row);
        }
        return set;
    }

    private static bool Succeeded(short ret) => ret is SQL_SUCCESS or SQL_SUCCESS_WITH_INFO;

    private static void Check(short ret, short type, nint handle, string what)
    {
        if (Succeeded(ret))
            return;
        string error = Diagnostics(type, handle);
        throw new OdbcException(error.Length > 0 ? error : $"{what} failed ({ret})");
    }

    // The diagnostic records of a handle as "[state] message" lines.
    private static string Diagnostics(short type, nint handle)
    {
        StringBuilder sb = new();
        char* state = stackalloc char[6];
        char* msg = stackalloc char[1024];
        for (short rec = 1; rec <= 8; ++rec)
        {
            if (!Succeeded(SQLGetDiagRecW(type, handle, rec, state, out _, msg, 1024, out short len)))
                break;
            if (sb.Length > 0)
                sb.Append(' ');
            sb.Append('[').Append(new string(state, 0, 5)).Append("] ").Append(new string(msg, 0, Math.Clamp((int)len, 0, 1023)));
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_dbc == 0)
                return;
            SQLDisconnect(_dbc);
            SQLFreeHandle(SQL_HANDLE_DBC, _dbc);
            _dbc = 0;
        }
    }

    [LibraryImport(Lib)]
    private static partial short SQLAllocHandle(short handleType, nint inputHandle, out nint outputHandle);

    [LibraryImport(Lib)]
    private static partial short SQLFreeHandle(short handleType, nint handle);

    [LibraryImport(Lib)]
    private static partial short SQLSetEnvAttr(nint env, int attribute, nint value, int stringLength);

    [LibraryImport(Lib)]
    private static partial short SQLSetConnectAttrW(nint dbc, int attribute, nint value, int stringLength);

    [LibraryImport(Lib)]
    private static partial short SQLDriverConnectW(nint dbc, nint hwnd, char* inConnection, short cbIn,
                                                   char* outConnection, short cbOutMax, out short cbOut,
                                                   ushort driverCompletion);

    [LibraryImport(Lib)]
    private static partial short SQLDisconnect(nint dbc);

    [LibraryImport(Lib)]
    private static partial short SQLExecDirectW(nint stmt, char* text, int textLength);

    [LibraryImport(Lib)]
    private static partial short SQLFetch(nint stmt);

    [LibraryImport(Lib)]
    private static partial short SQLMoreResults(nint stmt);

    [LibraryImport(Lib)]
    private static partial short SQLNumResultCols(nint stmt, out short columnCount);

    [LibraryImport(Lib)]
    private static partial short SQLRowCount(nint stmt, out nint rowCount);

    [LibraryImport(Lib)]
    private static partial short SQLDescribeColW(nint stmt, ushort column, char* name, short bufferLength,
                                                 short* nameLength, out short dataType, out nuint columnSize,
                                                 short* decimalDigits, out short nullable);

    [LibraryImport(Lib)]
    private static partial short SQLGetData(nint stmt, ushort column, short targetType, void* target,
                                            nint bufferLength, out nint strLenOrInd);

    [LibraryImport(Lib)]
    private static partial short SQLBindParameter(nint stmt, ushort parameter, short ioType, short valueType,
                                                  short parameterType, nuint columnSize, short decimalDigits,
                                                  void* parameterValue, nint bufferLength, nint* strLenOrInd);

    [LibraryImport(Lib)]
    private static partial short SQLGetDiagRecW(short handleType, nint handle, short record, char* state,
                                                out int nativeError, char* message, short bufferLength,
                                                out short textLength);
}
