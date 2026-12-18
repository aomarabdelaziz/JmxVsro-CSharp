using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>
/// The main process of a server module (CServerProcessMain, 2008 framework with the 0x631D
/// handler). Modules derive from it and override the hooks below. The parts:
/// <list type="bullet">
/// <item><c>.Certification</c>: introductions (0x2001), certification (0x6003 / 0xA003), new cords.</item>
/// <item><c>.Status</c>: body states and cord statuses (0x2005 / 0x6005), service mode, shard changes.</item>
/// <item><c>.Sessions</c>: the engine's session events (created, handshaked, closed).</item>
/// <item><c>.Massive</c>: reassembly of 0x600D messages.</item>
/// <item><c>.Files</c>: the patch file transfer (0x6004 / 0xA004, file events).</item>
/// </list>
/// </summary>
public partial class ServerProcessMain : ServerProcessBase
{
    public const ushort MsgServerStatus = FrameworkOpcodes.ServerStatus;

    /// <summary>Asks the GlobalManager for the patch file data (sent with 0x6306, no payload).</summary>
    public const ushort MsgPatchDataRequest = FrameworkOpcodes.PatchDataReq;

    protected override string RuntimeClassName => "CServerProcessMain";

    public ServerProcessMain()
    {
        UseTimer = true;
        UseOverlapJob = true;
        ServerArch.StateObserver = OnServerBodyStateChanged;
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandlePacket(SessionEvent.Connected, OnSessionCreatedEvent);
        HandlePacket(SessionEvent.Handshaked, OnSessionHandshakedEvent);
        HandlePacket(SessionEvent.Closed, OnSessionClosedEvent);
        HandlePacket(SessionEvent.FileProgress, OnFileProgressEvent);
        HandlePacket(SessionEvent.FileDone, OnFileDoneEvent);
        HandlePacket(SessionEvent.FileFailed, OnFileFailedEvent);
        HandlePacket(FrameworkOpcodes.ServerIntroduction, OnServerIntroduction);
        RegisterHandler(FrameworkOpcodes.ServerGoodbye, (msg, _, _, _) => msg?.SkipRemaining());
        HandlePacket(FrameworkOpcodes.CertificationReq, OnCertificationRequest);
        RegisterHandler(FrameworkOpcodes.CertificationAck, (_, _, _, massive) => OnCertificationAnswer(massive));
        HandlePacket(FrameworkOpcodes.FileReq, OnFileRequest);
        HandlePacket(FrameworkOpcodes.FileAck, OnFileAnswer);
        // Massive messages; a plain packet with these opcodes is left unread, as in the original.
        RegisterHandler(FrameworkOpcodes.ServerStatus, (_, _, _, massive) => OnServerStatus(massive));
        RegisterHandler(FrameworkOpcodes.ServerStatusQuery, (_, _, _, massive) => OnServerStatusQuery(massive));
        RegisterHandler(FrameworkOpcodes.Unused6006, (_, _, _, _) => { });
        RegisterHandler(FrameworkOpcodes.UnusedA006, (_, _, _, _) => { });
        HandleRelayedPacket(FrameworkOpcodes.PingReq, OnPing);
        HandleRelayedPacket(FrameworkOpcodes.ModeChangeReq, OnModeChange);
        HandlePacket(FrameworkOpcodes.Massive, OnMassivePart);
        HandlePacket(FrameworkOpcodes.ShardChanged, OnShardChanged);
        // The 2007 framework (FarmManager 0x402500) has no 0x631D handler.
        if (!ServerGlobals.Framework2007)
            RegisterHandler(FrameworkOpcodes.SetState7, (_, _, _, _) => ServerApp.Current!.SetServerState(ServerState.State7));
    }

    // -------------------------------------------------------------------------------------------
    // Hooks

    /// <summary>A cord to a peer server came up (it introduced itself, or the certification answer arrived).</summary>
    protected virtual void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
    }

    /// <summary>The session of a cord was lost; the relays through it have failed already.</summary>
    protected virtual void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
    }

    /// <summary>Any body's state was set (also without a change).</summary>
    protected virtual void OnServerBodyStateChanged(ServerBody body, int nOldState)
    {
    }

    /// <summary>A session that is not a cord was closed (a client).</summary>
    protected virtual void OnSessionClosed(uint dwSessionId)
    {
    }

    /// <summary>
    /// Called for every accepted session (clients and servers that connect to this one) before
    /// the handshake starts. Returning false closes the session at once (e.g. a user limit).
    /// </summary>
    protected virtual bool CanAcceptSession(uint sessionId) => true;

    /// <summary>
    /// 0 when the service mode change is allowed: mode 1 (running) from standby with every cord
    /// connected, mode 2 (standby) from running; 3 otherwise.
    /// </summary>
    protected virtual byte CheckModeChange(byte byMode)
    {
        ServerBody self = ServerArch.SelfBody!;
        if (byMode == 1 && self.State == ServerState.Standby)
        {
            ServerArch.CountCordsForBody(self.Id, out uint nCords, out uint nConnected);
            return nCords == nConnected ? (byte)0 : (byte)3;
        }
        return byMode == 2 && self.State == ServerState.Running ? (byte)0 : (byte)3;
    }

    protected virtual void OnFileProgress(uint dwSessionId, uint dwBytes)
    {
    }

    protected virtual void OnFileDone(uint dwSessionId, uint dwParam)
    {
    }

    protected virtual void OnFileFailed(uint dwSessionId)
    {
    }

    /// <summary>
    /// For the modules that serve patch files to clients (DownloadServer, FarmManager): when the
    /// cord to the GlobalManager comes up, the patch file data is dropped and asked for again
    /// (0x6306); the GlobalManager answers with the new lists. False for any other peer.
    /// </summary>
    protected bool RequestPatchDataIfGlobalManager(ServerCord cord, ServerBody? peer)
    {
        if (peer is null || peer.Module != ServerArch.FindModuleByName("GlobalManager"))
            return false;
        ModuleVersion.FreeAllData();
        Engine.SendMsg(cord.SessionId, new Msg(MsgPatchDataRequest));
        return true;
    }
}
