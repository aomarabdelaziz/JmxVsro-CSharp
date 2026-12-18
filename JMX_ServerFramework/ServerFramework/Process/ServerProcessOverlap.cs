using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>
/// Runs the local overlap jobs (task <see cref="ServerApp.TaskOverlap"/>); keeps running after
/// the stop flag until its queue stops (CServerProcessOverlap).
/// </summary>
public class ServerProcessOverlap : ServerProcessBase
{
    protected override string RuntimeClassName => "CServerProcessOverlap";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandlePacket(MsgOverlapJobReq, RunJob);
        RunAfterStop = true;
    }

    /// <summary>0x6009 {job}: Prepare and Execute (states 1, 2, 3), then 0xA009 {job ID} to the job's owner.</summary>
    private void RunJob(Msg msg)
    {
        if (msg.Attachment is not OverlapJobLocal job)
        {
            Log.Fatal("local overlap job pointer is null !!!");
            return;
        }
        if (job.Owner == null)
        {
            Log.Fatal("local overlap job's owner task is null !!!! overlap job may be leak");
            return;
        }
        try
        {
            job.State = OverlapJob.StatePrepare;
            if (job.Prepare())
            {
                job.State = OverlapJob.StateExecute;
                if (job.Execute())
                    job.State = OverlapJob.StateDone;
            }
        }
        catch (Exception e)
        {
            Log.Fatal($"local overlap job exception!! : {RuntimeClassName} : {e.Message}");
        }
        PostAnswer(job);
    }

    /// <summary>Only the owner may remove the job and invoke its callbacks: the answer goes to its queue.</summary>
    private static void PostAnswer(OverlapJobLocal job)
    {
        Msg ack = new Msg(MsgOverlapJobAck).WriteUInt32(job.Id);
        if (job.Owner == null || !job.Owner.Queue.Push(ack))
            Log.Fatal($"Cannot queue local overlap job acknowledgement {job.Id}");
    }
}
