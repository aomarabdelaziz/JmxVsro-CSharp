using System.Runtime.InteropServices;
using JmxVsro.BSNet;

namespace JmxVsro.BSLib.DB;

// BSLib ODBC layer (Database.cpp): one ODBC 3 environment and a default connection string, pools
// of connections (DBSessionMgr) the callers pick by index (each worker thread its own index),
// statement helpers and the common diagnostic logger HandleSQLError. DBQuery is the query object
// of the server code. The table / record binding of the C++ layer is not ported yet (no ported
// module uses it).
public static class DBLayer
{
    // The library version of the module (JMX_FRAMEWORK_2011_01 and later): 4 connections per
    // pool, the "Query Error!!!" line and the query text in the errors of DBQuery. Set before
    // InitEnvironment.
    public static bool Version2011_01 { get; set; }

    // DB_SESSION_COUNT: 4 in the January 2011 library (GlobalManager 0x4c8590), 30 before.
    public static int SessionCount => Version2011_01 ? 4 : 30;

    // LogPrintf of the server (DBQuery's own lines); the framework sets it, NetEngineLog otherwise.
    public static Action<uint, string> LogPrintf { get; set; } = NetEngineLog.Write;
}

// Connection pool (CDBSessionMgr).
public sealed class DBSessionMgr
{
    private nint[]? _dbc;
    // One lock per connection: a statement holds its connection from SQLAllocHandle to its free
    // (see Database.LockConnection). Not in the original, whose workers each use their own index.
    private object[]? _locks;

    public int Count { get; private set; }
    public bool IsOpen => _dbc != null;

    // DBConnPool_OpenConnections: nCount connections opened with SQLDriverConnect (connect, or
    // the default connection string when null or empty). On the first failure all are closed.
    internal unsafe bool Open(string? connect, int nCount)
    {
        string use = string.IsNullOrEmpty(connect) ? Database.DefaultConnect : connect;
        byte[] text = Ansi.Encoding.GetBytes(use + "\0");
        byte* outBuf = stackalloc byte[1024];

        Count = nCount;
        _dbc = new nint[nCount];
        _locks = new object[nCount];
        for (int i = 0; i < nCount; ++i)
            _locks[i] = new object();
        fixed (byte* pText = text)
        {
            for (int i = 0; i < nCount; ++i)
            {
                if (!Odbc.Succeeded(Odbc.SQLAllocHandle(Odbc.SQL_HANDLE_DBC, Database.Environment, out _dbc[i]))
                    || !Odbc.Succeeded(Odbc.SQLDriverConnect(_dbc[i], 0, pText, (short)Odbc.SQL_NTS, outBuf, 1024,
                                                             out _, Odbc.SQL_DRIVER_NOPROMPT)))
                {
                    Close();
                    return false;
                }
            }
        }
        return true;
    }

    // DBConnPool_FreeHandles: disconnects and frees the connections.
    public void Close()
    {
        nint[]? dbc = _dbc;
        if (dbc == null)
            return;
        foreach (nint h in dbc)
        {
            if (h != 0)
            {
                Odbc.SQLDisconnect(h);
                Odbc.SQLFreeHandle(Odbc.SQL_HANDLE_DBC, h);
            }
        }
        _dbc = null;
    }

    // Connection nIndex of the pool; 0 for a null pool or an index out of range.
    internal static nint GetConnection(DBSessionMgr? session, int nIndex)
    {
        nint[]? dbc = session?._dbc;
        if (dbc == null || nIndex < 0 || nIndex >= session!.Count)
            return 0;
        return dbc[nIndex];
    }

    // The lock of connection nIndex; null for a null pool or an index out of range.
    internal static object? GetLock(DBSessionMgr? session, int nIndex)
    {
        object[]? locks = session?._locks;
        return locks == null || nIndex < 0 || nIndex >= locks.Length ? null : locks[nIndex];
    }
}

/// <summary>
/// The use of one connection of a pool for the life of a statement (<see cref="Database.LockConnection"/>).
/// ODBC without MARS refuses a second active statement on a connection ("Connection is busy with
/// results for another hstmt"); the overlap tasks of a server share the pool's connections, so
/// each statement takes its connection's lock from its allocation to its free.
/// </summary>
internal readonly ref struct DBConnectionLock
{
    private readonly object? _lock;

    internal DBConnectionLock(object? connectionLock)
    {
        _lock = connectionLock;
        if (connectionLock != null)
            Monitor.Enter(connectionLock);
    }

    public void Dispose()
    {
        if (_lock != null)
            Monitor.Exit(_lock);
    }
}

