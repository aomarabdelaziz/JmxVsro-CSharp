using OpenVSRO.ShardManager.Admin;

namespace OpenVSRO.ShardManager;

// The admin query jobs of the SMC (MainProcessRelay.cpp: 0x4001 .. 0x401F, UserCertifier_AllocJob_*;
// MainProcessServer.cpp: 0x4019 .. 0x4023).
public sealed partial class ShardMainProcess
{
    /// <summary>
    /// CMainProcess::StartAdminQueryJob: the job reads the request and runs on the shard overlap
    /// task; a request it cannot read is answered with opcode + 0x4000 (OnInitFailed) and the job
    /// released.
    /// </summary>
    private void StartAdminQueryJob<T>(ushort wOpcode, Msg msg, uint dwRelayID) where T : AdminQueryJob, new()
    {
        T job = AdminQueryJob.Create<T>(_services);
        if (job.ReadRequest(msg, dwRelayID))
        {
            PostShardOverlapJob(job);
            return;
        }
        job.OnInitFailed((ushort)(wOpcode + 0x4000));
        job.ReturnToPool();
    }

    /// <summary>CMainProcess::PostAdminQueryJob: the jobs 0x4019 .. 0x4023; a request that cannot be read only releases the job.</summary>
    private void PostAdminQueryJob(AdminQueryJob job, bool bRequestRead)
    {
        if (!bRequestRead)
        {
            job.ReturnToPool();
            return;
        }
        PostShardOverlapJob(job);
    }

    /// <summary>0x4019: AQ_ScheduleInit.</summary>
    private void OnMsg_4019(Msg msg, uint dwRelayID, uint dwContext)
    {
        ScheduleInitQuery job = AdminQueryJob.Create<ScheduleInitQuery>(_services);
        PostAdminQueryJob(job, job.ReadRequestParam(msg, dwRelayID, msg.SessionId));
    }

    /// <summary>0x401A: AQ_ScheduleDefine.</summary>
    private void OnMsg_401A(Msg msg, uint dwRelayID, uint dwContext)
    {
        ScheduleDefineQuery job = AdminQueryJob.Create<ScheduleDefineQuery>(_services);
        PostAdminQueryJob(job, job.ReadRequestDefine(msg, dwRelayID, msg.SessionId));
    }

    /// <summary>0x401B: AQ_ScheduleChange.</summary>
    private void OnMsg_401B(Msg msg, uint dwRelayID, uint dwContext)
    {
        ScheduleChangeQuery job = AdminQueryJob.Create<ScheduleChangeQuery>(_services);
        PostAdminQueryJob(job, job.ReadRequestChange(msg, dwRelayID));
    }

    /// <summary>0x4020: AQ_ScheduleLog.</summary>
    private void OnMsg_4020(Msg msg, uint dwRelayID, uint dwContext)
    {
        ScheduleLogQuery job = AdminQueryJob.Create<ScheduleLogQuery>(_services);
        PostAdminQueryJob(job, job.ReadRequestRange(msg, dwRelayID));
    }

    /// <summary>0x4022: AQ_StandardShardScheduleInfo.</summary>
    private void OnMsg_4022(Msg msg, uint dwRelayID, uint dwContext)
    {
        StandardShardScheduleInfoQuery job = AdminQueryJob.Create<StandardShardScheduleInfoQuery>(_services);
        PostAdminQueryJob(job, job.ReadRequestParam(msg, dwRelayID, msg.SessionId));
    }

    /// <summary>0x4023 (massive): AQ_ScheduleChangeStandardShard.</summary>
    private void OnMsg_4023(MassiveMsg massive, uint dwRelayID)
    {
        ScheduleChangeStandardShardQuery job = AdminQueryJob.Create<ScheduleChangeStandardShardQuery>(_services);
        PostAdminQueryJob(job, job.ReadRequestList(massive, dwRelayID, massive.SessionId));
    }
}
