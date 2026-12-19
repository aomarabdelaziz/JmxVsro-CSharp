using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Messenger;

/// <summary>
/// The messenger statements on the shard DB (Messenger.cpp). The messenger runs them on the main
/// thread, as the original does: the procedures on connection 0, the _Friend selects on
/// connection 1. The exec and select methods are virtual so a test can stand in for the database.
/// </summary>
public class MessengerSql(ShardServices services)
{
    /// <summary>The connection of the procedures (_Friend_Add, _Friend_Remove, _Memo_Add).</summary>
    public const int Conn = 0;
    /// <summary>The connection of the _Friend selects.</summary>
    public const int SelectConn = 1;
    /// <summary>The memo receiver and sender names are cut to 0x40 bytes (strnlen).</summary>
    public const int MaxNameBytes = 0x40;
    /// <summary>The memo text is cut to 0x3E8 bytes (strnlen).</summary>
    public const int MaxMemoBytes = 0x3E8;
    /// <summary>The last input parameter of _Memo_Add (the memo limit of the receiver).</summary>
    public const int MemoLimit = 20;

    /// <summary>The services of the shard.</summary>
    protected ShardServices Services => services;

    /// <summary>The _Friend table (slot 0x14), null (asserted by the callers) when it is not registered.</summary>
    public DBTable? FriendTable => services.Db.GetTable(ShardTableSlot.Friend);

    /// <summary>
    /// CDatabase::ExecDirectWithReturnValue on connection 0 with DBEXEC_RETURN_INT |
    /// DBEXEC_RETURN_BIGINT (the int wins): the int output parameter 1 into <paramref name="value"/>.
    /// </summary>
    public virtual int ExecDirectWithReturnValue(string sql, out long value) =>
        Database.ExecDirectWithReturnValue(services.Db.Session, Conn, sql, true, false, out value);

    /// <summary>CDatabase::ExecDirectWithParams on connection 0.</summary>
    public virtual int ExecDirectWithParams(string sql, IList<DBParam> parameters) =>
        Database.ExecDirectWithParams(services.Db.Session, Conn, sql, parameters);

    /// <summary>CDBTable::SelectWhere on the _Friend table, connection 1: 0 on failure.</summary>
    public virtual int SelectFriends(DBTable table, string clause, int nTemplate, List<InstanceFriend> rows) =>
        table.SelectWhere(clause, SelectConn, rows, nTemplate);

    // -- statement texts -----------------------------------------------------------------------

    /// <summary>CMessenger::Load: "WHERE CharID = %d".</summary>
    public static string WhereCharID(uint dwCharID) => $"WHERE CharID = {(int)dwCharID}";

    /// <summary>CMessenger::DBLoadFriendRow: "WHERE CharID = %d and FriendCharID = %d".</summary>
    public static string WhereCharAndFriend(uint dwCharID, uint dwFriendCharID) =>
        $"WHERE CharID = {(int)dwCharID} and FriendCharID = {(int)dwFriendCharID}";

    /// <summary>CMessengerMgr::AddFriend: "{?=CALL _Friend_Add (%d,'%s',%d,'%s')}".</summary>
    public static string FriendAdd(uint dwCharID, string name, uint dwFriendCharID, string friendName) =>
        $"{{?=CALL _Friend_Add ({(int)dwCharID},'{name}',{(int)dwFriendCharID},'{friendName}')}}";

    /// <summary>CMessenger::RemoveFriend: "{?=CALL _Friend_Remove (%d,%d)}".</summary>
    public static string FriendRemove(uint dwCharID, uint dwFriendCharID) =>
        $"{{?=CALL _Friend_Remove ({(int)dwCharID},{(int)dwFriendCharID})}}";

    /// <summary>CMessenger::SendMemo: the statement of the five parameters.</summary>
    public const string MemoAdd = "{?=CALL _Memo_Add (?, ?, ?, ?)}";

    /// <summary>
    /// CMessenger::SendMemo: the parameters of <see cref="MemoAdd"/>: the int result (output),
    /// the receiver, the sender, the text (VARCHAR, cut to 0x40 / 0x40 / 0x3E8 bytes) and 20.
    /// </summary>
    public static List<DBParam> MemoAddParams(string to, string from, string text) =>
    [
        new DBParam { Type = DBParamType.Integer, IOType = DBParamIO.Output },
        VarChar(to, MaxNameBytes),
        VarChar(from, MaxNameBytes),
        VarChar(text, MaxMemoBytes),
        new DBParam { Type = DBParamType.Integer, IOType = DBParamIO.Input, Value = MemoLimit },
    ];

    /// <summary>A VARCHAR input parameter of the text with its length (strnlen up to <paramref name="nMax"/> bytes).</summary>
    private static DBParam VarChar(string text, int nMax) => new()
    {
        Type = DBParamType.VarChar,
        IOType = DBParamIO.Input,
        Text = text,
        CbValue = Math.Min(Ansi.Encoding.GetByteCount(text), nMax),
    };
}
