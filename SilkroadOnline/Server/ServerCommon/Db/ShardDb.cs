using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Db;

/// <summary>
/// The shard database of the shard manager (CShardDB, ServerCommon\ShardDB.cpp; the static object
/// 0x89BCB0 / g_pShardDB of the original). The shard manager creates and owns one instance:
/// <list type="number">
/// <item><see cref="Connect"/> with the shard and log connection strings of the certification
/// shard record (mode 1);</item>
/// <item><see cref="RegisterRefTables"/> reads the reference tables into a <see cref="ReferenceData"/>
/// (the tables are dropped again);</item>
/// <item><see cref="RegisterInstanceTables"/> opens the instance and log tables, which stay open:
/// <see cref="GetTable(ShardTableSlot)"/> / <see cref="GetLogTable(ShardLogTableSlot)"/>.</item>
/// </list>
/// After the registration the tables are only read; records are created, selected and updated
/// through them from any thread with a connection index of its own.
/// </summary>
public sealed class ShardDb
{
    /// <summary>SHARDDB_CONNECT_MODE of the shard manager (the game server's is 2).</summary>
    public const int ConnectMode = 1;

    /// <summary>m_nMode 2: the game server's registration (every _Ref table, the mode-2 instance tables).</summary>
    public const int GameServerMode = 2;
    /// <summary>The connections of the shard database pool.</summary>
    public const int SessionCount = 8;
    /// <summary>The connections of the log database pool.</summary>
    public const int LogSessionCount = 7;
    /// <summary>The slots of the instance table keeper.</summary>
    public const int InstanceSlotCount = 0x39;
    /// <summary>The slots of the log table keeper.</summary>
    public const int LogSlotCount = 7;

    // The substrings CheckSqlInjection rejects, in the order of the original list.
    private static readonly string[] s_sqlKeywords =
    [
        "--", "'", "\"", "/*", "*/", "%%", ";",
        "_accountjid", "_alliedclans", "_char", "_charcos", "_charnamelist", "_charnicknamelist",
        "_charquest", "_charskill", "_charskillmastery", "_chartrijob", "_chest", "_clientconfig",
        "_deletedchar", "_friend", "_guild", "_guildmember", "_guildwar", "_invcos", "_inventory",
        "_itempool", "_itemquotation", "_items", "_latestitemserial", "_memo", "_staticavatar",
        "_exploitlog", "_timedjob", "_trijobrewards", "_user", "_ref", "tab_ref", "sysobjects",
        "xp_cmdshell", "xp_", "_gacha", "_siege",
        "_bindingoptionwithitem", "_openmarket", "_shopitemstockquantity", "_tempchest",
        "_chestinfo", "_inventoryformagiccube", "_rentiteminfo", "_keepdelcharname",
        "_tradebaginventory", "_equipinvcos", "_supportgoldconfig",
    ];

    /// <summary>
    /// A shard DB. With <paramref name="bDescribeFromDeclaration"/> (tests) the keepers work without
    /// a database: the tables are described from their declared columns.
    /// </summary>
    public ShardDb(bool bDescribeFromDeclaration = false)
    {
        DescribeFromDeclaration = bDescribeFromDeclaration;
        InstanceTables = new TableKeeper { DescribeFromDeclaration = bDescribeFromDeclaration };
        LogTables = new TableKeeper { DescribeFromDeclaration = bDescribeFromDeclaration };
    }

    /// <summary>True for a shard DB without database (tests).</summary>
    public bool DescribeFromDeclaration { get; }

    /// <summary>m_nMode: 0 until <see cref="Connect"/> sets <see cref="ConnectAsMode"/>.</summary>
    public int Mode { get; set; }

    /// <summary>
    /// SHARDDB_CONNECT_MODE (ShardDB.cpp:108): the mode <see cref="Connect"/> sets, a build define
    /// of the original: <see cref="ConnectMode"/> (1) in the shard manager, <see cref="GameServerMode"/>
    /// (2) in SR_GameServer.
    /// </summary>
    public int ConnectAsMode { get; init; } = ConnectMode;

    /// <summary>m_pSession: the shard database pool (8 connections).</summary>
    public DBSessionMgr? Session { get; private set; }

    /// <summary>m_pLogSession: the log database pool (7 connections).</summary>
    public DBSessionMgr? LogSession { get; private set; }

    /// <summary>m_InstanceTables (+0x10).</summary>
    public TableKeeper InstanceTables { get; }

    /// <summary>m_LogTables (+0x28).</summary>
    public TableKeeper LogTables { get; }

    /// <summary>
    /// CShardDB::Connect (0x5275e0): the ODBC environment (default connection: the shard
    /// database), a pool of 8 connections to the shard database and one of 7 to the log
    /// database; the mode becomes <see cref="ConnectAsMode"/> (SHARDDB_CONNECT_MODE). Empty strings assert. True when both pools are open, false
    /// without environment.
    /// </summary>
    public bool Connect(string? conString, string? logConString)
    {
        if (!Database.InitEnvironment(conString ?? string.Empty))
            return false;
        if (string.IsNullOrEmpty(conString))
            ServerCommonDiagnostics.AssertFail("lpszConString != NULL && ::lstrlen(lpszConString) > 0");
        if (string.IsNullOrEmpty(logConString))
            ServerCommonDiagnostics.AssertFail("lpszLogConString != NULL && ::lstrlen(lpszLogConString) > 0");
        Session = Database.CreateSession(SessionCount, conString);
        LogSession = Database.CreateSession(LogSessionCount, logConString);
        Mode = ConnectAsMode;
        return Session != null && LogSession != null;
    }

