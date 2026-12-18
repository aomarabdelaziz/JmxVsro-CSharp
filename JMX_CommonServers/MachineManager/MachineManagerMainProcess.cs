using OpenVSRO.BSNet;
using OpenVSRO.MachineManager.Performance;
using OpenVSRO.MachineManager.Processes;
using OpenVSRO.MachineManager.Protocol;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.MachineManager;

/// <summary>
/// The MachineManager's main process (task <see cref="ServerApp.TaskMain"/>). The GlobalManager
/// relays the requests; the answers go back with <see cref="ServerProcessBase.SendRelayReply"/>.
/// </summary>
/// <remarks>
/// Starting and stopping modules runs on <see cref="Operations"/> (a worker, one operation at a
/// time); the answer is sent from this process's thread once the operation is done.
/// </remarks>
public sealed class MachineManagerMainProcess(ModuleProcessManager processes, PerformanceSampler sampler)
    : ServerProcessMain
{
    public ModuleProcessManager Processes { get; } = processes;
    public PerformanceSampler Sampler { get; } = sampler;
    public ModuleOperationQueue Operations { get; } = new();

    // Name in the framework's log lines, as in the original.
    protected override string RuntimeClassName => "CMachineManagerMainProcess";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandleRelayedPacket(MachineOpcodes.StartProcessReq, OnStartProcessRequest);
        HandleRelayedPacket(MachineOpcodes.StopProcessReq, OnStopProcessRequest);
        HandleRelayedPacket(MachineOpcodes.PerformanceReq, OnPerformanceRequest);
    }

    // ---------------------------------------------------------------------------------------
    // Requests of the GlobalManager

    /// <summary>0x6301 {BYTE module ID}: (re)starts the module; a running instance is stopped first.</summary>
    private void OnStartProcessRequest(Msg msg, uint relayId)
    {
        byte moduleId = msg.ReadByte();
        uint session = msg.SessionId;
        if (!TryFindModule(moduleId, out string module, out ProcessError error))
        {
            SendRelayReply(session, relayId, MachineMessages.CreateStartAck(error));
            return;
        }

        RunOperation(
            () => (Result: Processes.Restart(module, out string? path), Path: path),
            outcome =>
            {
                ProcessError? failure = outcome.Result switch
                {
                    RestartResult.Started => null,
                    RestartResult.CannotPrepare => LogFailure($"cannot prepare module restart : {module}"),
                    _ => LogFailure($"invalid path : {outcome.Path}"),
                };
                SendRelayReply(session, relayId, MachineMessages.CreateStartAck(failure));
            });
    }

    /// <summary>0x6302 {BYTE module ID}: stops the running module.</summary>
    private void OnStopProcessRequest(Msg msg, uint relayId)
    {
        byte moduleId = msg.ReadByte();
        uint session = msg.SessionId;
        if (!TryFindModule(moduleId, out string module, out ProcessError error))
        {
            SendRelayReply(session, relayId, MachineMessages.CreateStopAck(error));
            return;
        }

        RunOperation(
            () => Processes.Stop(module),
            result => SendRelayReply(session, relayId, MachineMessages.CreateStopAck(
                result == StopResult.Stopped ? null : ProcessError.ProcessFailed)));
    }

    /// <summary>0x6304: takes a sample of the counters and answers with them.</summary>
    private void OnPerformanceRequest(Msg msg, uint relayId)
    {
        MachineCounters counters = Sampler.Collect();
        SendRelayReply(msg.SessionId, relayId, MachineMessages.CreatePerformanceAck(counters));
    }

    // ---------------------------------------------------------------------------------------
    // Module window

    /// <summary>Starts the module's program from the window, in turn with the other operations.</summary>
    public Task<bool> StartFromWindowAsync(string path) => Operations.Enqueue(() => Processes.Start(path));

    /// <summary>Stops the module from the window, in turn with the other operations.</summary>
    public Task<bool> StopFromWindowAsync(string module) => Operations.Enqueue(() => Processes.TryStop(module));

    // ---------------------------------------------------------------------------------------

    // The module of the request; without one the error of the answer.
    private static bool TryFindModule(byte moduleId, out string module, out ProcessError error)
    {
        module = string.Empty;
        if (ServerArch.SelfBody is null)
        {
            error = ProcessError.NotCertified;
            return false;
        }
        if (ServerArch.FindModuleById(moduleId) is not { } found)
        {
            error = ProcessError.UnknownModule;
            return false;
        }
        module = found.Name;
        error = default;
        return true;
    }

    // Runs the operation on the worker and hands its result to onDone on this process's thread.
    private void RunOperation<T>(Func<T> operation, Action<T> onDone) =>
        Operations.Enqueue(operation).ContinueWith(
            done => PostToProcess(() => onDone(done.Result)),
            TaskScheduler.Default);

    private static ProcessError LogFailure(string text)
    {
        Log.Fatal(text);
        return ProcessError.ProcessFailed;
    }
}
