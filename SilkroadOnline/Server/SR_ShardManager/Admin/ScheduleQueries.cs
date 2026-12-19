namespace OpenVSRO.ShardManager.Admin;

/// <summary>AQ_ScheduleInit (0x4019, AQScheduleJobs.cpp). Placeholder.</summary>
public sealed class ScheduleInitQuery : AdminQueryJob
{
    /// <summary>AQ_ScheduleInit::ReadRequestParam: false releases the job without an answer.</summary>
    public bool ReadRequestParam(Msg msg, uint dwRelayID, uint dwSessionID)
    {
        // TODO(wave 3: AQScheduleJobs.cpp::AQ_ScheduleInit::ReadRequestParam)
        msg.SkipRemaining();
        return false;
    }
}

/// <summary>AQ_ScheduleDefine (0x401A, AQScheduleJobs.cpp). Placeholder.</summary>
public sealed class ScheduleDefineQuery : AdminQueryJob
{
    /// <summary>AQ_ScheduleDefine::ReadRequestDefine.</summary>
    public bool ReadRequestDefine(Msg msg, uint dwRelayID, uint dwSessionID)
    {
        // TODO(wave 3: AQScheduleJobs.cpp::AQ_ScheduleDefine::ReadRequestDefine)
        msg.SkipRemaining();
        return false;
    }
}

/// <summary>AQ_ScheduleChange (0x401B, AQScheduleJobs.cpp). Placeholder.</summary>
public sealed class ScheduleChangeQuery : AdminQueryJob
{
    /// <summary>AQ_ScheduleChange::ReadRequestChange.</summary>
    public bool ReadRequestChange(Msg msg, uint dwRelayID)
    {
        // TODO(wave 3: AQScheduleJobs.cpp::AQ_ScheduleChange::ReadRequestChange)
        msg.SkipRemaining();
        return false;
    }
}

/// <summary>AQ_ScheduleLog (0x4020, AQScheduleJobs.cpp). Placeholder.</summary>
public sealed class ScheduleLogQuery : AdminQueryJob
{
    /// <summary>AQ_ScheduleLog::ReadRequestRange.</summary>
    public bool ReadRequestRange(Msg msg, uint dwRelayID)
    {
        // TODO(wave 3: AQScheduleJobs.cpp::AQ_ScheduleLog::ReadRequestRange)
        msg.SkipRemaining();
        return false;
    }
}

/// <summary>AQ_StandardShardScheduleInfo (0x4022, AQScheduleJobs.cpp). Placeholder.</summary>
public sealed class StandardShardScheduleInfoQuery : AdminQueryJob
{
    /// <summary>AQ_StandardShardScheduleInfo::ReadRequestParam.</summary>
    public bool ReadRequestParam(Msg msg, uint dwRelayID, uint dwSessionID)
    {
        // TODO(wave 3: AQScheduleJobs.cpp::AQ_StandardShardScheduleInfo::ReadRequestParam)
        msg.SkipRemaining();
        return false;
    }
}

/// <summary>AQ_ScheduleChangeStandardShard (0x4023 massive, AQScheduleJobs.cpp). Placeholder.</summary>
public sealed class ScheduleChangeStandardShardQuery : AdminQueryJob
{
    /// <summary>AQ_ScheduleChangeStandardShard::ReadRequestList (the session: m_dw36 of the massive message).</summary>
    public bool ReadRequestList(MassiveMsg massive, uint dwRelayID, uint dwSessionID)
    {
        // TODO(wave 3: AQScheduleJobs.cpp::AQ_ScheduleChangeStandardShard::ReadRequestList)
        return false;
    }
}

/// <summary>The server event log query (AQ_ServerEventLog, AQServerEvent.cpp). Placeholder.</summary>
public static class ServerEventLogQuery
{
    /// <summary>AQ_ServerEventLog_HandleRequest (0x4018): the whole request handling.</summary>
    public static void HandleRequest(ShardServices services, Msg msg, uint dwRelayID)
    {
        // TODO(wave 3: AQServerEvent.cpp::AQ_ServerEventLog_HandleRequest)
        msg.SkipRemaining();
    }
}
