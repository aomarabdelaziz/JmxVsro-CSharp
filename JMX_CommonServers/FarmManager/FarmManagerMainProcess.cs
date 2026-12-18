using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.FarmManager;

/// <summary>
/// The FarmManager's main process (task <see cref="ServerApp.TaskMain"/>): the framework's
/// packets (it has none of its own) and the UDP ping service of the clients.
/// </summary>
public sealed class FarmManagerMainProcess : ServerProcessMain
{
    /// <summary>The clients' UDP pings (port 15850). Read by the module window.</summary>
    public UdpPingServer UdpPing { get; } = new();

    // Name in the framework's log lines, as in the original.
    protected override string RuntimeClassName => "CFarmManagerMainProcess";

    /// <summary>Opens the UDP ping socket (answering starts in <see cref="Run"/>), then the base initialisation.</summary>
    public override bool Initialize(ProcessTask owner, object? param)
    {
        UdpPing.Open(string.Empty, UdpPingServer.Port2007);
        return base.Initialize(owner, param);
    }

    /// <summary>Starts answering the pings, then runs the message loop.</summary>
    public override void Run(ProcessTask task, int index)
    {
        if (UdpPing.Resume())
            Log.Notify("UDP Ping Service was Started!");
        else
            Log.Fatal("Failed To Start UDP Ping Service!");
        base.Run(task, index);
    }

    public override void SignalStop()
    {
        UdpPing.Stop();
        base.SignalStop();
    }

    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer) =>
        RequestPatchDataIfGlobalManager(cord, peer);
}
