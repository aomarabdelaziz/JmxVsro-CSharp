namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_CharDataEditor2 (AdminQueryJobs.h): the shard integration rename of a character (type 1)
/// or a guild (type 2) started by 0x7450. Its end is <see cref="ShardMainProcess.OnIntegrateResult"/>
/// (OnComplete with true, OnFail with false). Placeholder of wave 2: the fields and the
/// plumbing; the request reading and the query are wave 3.
/// </summary>
public sealed class CharRenameJob : OverlapJobLocal
{
    private ShardServices _services = null!;

    /// <summary>m_byType: 1 character, 2 guild.</summary>
    public byte Type { get; private set; }
    /// <summary>m_dwParam: the JID of the user.</summary>
    public uint Param { get; private set; }
    /// <summary>m_dwCharID: the CharID (type 1) or the guild ID (type 2).</summary>
    public uint CharID { get; private set; }
    /// <summary>m_strNewName.</summary>
    public string NewName { get; private set; } = string.Empty;
    /// <summary>m_strOldName.</summary>
    public string OldName { get; private set; } = string.Empty;
    /// <summary>m_dwSessionID: the session of the request (the agent).</summary>
    public uint SessionID { get; private set; }

    /// <summary>AQ_CharDataEditor2::Alloc: a job with an overlap job ID, owned by the main process task.</summary>
    public static CharRenameJob Create(ShardServices services)
    {
        CharRenameJob job = new() { _services = services };
        job.AcquireId();
        job.Init(services.HasMain ? services.Main.Owner : null);
        return job;
    }

    /// <summary>AQ_CharDataEditor2::Init: the rename of the request; false releases the job.</summary>
    public bool Init(string newName, Msg msg, uint dwJID, byte byType, uint dwID, string oldName)
    {
        NewName = newName;
        Param = dwJID;
        Type = byType;
        CharID = dwID;
        OldName = oldName;
        SessionID = msg.SessionId;
        // TODO(wave 3: AdminQueryJobs.cpp::AQ_CharDataEditor2::Init) the original reads more of the request.
        return false;
    }

    public override bool Prepare() => true;

    /// <summary>The rename query.</summary>
    public override bool Execute()
    {
        // TODO(wave 3: AdminQueryJobs.cpp::AQ_CharDataEditor2::Execute)
        return false;
    }

    public override bool OnComplete()
    {
        _services.Main.OnIntegrateResult(this, true);
        return true;
    }

    public override bool OnFail()
    {
        _services.Main.OnIntegrateResult(this, false);
        return true;
    }
}