// Parameter types of Database.ExecDirectWithParams (DBPARAM_*).
public enum DBParamType
{
    TinyInt = 0,
    SmallInt = 1,
    Integer = 2,
    BigInt = 3,
    Real = 4,
    Double = 5,
    VarChar = 6,    // January 2011 library only (GlobalManager 0x4c9a10)
}

// SQL_PARAM_* of a parameter.
public enum DBParamIO : short
{
    Input = 1,
    InputOutput = 2,
    Output = 4,
}

// One parameter of ExecDirectWithParams (DB_PARAM). Output values are written back after the
// call.
public sealed class DBParam
{
    public DBParamType Type;
    public DBParamIO IOType = DBParamIO.Input;
    public long Value;          // integer types
    public double RealValue;    // Real / Double
    public string? Text;        // VarChar
    public int CbValue;         // length / indicator; VarChar: column size and buffer length
}

// Environment, pool registry and statement helpers (CDatabase).
public static class Database
{
    private static readonly object s_sync = new();
    private static HashSet<DBSessionMgr>? s_sessions;   // g_pSetDBSessionMgr / g_setDBSessionMgr

    internal static nint Environment { get; private set; }  // g_hDBEnv
    public static string DefaultConnect { get; private set; } = string.Empty;   // g_strDBConnect
    public static bool HasEnvironment => Environment != 0;

    // DB_InitODBCEnv: the environment with ODBC version 3 and the default connection string.
    // The registry is created first, also when the environment fails (January 2011 behaviour;
    // the older static registry always exists).
    public static bool InitEnvironment(string defaultConnect)
    {
        lock (s_sync)
            s_sessions ??= [];
        try
        {
            if (!Odbc.Succeeded(Odbc.SQLAllocHandle(Odbc.SQL_HANDLE_ENV, 0, out nint env)))
            {
                Environment = 0;
                return false;
            }
            if (!Odbc.Succeeded(Odbc.SQLSetEnvAttr(env, Odbc.SQL_ATTR_ODBC_VERSION, Odbc.SQL_OV_ODBC3, Odbc.SQL_IS_INTEGER)))
            {
                Odbc.SQLFreeHandle(Odbc.SQL_HANDLE_ENV, env);
                Environment = 0;
                return false;
            }
            Environment = env;
        }
        catch (DllNotFoundException)
        {
            // no ODBC driver manager on this system
            Environment = 0;
            return false;
        }
        DefaultConnect = defaultConnect;
        return true;
    }

    // DBConnMap_CreateConnection: a new open pool, registered; null without environment or when a
    // connection fails.
    public static DBSessionMgr? CreateSession(string? connect) => CreateSession(DBLayer.SessionCount, connect);

    // The pool with nCount connections (the August 2011 signature); 0 or less fails.
    public static DBSessionMgr? CreateSession(int nCount, string? connect)
    {
        if (Environment == 0 || nCount <= 0)
            return null;
        DBSessionMgr session = new();
        if (!session.Open(connect, nCount))
            return null;
        lock (s_sync)
        {
            s_sessions ??= [];
            s_sessions.Add(session);
        }
        return session;
    }

    // DBConnMap53BA0C_RemoveAndDelete: closes a registered pool.
    public static void DestroySession(DBSessionMgr? session)
    {
        if (session == null)
            return;
        lock (s_sync)
        {
            if (s_sessions == null || !s_sessions.Remove(session))
                return;
        }
        if (session.IsOpen)
            session.Close();
    }

    // DBConnMap_DestroyAll: closes every pool, frees the environment and drops the registry.
    public static void DestroyAllSessions()
    {
        DBSessionMgr[] sessions;
        lock (s_sync)
        {
            if (s_sessions == null)
                return;
            sessions = [.. s_sessions];
            s_sessions = null;
        }
        foreach (DBSessionMgr session in sessions)
        {
            if (session.IsOpen)
                session.Close();
        }
        if (Environment != 0)
        {
            Odbc.SQLFreeHandle(Odbc.SQL_HANDLE_ENV, Environment);
            Environment = 0;
        }
    }

    // Manual commit on / commit / roll back (auto-commit again).
    public static bool BeginTrans(DBSessionMgr? session, int nConn)
    {
        nint dbc = DBSessionMgr.GetConnection(session, nConn);
        return dbc != 0 && Odbc.Succeeded(Odbc.SQLSetConnectAttr(dbc, Odbc.SQL_ATTR_AUTOCOMMIT, Odbc.SQL_AUTOCOMMIT_OFF, 0));
    }

    public static bool CommitTrans(DBSessionMgr? session, int nConn) => EndTran(session, nConn, Odbc.SQL_COMMIT);

