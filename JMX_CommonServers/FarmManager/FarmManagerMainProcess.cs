using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.FarmManager;

// Main process of FarmManager (task TaskMain): the framework packets and the UDP ping echo
// service. No packets of its own.
public sealed class FarmManagerMainProcess : ServerProcessMain
{
    public const ushort MsgPatchReset = 0x6306;    // to the GlobalManager when the cord is up

    private readonly UdpPingServer _udpPing = new();

    // The UDP ping echo service (read by the window).
    public UdpPingServer UdpPing => _udpPing;

    protected override string RuntimeClassName => "CFarmManagerMainProcess";

    // Opens the UDP ping service (not started yet), then the base initialisation.
    public override bool Initialize(ProcessTask owner, object? param)
    {
        _udpPing.Open(string.Empty, UdpPingServer.Port2007);
        return base.Initialize(owner, param);
    }

    // Starts the UDP ping service and logs the result, then runs the message loop.
    public override void Run(ProcessTask task, int nIndex)
    {
        if (_udpPing.Resume())
            Log.Printf(0, "UDP Ping Service was Started!");
        else
            Log.Printf(0x2000000, "Failed To Start UDP Ping Service!");
        base.Run(task, nIndex);
    }

    public override void SignalStop()
    {
        _udpPing.Stop();
        base.SignalStop();
    }

    // The cord to the GlobalManager is up: the patch file data is dropped and 0x6306 asks the
    // GlobalManager for it again.
    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
        if (peer == null || peer.Module != ServerArch.FindModuleByName("GlobalManager"))
            return;
        ModuleVersion.FreeAllData();
        Engine.SendMsg(cord.SessionId, new Msg(MsgPatchReset));
    }
}