    /// <summary>CShardDB::Disconnect (0x527690): destroys both pools and every other one.</summary>
    public void Disconnect()
    {
        if (Session != null)
        {
            Database.DestroySession(Session);
            Session = null;
        }
        if (LogSession != null)
        {
            Database.DestroySession(LogSession);
            LogSession = null;
        }
        Database.DestroyAllSessions();
    }

    private static bool RegisterTables(TableKeeper keeper, ShardTableDef[] tables)
    {
        foreach (ShardTableDef def in tables)
        {
            if (!keeper.RegisterTable(def.Description, def.Slot, def.MultiThreaded, def.Describe))
                return false;
        }
        return true;
    }

    /// <summary>
    /// CShardDB::RegisterRefTables (0x5276d0): registers the reference tables in a local keeper
    /// (124 slots; the climate table, then the mode-2 list on the game server or the mode-1 list;
    /// another mode fails), reads them and
    /// builds <paramref name="referenceData"/> from the rows. The rows and tables are dropped
    /// afterwards. False when the keeper cannot be set up, a table cannot be registered or read,
    /// or the build fails.
    /// </summary>
    public bool RegisterRefTables(ReferenceData referenceData)
    {
        TableKeeper keeper = new() { DescribeFromDeclaration = DescribeFromDeclaration };
        if (!keeper.Init(Session, RefTables.SlotCount))
            return false;
        if (!RegisterTables(keeper, ShardTableLists.RefClimate))
            return false;
        if (Mode != ConnectMode && Mode != GameServerMode)
            return false;
        if (!RegisterTables(keeper, Mode == GameServerMode ? ShardTableLists.RefAll : ShardTableLists.RefMode1))
            return false;
        List<RefTableEntry?> entries = [];
        bool bOk = keeper.LoadAllTables(entries) && referenceData.BuildAllTables(entries);
        // The row entries are dropped on failure too (the original leaves them).
        foreach (RefTableEntry? entry in entries)
            entry?.Delete();
        keeper.DeleteAllTables();
        return bOk;
    }

    /// <summary>
    /// CShardDB::RegisterInstanceTables (0x52ea90): the instance tables (0x39 slots: the common
    /// list and the list of the mode: 2 the game server's, 1 the shard manager's, 3 the stock table) and, in mode 1, the log tables (7 slots). On a
    /// failure both keepers are emptied and false is returned.
    /// </summary>
    public bool RegisterInstanceTables()
    {
        if (!InstanceTables.Init(Session, InstanceSlotCount))
            return false;
        if (!RegisterTables(InstanceTables, ShardTableLists.InstanceCommon) ||
            (Mode == GameServerMode && !RegisterTables(InstanceTables, ShardTableLists.InstanceMode2)) ||
            (Mode == ConnectMode && !RegisterTables(InstanceTables, ShardTableLists.InstanceMode1)) ||
            (Mode == 3 && !RegisterTables(InstanceTables, ShardTableLists.InstanceMode3)) ||
            !LogTables.Init(LogSession, LogSlotCount) ||
            (Mode == ConnectMode && !RegisterTables(LogTables, ShardTableLists.LogMode1)))
        {
            LogTables.DeleteAllTables();
            InstanceTables.DeleteAllTables();
            return false;
        }
        return true;
    }

    /// <summary>Instance table <paramref name="nSlot"/> (GetTable): null for an empty slot; asserts and gives null past the slots.</summary>
    public DBTable? GetTable(int nSlot) => InstanceTables.GetTable(nSlot);

    /// <summary>The instance table of a slot.</summary>
    public DBTable? GetTable(ShardTableSlot slot) => InstanceTables.GetTable((int)slot);

    /// <summary>The table of a slot without the assert of <see cref="GetTable(ShardTableSlot)"/>: null when none is registered.</summary>
    public DBTable? FindTable(ShardTableSlot slot) => InstanceTables.FindTable((int)slot);

    /// <summary>Log table <paramref name="nSlot"/> (GetLogTable / ShardDB_GetLogTable).</summary>
    public DBTable? GetLogTable(int nSlot) => LogTables.GetTable(nSlot);

    /// <summary>The log table of a slot.</summary>
    public DBTable? GetLogTable(ShardLogTableSlot slot) => LogTables.GetTable((int)slot);

    /// <summary>
    /// CShardDB::CheckSqlInjection (0x527390): 1 when the lower-cased text contains a quote
    /// ("quotation"), a double quote ("dbl quotation") or one of the keywords (the keyword),
    /// written to <paramref name="found"/>; otherwise 0.
    /// </summary>
    public static int CheckSqlInjection(string text, out string found)
    {
        found = string.Empty;
        string lower = DBTable.LowerMbcs(text);
        foreach (char c in lower)
        {
            if (c == '\'')
            {
                found = "quotation";
                return 1;
            }
            if (c == '"')
            {
                found = "dbl quotation";
                return 1;
            }
        }
        foreach (string keyword in s_sqlKeywords)
        {
            if (lower.Contains(keyword, StringComparison.Ordinal))
            {
                found = keyword;
                return 1;
            }
        }
        return 0;
    }
}
