namespace OpenVSRO.ShardManager.Maintenance;

/// <summary>
/// The silk history requests, one at a time (COneByOneProcessor, OneByOneProcessor.cpp; task
/// 0x0100000E). The main process posts 0x791F (a request) and 0xB91F (a result) into its queue.
/// Placeholder of wave 2: the message loop of <see cref="ServerProcessBase"/>.
/// </summary>
public sealed class OneByOneProcessor(ShardServices services) : ServerProcessBase
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    protected override string RuntimeClassName => "COneByOneProcessor";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        // TODO(wave 3: OneByOneProcessor.cpp / OneByOneProcessorMain.cpp handlers 0x791F, 0xB91F)
    }

    /// <summary>
    /// COneByOneProcessor::PostMsg (0x413e90): the message into the queue of the processor's task
    /// (the processor owns it even when the queue refuses it).
    /// </summary>
    public void PostMsg(Msg msg) => Owner?.Queue.Push(msg);

    /// <summary>COneByOneProcessor::NotifyRelayFailure: the 0x631A relay of the ticket failed (CMainProcess::OnRelayFailed).</summary>
    public void NotifyRelayFailure(uint dwTicket)
    {
        // TODO(wave 3: OneByOneProcessor.cpp::COneByOneProcessor::NotifyRelayFailure)
    }
}