    public static bool Rollback(DBSessionMgr? session, int nConn) => EndTran(session, nConn, Odbc.SQL_ROLLBACK);

    private static bool EndTran(DBSessionMgr? session, int nConn, short completion)
    {
        nint dbc = DBSessionMgr.GetConnection(session, nConn);
        if (dbc == 0 || !Odbc.Succeeded(Odbc.SQLEndTran(Odbc.SQL_HANDLE_DBC, dbc, completion)))
            return false;
        return Odbc.Succeeded(Odbc.SQLSetConnectAttr(dbc, Odbc.SQL_ATTR_AUTOCOMMIT, Odbc.SQL_AUTOCOMMIT_ON, 0));
    }

    // The lock of connection nConn for the life of a statement on it (a using declaration around
    // AllocStmt .. FreeStmt).
    internal static DBConnectionLock LockConnection(DBSessionMgr? session, int nConn) => new(DBSessionMgr.GetLock(session, nConn));

    // A statement on connection nConn of the pool, 0 on failure.
    internal static nint AllocStmt(DBSessionMgr? session, int nConn)
    {
        nint dbc = DBSessionMgr.GetConnection(session, nConn);
        if (dbc == 0)
            return 0;
        return Odbc.Succeeded(Odbc.SQLAllocHandle(Odbc.SQL_HANDLE_STMT, dbc, out nint stmt)) ? stmt : 0;
    }

    internal static void FreeStmt(nint stmt)
    {
        Odbc.SQLFreeStmt(stmt, Odbc.SQL_CLOSE);
        Odbc.SQLFreeHandle(Odbc.SQL_HANDLE_STMT, stmt);
    }

    internal static unsafe short ExecText(nint stmt, string sql)
    {
        byte[] text = Ansi.Encoding.GetBytes(sql + "\0");
        fixed (byte* p = text)
            return Odbc.SQLExecDirect(stmt, p, Odbc.SQL_NTS);
    }

    // CDatabase_ExecDirectNoResult: executes the text without reading results. -1 empty text,
    // -3 no statement, otherwise the SQLExecDirect result.
    public static int ExecDirect(string? sql, DBSessionMgr? session, int nConn)
    {
        if (string.IsNullOrEmpty(sql))
            return -1;
        using DBConnectionLock connLock = LockConnection(session, nConn);
        nint stmt = AllocStmt(session, nConn);
        if (stmt == 0)
            return -3;
        short nRet = ExecText(stmt, sql);
        if (!Odbc.Succeeded(nRet) && nRet != Odbc.SQL_NO_DATA)
            HandleSQLError(nRet, stmt, sql);
        FreeStmt(stmt);
        return nRet;
    }

