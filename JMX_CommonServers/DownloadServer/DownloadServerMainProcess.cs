using JmxVsro.BSNet;
using JmxVsro.DownloadServer.Clients;
using JmxVsro.DownloadServer.Patches;
using JmxVsro.ServerFramework;

namespace JmxVsro.DownloadServer;

/// <summary>
/// The DownloadServer's main process (task <see cref="ServerApp.TaskMain"/>). The framework
/// handles certification, cords and serving the files to the clients (0x6004); this class adds
/// the user limit and the patch relay from the managers.
/// </summary>
/// <remarks>All handlers run on the main task's single thread.</remarks>
public sealed class DownloadServerMainProcess(ClientSessionLimiter clients) : ServerProcessMain
{
    private PatchRelayInfo? _lastRelay;

    /// <summary>The accepted sessions and the user limit.</summary>
    public ClientSessionLimiter Clients { get; } = clients;

    /// <summary>The last patch relay (0x6305), or null before the first one. Readable from any thread.</summary>
    public PatchRelayInfo? LastRelay => Volatile.Read(ref _lastRelay);

    // Name in the framework's log lines, as in the original.
    protected override string RuntimeClassName => "CDownloadServerMainProcess";

    /// <summary>
    /// A client asks for its patch files only (0x6004); the patch relay and the answers of the
    /// GlobalManager arrive over a cord.
    /// </summary>
    protected override bool IsClientRequestAllowed(ushort opcode) => opcode == FrameworkOpcodes.FileReq;

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandleMassive(PatchOpcodes.ModuleVersionAck, OnModuleVersionData);
        HandleMassive(PatchOpcodes.PatchRelayReq, OnPatchRelayRequest);
        HandleRelayedPacket(PatchOpcodes.PatchDoneReq, OnPatchDone);
    }

    // ---------------------------------------------------------------------------------------
    // Sessions

    // The original closed a session above USER_LIMIT here as well (only accepted sessions count:
    // fix DL-002 of the C++ rewrite).
    protected override bool CanAcceptSession(uint sessionId) => Clients.TryAdmit(sessionId);

    protected override void OnSessionClosed(uint sessionId)
    {
        Clients.Release(sessionId);
        base.OnSessionClosed(sessionId);
    }

    /// <summary>
    /// A cord is up: its session is a server, not a client. When the peer is the GlobalManager,
    /// the patch data is dropped and the GlobalManager is asked for it again (0x6306).
    /// </summary>
    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
        Clients.Release(cord.SessionId);
        RequestPatchDataIfGlobalManager(cord, peer);
    }

    // A failed transfer is handled by the framework (it empties the queue and closes the
    // session); the original did nothing more here.
    protected override void OnFileFailed(uint sessionId)
    {
    }

    // ---------------------------------------------------------------------------------------
    // Patch data

    /// <summary>0xA306: the module versions and patch files of the DivisionManager replace the current ones.</summary>
    private void OnModuleVersionData(MassiveMsg msg)
    {
        ModuleVersionData? data = PatchMessages.ReadModuleVersionAck(msg);
        if (data is null)
        {
            Log.Fatal("cannot retrieve module version data from divisionmanager");
            return;
        }

        ModuleVersion.FreeAllData();
        ModuleVersion.StoreAndIndexLists(data.Files, data.Modules);
        Log.Notify("retrieve module version data from divisionmanager");
    }

    /// <summary>
    /// 0x6305: the patch files replace the current ones, 0xA305 answers, then the files are
    /// fetched from the sending session into download_files\&lt;folder&gt;.
    /// </summary>
    private void OnPatchRelayRequest(MassiveMsg msg)
    {
        ModuleVersion.FreeAllData();
        PatchFileList relay = PatchMessages.ReadPatchRelayRequest(msg);
        ModuleVersion.StoreAndIndexLists(relay.Files, []);

        Engine.SendMsg(msg.SessionId, PatchMessages.CreatePatchRelayAck());
        Volatile.Write(ref _lastRelay, new PatchRelayInfo(relay.Files.Count, relay.FolderName, DateTime.Now));

        if (relay.Files.Count == 0)
        {
            Log.Notify("start patch relay : 0 files, nothing to fetch");
            return;
        }

        // Not in the original (it ignored the result): a relay that cannot start is reported.
        if (!FileTransMgr.BuildRecvQueueAndStart(msg.SessionId, relay.FolderName, relay.Files))
            Log.Fatal($"cannot start patch relay : {relay.Files.Count} files into {relay.FolderName}");
        Log.Notify($"start patch relay : {relay.Files.Count}");
    }

    /// <summary>0x6308 (relayed): the patch is prepared; client sessions and open files are closed, 0xA309 answers.</summary>
    private void OnPatchDone(Msg msg, uint relayId)
    {
        Engine.CleanupDisconnectedSessions();
        Engine.CloseAllFiles();
        SendRelayReply(msg.SessionId, relayId, PatchMessages.CreatePatchDoneAck());
        Log.Notify("preparing patch is completed !!!");
    }
}

/// <summary>A patch relay: how many files, the folder they go to, and when it started.</summary>
public sealed record PatchRelayInfo(int FileCount, string FolderName, DateTime StartedAt);
