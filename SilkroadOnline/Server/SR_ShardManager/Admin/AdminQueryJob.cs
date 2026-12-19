namespace OpenVSRO.ShardManager.Admin;

/// <summary>The results of the admin query jobs (AQ_RESULT_*).</summary>
public static class AdminQueryResults
{
    public const byte Ok = 1;
    public const byte Failed = 2;
    public const byte NotFound = 4;
    public const byte Injection = 5;
    public const byte NoChar = 6;
    public const byte NoRow = 7;
    public const byte NoSession = 8;
    public const byte NoRelay = 9;
    public const byte UnknownLog = 10;
    public const byte UnknownTarget = 11;
    public const byte UnknownItemTarget = 12;
}

/// <summary>
/// An admin query job (AQ_Base, AQBase.cpp; vftable 0x780754): a request of the service manager
/// console (SMC) that the main process reads from a relayed message (<see cref="ReadRequest"/>),
/// runs on the shard overlap task (task 0x0100000A) and answers with a massive message (opcode
/// 0x80xx) through the main process. A request that cannot be read is answered by
/// <see cref="OnInitFailed"/> (see <see cref="ShardMainProcess"/> StartAdminQueryJob).
/// The request reading, the response and the answers of AQ_Base are ported (wave 3a); the
/// Execute of a job class that is not ported yet stays a neutral placeholder.
/// </summary>
public abstract class AdminQueryJob : OverlapJobLocal
{
    /// <summary>The services of the shard.</summary>
    protected ShardServices Services { get; private set; } = null!;

    /// <summary>+20 AQ_RESULT_* (2 by default).</summary>
    public byte Result { get; set; } = AdminQueryResults.Failed;
    /// <summary>+24 the session of the request.</summary>
    public uint SessionID { get; set; }
    /// <summary>+28 the relay ID of the request.</summary>
    public uint RelayID { get; set; }
    /// <summary>+2C the request ID.</summary>
    public uint RequestID { get; set; }
    /// <summary>+30 the operator text.</summary>
    public string Operator { get; set; } = string.Empty;
    /// <summary>+4C the response.</summary>
    public MassiveMsg? Response { get; set; }

    /// <summary>Not in the original: receives the response instead of the console (tests).</summary>
    internal Action<MassiveMsg>? ResponseSink { get; set; }

    /// <summary>AQ_X::Alloc: a job with an overlap job ID, owned by the main process task.</summary>
    public static T Create<T>(ShardServices services) where T : AdminQueryJob, new()
    {
        T job = new() { Services = services };
        job.AcquireId();
        job.Init(services.HasMain ? services.Main.Owner : null);
        return job;
    }

    /// <summary>vf05 (0x69bb10): nothing to prepare.</summary>
    public override bool Prepare() => true;

    /// <summary>The query (Execute of the job class).</summary>
    public override bool Execute()
    {
        // TODO(wave 3: the Execute of the AQ class)
        return false;
    }

    /// <summary>
    /// vf03 (AQ_JOB_PARTS ReturnToPool with AQ_Base::ReleaseId 0x4865d0): the ID released and the
    /// request reset (result 2, no session, no relay, no response).
    /// </summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Result = AdminQueryResults.Failed;
        SessionID = 0;
        RelayID = 0;
        Response?.ReleaseMsgs();
        Response = null;
    }

    /// <summary>AQ_Base::BeginResponse (0x4866b0): a new response with the opcode (an existing one asserts and is dropped).</summary>
    public void BeginResponse(ushort wOpcode)
    {
        if (Response != null)
        {
            Diagnostics.AssertFail("AQ_Base::BeginResponse: response exists");
            Response.ReleaseMsgs();
        }
        Response = new MassiveMsg(MassiveMode.Write) { Opcode = wOpcode };
    }

    /// <summary>AQ_Base::OnComplete (0x4866e0): sends the response to the console through the main process (none asserts).</summary>
    public override bool OnComplete()
    {
        if (Response == null)
        {
            Diagnostics.AssertFail("AQ_Base::OnComplete: no response");
            return true;
        }
        SendResponse();
        return true;
    }

    /// <summary>AQ_Base::OnFail (0x486730): appends {BYTE 2, BYTE result} and sends the response (none asserts).</summary>
    public override bool OnFail()
    {
        if (Response == null)
        {
            Diagnostics.AssertFail("AQ_Base::OnFail: no response");
            return true;
        }
        Response.WriteByte(2).WriteByte(Result);
        SendResponse();
        return true;
    }

    /// <summary>The relay answer of the response (CMainProcess::SendRelayReplyMassive); the job no longer holds it.</summary>
    private void SendResponse()
    {
        MassiveMsg response = Response!;
        Response = null;
        if (ResponseSink != null)
            ResponseSink(response);
        else if (Services.HasMain)
            Services.Main.SendRelayReplyMassive(SessionID, RelayID, response);
    }

    /// <summary>
    /// AQ_Base::ReadRequest (0x486600): the owner task (the main process), the session and relay
    /// ID of the request (none: result 8 / 9 and false), then {DWORD request ID, operator text}.
    /// The job classes read their own fields after it.
    /// </summary>
    public virtual bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (Services.HasMain)
            Init(Services.Main.Owner);
        SessionID = msg.SessionId;
        RelayID = dwRelayID;
        if (SessionID == 0)
        {
            Result = AdminQueryResults.NoSession;
            return false;
        }
        if (dwRelayID == 0)
        {
            Result = AdminQueryResults.NoRelay;
            return false;
        }
        RequestID = msg.ReadUInt32();
        Operator = msg.ReadString();
        return true;
    }

    /// <summary>AQ_Base::OnInitFailed (0x4867a0): a response of the opcode with "Failed to Init", sent as <see cref="OnFail"/>.</summary>
    public virtual bool OnInitFailed(ushort wOpcode)
    {
        BeginResponse(wOpcode);
        Response!.WriteString("Failed to Init");
        return OnFail();
    }
}

/// <summary>AQ_LogSelector (0x4001, AQLogSelector.cpp). Placeholder.</summary>
public sealed class LogSelectorQuery : AdminQueryJob;
/// <summary>AQ_CharDataSelector (0x4002, AQCharDataSelector.cpp / AQCharDataQueries.cpp). Placeholder.</summary>
public sealed class CharDataSelectorQuery : AdminQueryJob;
/// <summary>AQ_Statistics (0x4005, AQStatementJobs.cpp). Placeholder.</summary>
public sealed class StatisticsQuery : AdminQueryJob;
/// <summary>AQ_CharDataEditor (0x4007, CharDataEditor.cpp). Placeholder.</summary>
public sealed class CharDataEditorQuery : AdminQueryJob;
/// <summary>AQ_UserDataSelector (0x4008, AQStatementJobs.cpp). Placeholder.</summary>
public sealed class UserDataSelectorQuery : AdminQueryJob;
/// <summary>AQ_TrijobRanking (0x400C, AQStatementJobs.cpp). Placeholder.</summary>
public sealed class TrijobRankingQuery : AdminQueryJob;