    // CDatabase_ExecDirectWithParams: binds the parameters 1..n and executes; with parameters
    // the remaining results are skipped (output parameters). -1 empty text, -2 no statement,
    // otherwise the last result (SQL_ERROR for an unknown parameter type or a failing
    // SQLMoreResults). VarChar needs the January 2011 library.
    public static unsafe int ExecDirectWithParams(DBSessionMgr? session, int nConn, string? sql, IList<DBParam> parameters)
    {
        if (string.IsNullOrEmpty(sql))
            return -1;
        using DBConnectionLock connLock = LockConnection(session, nConn);
        nint stmt = AllocStmt(session, nConn);
        if (stmt == 0)
            return -2;

        // The values are bound by address: unmanaged blocks for the duration of the call.
        int nParams = parameters.Count;
        nint* values = stackalloc nint[Math.Max(nParams, 1)];
        nint* indicators = (nint*)NativeMemory.AllocZeroed((nuint)Math.Max(nParams, 1), (nuint)sizeof(nint));
        for (int i = 0; i < nParams; ++i)
            values[i] = 0;
        short nRet = Odbc.SQL_SUCCESS;
        try
        {
            for (int i = 0; i < nParams; ++i)
            {
                DBParam param = parameters[i];
                indicators[i] = param.CbValue;
                short nCType;
                short nSqlType;
                switch (param.Type)
                {
                    case DBParamType.TinyInt:
                        nCType = Odbc.SQL_C_TINYINT;
                        nSqlType = Odbc.SQL_TINYINT;
                        break;
                    case DBParamType.SmallInt:
                        nCType = Odbc.SQL_C_SSHORT;
                        nSqlType = Odbc.SQL_SMALLINT;
                        break;
                    case DBParamType.Integer:
                        nCType = Odbc.SQL_C_SLONG;
                        nSqlType = Odbc.SQL_INTEGER;
                        break;
                    case DBParamType.BigInt:
                        nCType = Odbc.SQL_C_SBIGINT;
                        nSqlType = Odbc.SQL_BIGINT;
                        break;
                    case DBParamType.Real:
                        nCType = Odbc.SQL_C_FLOAT;
                        nSqlType = Odbc.SQL_REAL;
                        break;
                    case DBParamType.Double:
                        nCType = Odbc.SQL_C_DOUBLE;
                        nSqlType = Odbc.SQL_DOUBLE;
                        break;
                    case DBParamType.VarChar when DBLayer.Version2011_01:
                        {
                            // The string itself; CbValue as column size, buffer length and indicator.
                            int nSize = Math.Max(param.CbValue, 0);
                            byte* text = (byte*)NativeMemory.AllocZeroed((nuint)nSize + 1);
                            values[i] = (nint)text;
                            if (param.Text != null)
                            {
                                byte[] bytes = Ansi.Encoding.GetBytes(param.Text);
                                bytes.AsSpan(0, Math.Min(bytes.Length, nSize)).CopyTo(new Span<byte>(text, nSize));
                            }
                            Odbc.SQLBindParameter(stmt, (ushort)(i + 1), (short)param.IOType, Odbc.SQL_C_CHAR, Odbc.SQL_VARCHAR,
                                                  (nuint)nSize, 0, text, param.CbValue, &indicators[i]);
                            continue;
                        }
                    default:
                        NetEngineLog.Write(0x2000001, $"unknown parameter type {(int)param.Type} : {sql}");
                        nRet = Odbc.SQL_ERROR;
                        goto done;
                }
                long* value = (long*)NativeMemory.AllocZeroed(8);
                values[i] = (nint)value;
                switch (param.Type)
                {
                    case DBParamType.Real:
                        *(float*)value = (float)param.RealValue;
                        break;
                    case DBParamType.Double:
                        *(double*)value = param.RealValue;
                        break;
                    default:
                        *value = param.Value;
                        break;
                }
                Odbc.SQLBindParameter(stmt, (ushort)(i + 1), (short)param.IOType, nCType, nSqlType, 0, 0, value, 0, &indicators[i]);
            }

            nRet = ExecText(stmt, sql);
            if (Odbc.Succeeded(nRet) && nParams != 0)
            {
                // A failing SQLMoreResults ends the loop and is reported below.
                while (Odbc.Succeeded(nRet = Odbc.SQLMoreResults(stmt)))
                {
                }
                if (nRet == Odbc.SQL_NO_DATA)
                    nRet = Odbc.SQL_SUCCESS;
            }

        done:
            if (!Odbc.Succeeded(nRet) && nRet != Odbc.SQL_NO_DATA)
                HandleSQLError(nRet, stmt, sql);
            FreeStmt(stmt);

            // output values back to the parameters
            for (int i = 0; i < nParams; ++i)
            {
                DBParam param = parameters[i];
                if (values[i] == 0)
                    continue;
                param.CbValue = (int)indicators[i];
                if (param.IOType == DBParamIO.Input)
                    continue;
                switch (param.Type)
                {
                    case DBParamType.TinyInt:
                        param.Value = *(byte*)values[i];
                        break;
                    case DBParamType.SmallInt:
                        param.Value = *(short*)values[i];
                        break;
                    case DBParamType.Integer:
                        param.Value = *(int*)values[i];
                        break;
                    case DBParamType.BigInt:
                        param.Value = *(long*)values[i];
                        break;
                    case DBParamType.Real:
                        param.RealValue = *(float*)values[i];
                        break;
                    case DBParamType.Double:
                        param.RealValue = *(double*)values[i];
                        break;
                    case DBParamType.VarChar:
                        param.Text = Ansi.GetFixedString(new ReadOnlySpan<byte>((byte*)values[i], Math.Max(param.CbValue, 0)));
                        break;
                }
            }
            return nRet;
        }
        finally
        {
            for (int i = 0; i < nParams; ++i)
            {
                if (values[i] != 0)
                    NativeMemory.Free((void*)values[i]);
            }
            NativeMemory.Free(indicators);
        }
    }

