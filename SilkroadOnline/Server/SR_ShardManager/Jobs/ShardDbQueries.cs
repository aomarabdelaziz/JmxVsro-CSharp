using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Jobs;

/// <summary>
/// Direct statements on the shard DB that belong to no class (ShardDBQueries.cpp): the character
/// name of a CharID, the fortress status for the web page, the _User rows of an account, the
/// character name check and the character log. They run on the calling thread, as in the
/// original (the login and the lobby block the main thread on them).
/// </summary>
public static class ShardDbQueries
{
    /// <summary>
    /// DB_Select_Char (0x484ee0, CShardMaintainer::DeleteCharPermanently): the name of the
    /// CharID (connection 3), empty when the query fails, the name is empty or fills the whole
    /// 64-byte buffer.
    /// </summary>
    public static string SelectCharName(ShardDb db, int nCharID)
    {
        if (nCharID == 0)
            return string.Empty;
        DBQuery query = new(db.Session, 3, 64);
        if (query.ExecuteFormat($"SELECT CharName16 FROM _Char WHERE CharID={nCharID}") < 0)
        {
            Log.Printf(LogFlags.Fatal, $"failed to select character name of [CharID: {nCharID}]");
            return string.Empty;
        }
        ReadOnlySpan<byte> row = query.Buffer.AsSpan(query.BufferOffset, 64);
        int nLen = row.IndexOf((byte)0);
        if (nLen <= 0)
            return string.Empty;
        return Ansi.Encoding.GetString(row[..nLen]);
    }

    /// <summary>DB_SiegeFortressStatusUpdateForWeb (0x668e30, the siege fortress status schedule job; connection 7).</summary>
    public static void SiegeFortressStatusUpdateForWeb(ShardDb db)
    {
        int nResult = Database.ExecDirectWithReturnValue(db.Session, 7, "EXEC _SiegeFortressStatusUpdateForWeb", false, false, out _);
        if ((nResult & ~1) != 0)
            Log.Printf(LogFlags.Warning, "SIEGE FORTRESS: Failed to update fortress status for WEB");
    }

    /// <summary>
    /// CUser_DBBindRecord (0x404970): the _User rows (CharIDs) of the JID from instance table 0
    /// (by key, connection 1, NOLOCK) appended to the empty list; their count.
    /// </summary>
    public static int BindUserRecords(ShardDb db, List<InstanceUser?> list, uint dwJID)
    {
        if (list.Count != 0)
            Diagnostics.AssertFail("CUser_DBBindRecord: list not empty");
        DBTable? table = db.GetTable(ShardTableSlot.User);
        if (table == null)
            return 0;
        List<InstanceUser> rows = [];
        table.SelectByKey(1, rows, 1, (int)dwJID);
        list.AddRange(rows);
        return list.Count;
    }

    /// <summary>The _User rows back to their table (the end of CClientManager::OnPrepareUser).</summary>
    public static void FreeUserRecords(ShardDb db, List<InstanceUser?> list)
    {
        DBTable? table = db.GetTable(ShardTableSlot.User);
        foreach (InstanceUser? row in list)
            table?.FreeRecord(row);
        list.Clear();
    }

    /// <summary>The _AddNewUser statement; the account ID goes in with its quotes doubled (AQ_EscapeSqlQuotes).</summary>
    public static string BuildAddNewUser(uint dwJID, string accountID) =>
        $"{{?=CALL _AddNewUser ({(int)dwJID},'{accountID.Replace("'", "''", StringComparison.Ordinal)}')}}";

    /// <summary>
    /// DB_AddNewUser (0x4049f0): _AddNewUser (connection 1) for a JID without _User rows, then
    /// the rows of the JID. 0 when the account ID is missing or the procedure fails.
    /// </summary>
    public static int AddNewUser(ShardDb db, uint dwJID, string? accountID, List<InstanceUser?> list)
    {
        if (accountID == null)
        {
            Log.Printf(LogFlags.Fatal, "User ID is null");
            return 0;
        }
        if (accountID.Length == 0)
        {
            Log.Printf(LogFlags.Fatal, "UserID is empty string");
            return 0;
        }
        if ((Database.ExecDirectWithReturnValue(db.Session, 1, BuildAddNewUser(dwJID, accountID), true, false, out long nReturn) & ~1) != 0)
            return 0;
        if ((int)nReturn < 0)
        {
            Log.Printf(LogFlags.Fatal, $"Failed to insert new user [user id: {accountID}, jid: {dwJID}, return: {(int)nReturn}]");
            return 0;
        }
        return BindUserRecords(db, list, dwJID);
    }

    /// <summary>
    /// DB_IsExistingCharName (0x404d90, CheckCharNameAvailable): _IsExistingCharName
    /// (connection 1); false also when the statement fails.
    /// </summary>
    public static bool IsExistingCharName(ShardDb db, string name)
    {
        if (name.Length == 0)
            Diagnostics.AssertFail("DB_IsExistingCharName: empty name");
        string sql = $"{{?=CALL _IsExistingCharName ('{name}')}}";
        if ((Database.ExecDirectWithReturnValue(db.Session, 1, sql, true, false, out long nReturn) & ~1) != 0)
            return false;
        return (int)nReturn != 0;
    }

    /// <summary>The _AddLogChar statement: the name only when it is not empty.</summary>
    public static string BuildAddLogChar(int nCharID, int nJID, string? charName, byte byEventID, int nData) =>
        !string.IsNullOrEmpty(charName)
            ? $"{{CALL _AddLogChar ({nCharID},{byEventID},{nJID},{nData},'','{charName}')}}"
            : $"{{CALL _AddLogChar ({nCharID},{byEventID},{nJID},{nData},'','')}}";

    /// <summary>
    /// DB_AddLogChar (0x412310): a _AddLogChar row on the log session (connection 0); nothing for
    /// CharID 0; the result is not checked.
    /// </summary>
    public static void AddLogChar(ShardDb db, int nCharID, int nJID, string? charName, byte byEventID, int nData)
    {
        if (nCharID == 0)
            return;
        Database.ExecDirectWithReturnValue(db.LogSession, 0, BuildAddLogChar(nCharID, nJID, charName, byEventID, nData), false, false, out _);
    }
}
