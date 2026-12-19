using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_CharDataEditor2 (AdminQueryJobs.cpp, 0x84 bytes): the shard integration rename of a
/// character (type 1) or a guild (type 2) started by 0x7450. Its end is
/// <see cref="ShardMainProcess.OnIntegrateResult"/> (OnComplete with true, OnFail with false).
/// </summary>
public sealed class CharRenameJob : OverlapJobLocal
{
    /// <summary>AQ_RENAME_CHAR.</summary>
    public const byte TypeChar = 1;
    /// <summary>AQ_RENAME_GUILD.</summary>
    public const byte TypeGuild = 2;
    /// <summary>The size of the statement buffer (szQuery).</summary>
    private const int QueryBufferSize = 0xC00;

    private ShardServices _services = null!;

    /// <summary>m_byType: 1 character, 2 guild, 0xFF none.</summary>
    public byte Type { get; private set; } = 0xFF;
    /// <summary>m_dwParam: the JID of the user.</summary>
    public uint Param { get; private set; }
    /// <summary>m_dwCharID: the CharID (type 1) or the guild ID (type 2).</summary>
    public uint CharID { get; private set; }
    /// <summary>m_strNewName.</summary>
    public string NewName { get; private set; } = string.Empty;
    /// <summary>m_strOldName: the guild name (type 2), the character name (type 1).</summary>
    public string OldName { get; private set; } = string.Empty;
    /// <summary>m_dwSessionID: the session of the request (the agent).</summary>
    public uint SessionID { get; private set; }
    /// <summary>m_strQuery: the statement of the rename.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>Not in the original: runs the statement instead of the shard DB (tests); (ODBC result, return value).</summary>
    internal Func<string, (int Ret, long Value)>? SqlSink { get; set; }

    /// <summary>AQ_CharDataEditor2::Alloc: a job with an overlap job ID, owned by the main process task.</summary>
    public static CharRenameJob Create(ShardServices services)
    {
        CharRenameJob job = new() { _services = services };
        job.AcquireId();
        job.Init(services.HasMain ? services.Main.Owner : null);
        return job;
    }

    /// <summary>The statement of a rename; empty (asserted) for an unknown type.</summary>
    public static string BuildQuery(byte byType, uint dwCharID, string newName, string oldName)
    {
        string query;
        if (byType == TypeChar)
            query = $"{{?=CALL _RenameCharNameByID ({(int)dwCharID},'{newName}')}}";
        else if (byType == TypeGuild)
            query = $"{{?=CALL _RenameGuildName ('{oldName}','{newName}')}}";
        else
        {
            Diagnostics.AssertFail("AQ_CharDataEditor2::Init: unknown type");
            return string.Empty;
        }
        // StringCchPrintfA keeps what fits into the buffer.
        if (Ansi.Encoding.GetByteCount(query) > QueryBufferSize - 1)
        {
            byte[] bytes = Ansi.Encoding.GetBytes(query);
            query = Ansi.Encoding.GetString(bytes, 0, QueryBufferSize - 1);
        }
        return query;
    }

    /// <summary>
    /// AQ_CharDataEditor2::Init (0x466ae0): the job owned by the main process task, the request
    /// (JID, type, the session of the message, ID, names) and the statement text. False (the
    /// caller releases the job) when no statement was built (an unknown type, asserted).
    /// </summary>
    public bool Init(string newName, Msg msg, uint dwJID, byte byType, uint dwID, string oldName)
    {
        if (_services.HasMain)
            Init(_services.Main.Owner);
        Param = dwJID;
        Type = byType;
        SessionID = msg.SessionId;
        CharID = dwID;
        NewName = newName;
        OldName = oldName;
        Query = BuildQuery(byType, dwID, newName, oldName);
        return Query.Length != 0;
    }

    public override bool Prepare() => true;

    /// <summary>
    /// AQ_CharDataEditor2::Execute (0x466ca0): the statement on the shard DB (connection 5, INT
    /// return value); true when it ran and returned 0 or more.
    /// </summary>
    public override bool Execute()
    {
        if (Query.Length == 0)
            return false;
        int nResult;
        long value;
        if (SqlSink != null)
            (nResult, value) = SqlSink(Query);
        else
            nResult = Database.ExecDirectWithReturnValue(_services.Db.Session, 5, Query, true, false, out value);
        return (nResult & ~1) == 0 && (int)value >= 0;
    }

    /// <summary>AQ_CharDataEditor2::OnComplete (0x466d10): the rename succeeded.</summary>
    public override bool OnComplete()
    {
        CheckType();
        _services.Main.OnIntegrateResult(this, true);
        return true;
    }

    /// <summary>AQ_CharDataEditor2::OnFail (0x466d40): the rename failed.</summary>
    public override bool OnFail()
    {
        CheckType();
        _services.Main.OnIntegrateResult(this, false);
        return true;
    }

    private void CheckType()
    {
        if (Type != TypeChar && Type != TypeGuild)
            Diagnostics.AssertFail("AQ_CharDataEditor2: unknown type");
    }

    /// <summary>AQ_CharDataEditor2::ReleaseId (0x466c60): the request cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Param = 0;
        CharID = 0;
        SessionID = 0;
        Type = 0xFF;
        NewName = string.Empty;
        OldName = string.Empty;
        Query = string.Empty;
    }
}