    // ExecDirectWithReturnValue (August 2011 library): with bInt64 false / true the value is
    // bound as output parameter 1 (int / bigint, "{? = call ...}") and the remaining results are
    // skipped. -1 empty text, -3 no statement, otherwise the (last) result.
    public static unsafe int ExecDirectWithReturnValue(DBSessionMgr? session, int nConn, string? sql, bool bReturnValue,
                                                      bool bInt64, out long value)
    {
        value = 0;
        if (string.IsNullOrEmpty(sql))
            return -1;
        using DBConnectionLock connLock = LockConnection(session, nConn);
        nint stmt = AllocStmt(session, nConn);
        if (stmt == 0)
            return -3;
        long* pValue = (long*)NativeMemory.AllocZeroed(8);
        nint* cbValue = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        try
        {
            if (bReturnValue)
            {
                Odbc.SQLBindParameter(stmt, 1, (short)DBParamIO.Output, bInt64 ? Odbc.SQL_C_SBIGINT : Odbc.SQL_C_SLONG,
                                      bInt64 ? Odbc.SQL_BIGINT : Odbc.SQL_INTEGER, 0, 0, pValue, 0, cbValue);
            }
            short nRet = ExecText(stmt, sql);
            if (Odbc.Succeeded(nRet) && bReturnValue)
            {
                while (Odbc.Succeeded(nRet = Odbc.SQLMoreResults(stmt)))
                {
                }
                if (nRet == Odbc.SQL_NO_DATA)
                    nRet = Odbc.SQL_SUCCESS;
            }
            if (!Odbc.Succeeded(nRet) && nRet != Odbc.SQL_NO_DATA)
                HandleSQLError(nRet, stmt, sql);
            FreeStmt(stmt);
            value = bInt64 ? *pValue : *(int*)pValue;
            return nRet;
        }
        finally
        {
            NativeMemory.Free(pValue);
            NativeMemory.Free(cbValue);
        }
    }

    // Logs the query and the statement diagnostics (lines of up to 80 characters) with
    // NetEngineLog(0x2000001), plus "Database Connection was lost!!! ..." for SQLSTATE 08S01.
    // Returns the comparison of the last message with "Connection is busy" (0: equal); nothing
    // but the query is logged for SQL_NO_DATA.
    public static unsafe int HandleSQLError(int nRet, nint stmt, string? query)
    {
        string text = query ?? "[Unknown query]";
        if (DBLayer.Version2011_01)
            NetEngineLog.Write(0x2000001, $"Query Error!!! Query Result : {nRet}, Query : {text}");
        else
            NetEngineLog.Write(0x2000001, text);

        if (nRet == Odbc.SQL_NO_DATA)
            return 0;

        byte* state = stackalloc byte[6];
        byte* message = stackalloc byte[512];
        state[0] = 0;
        message[0] = 0;
        short nRecord = 1;
        string line = string.Empty;
        string log;
        short nDiag;
        do
        {
            log = line;
            nDiag = Odbc.SQLGetDiagRec(Odbc.SQL_HANDLE_STMT, stmt, nRecord, state, out int nNative, message, 511, out _);
            if (nDiag == Odbc.SQL_NO_DATA)
            {
                ++nRecord;
            }
            else
            {
                for (;;)
                {
                    ++nRecord;
                    if (nDiag == Odbc.SQL_ERROR || nDiag == Odbc.SQL_INVALID_HANDLE)
                        break;
                    line = $"SQL Error State:{CString(state, 6)}, Native Error Code: {nNative:X}, ODBC Error: {CString(message, 512)}";
                    if (log.Length != 0 && line.Length + log.Length + 1 >= 0x50)
                    {
                        // Line full: log it, the new text starts the next one.
                        log += "\n";
                        break;
                    }
                    log += line;
                    nDiag = Odbc.SQLGetDiagRec(Odbc.SQL_HANDLE_STMT, stmt, nRecord, state, out nNative, message, 511, out _);
                    if (nDiag == Odbc.SQL_NO_DATA)
                    {
                        ++nRecord;
                        break;
                    }
                }
            }
            NetEngineLog.Write(0x2000001, log);
            NetEngineLog.Write(0x2000001, text);
        } while (nDiag != Odbc.SQL_NO_DATA && nDiag != Odbc.SQL_ERROR && nDiag != Odbc.SQL_INVALID_HANDLE);

        if (string.Equals(CString(state, 6), "08S01", StringComparison.OrdinalIgnoreCase))
            NetEngineLog.Write(0x2000001, "Database Connection was lost!!! Server should be shutted down !!!");
        return string.Compare(CString(message, 512), "Connection is busy", StringComparison.OrdinalIgnoreCase);
    }

    private static unsafe string CString(byte* p, int nMax) => Ansi.GetFixedString(new ReadOnlySpan<byte>(p, nMax));

    // Time_GetScaledTimeOfDay: milliseconds of the local day scaled by 1 / 3.333333.
    public static int GetScaledTimeOfDay()
    {
        long t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long lTimezone = -(long)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalSeconds;
        uint dwSeconds = (uint)(((uint)t + 2208988800u - (uint)lTimezone) % 86400u);
        return (int)(long)(dwSeconds * 1000 / 3.3333330154418945);
    }
}
