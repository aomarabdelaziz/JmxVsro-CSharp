using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.DownloadServer;

// Main process of DownloadServer (task TaskMain): the framework packets, the session limit and
// the patch relay from the GlobalManager.
public sealed class DownloadServerMainProcess : ServerProcessMain
{
    public const ushort MsgModuleVersionAck = 0xA306;  // massive, from the DivisionManager
    public const ushort MsgPatchRelayReq = 0x6305;     // massive: WORD n, n * ModuleVersionFile
    public const ushort MsgPatchRelayAck = 0xA305;     // BYTE 1
    public const ushort MsgPatchReset = 0x6306;        // to the GlobalManager when the cord is up
    public const ushort MsgPatchDoneReq = 0x6308;      // relayed
    public const ushort MsgPatchDoneAck = 0xA309;      // BYTE 1

    // Accepted client sessions (all callbacks run on the main task's single thread).
    private readonly HashSet<uint> _clientSessions = [];

    // Accepted client sessions now (read by the window).
    public int ClientCount => _clientSessions.Count;

    // Files of the last 0x6305.
    public ushort PatchFileCount { get; private set; }

    protected override string RuntimeClassName => "CDownloadServerMainProcess";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(MsgModuleVersionAck, OnMsg_A306);
        RegisterHandler(MsgPatchRelayReq, OnMsg_6305);
        RegisterHandler(MsgPatchDoneReq, OnMsg_6308);
    }

    // With a USER_LIMIT, an accepted session that makes the client count exceed it is closed
    // instead of being set up. Only accepted clients count (fix DL-002 of the C++ rewrite).
    protected override void OnSessionCreated(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (DownloadServerApp.UserLimit != uint.MaxValue)
        {
            int nStart = msg!.ReadPos;
            uint dwSessionId = msg.ReadUInt32();
            uint dwRole = msg.ReadUInt32();
            if (dwRole == 0)
            {
                if (_clientSessions.Count >= DownloadServerApp.UserLimit && !_clientSessions.Contains(dwSessionId))
                {
                    Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
                    return;
                }
                _clientSessions.Add(dwSessionId);
            }
            msg.ReadPos = nStart;
        }
        base.OnSessionCreated(msg, dwRelayId, dwContext, massive);
    }

    protected override void OnSessionClosed(uint dwSessionId)
    {
        _clientSessions.Remove(dwSessionId);
        base.OnSessionClosed(dwSessionId);
    }

    // The cord to the GlobalManager is up: the patch file data is dropped and 0x6306 asks the
    // GlobalManager for it again.
    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
        _clientSessions.Remove(cord.SessionId);
        if (peer == null || peer.Module != ServerArch.FindModuleByName("GlobalManager"))
            return;
        ModuleVersion.FreeAllData();
        Engine.SendMsg(cord.SessionId, new Msg(MsgPatchReset));
    }

    protected override void OnFileFailed(uint dwSessionId)
    {
    }

    // 0xA306 (massive): BYTE result (2: failed), then the module versions and the patch files
    // of the DivisionManager, each as (record, BYTE more)... after a first BYTE more.
    private void OnMsg_A306(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte b = massive!.ReadByte();
        if (b == 2)
        {
            Log.Printf(0x2000000, "cannot retrieve module version data from divisionmanager");
            return;
        }
        List<ModuleVersionRecord> modules = [];
        List<ModuleVersionFile> files = [];
        b = massive.ReadByte();
        while (b != 0)
        {
            ModuleVersionRecord version = new();
            massive.Read(version.Raw);
            b = massive.ReadByte();
            modules.Add(version);
        }
        b = massive.ReadByte();
        while (b != 0)
        {
            ModuleVersionFile file = new();
            massive.Read(file.Raw);
            b = massive.ReadByte();
            files.Add(file);
        }
        ModuleVersion.FreeAllData();
        ModuleVersion.StoreAndIndexLists(files, modules);
        Log.Printf(0, "retrieve module version data from divisionmanager");
    }

    // 0x6305 (massive) {WORD n, n * ModuleVersionFile}: the patch files replace the module
    // version data, 0xA305 {1} answers, then the files are fetched from the sending session into
    // the directory "<module ID>_<byte 9>" of the last record.
    private void OnMsg_6305(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ModuleVersion.FreeAllData();
        List<ModuleVersionRecord> modules = [];
        List<ModuleVersionFile> files = [];
        ushort wCount = massive!.ReadUInt16();
        byte byModuleId = 0;
        byte by9 = 0;
        for (int n = wCount; n > 0; --n)
        {
            ModuleVersionFile file = new();
            massive.Read(file.Raw);
            byModuleId = file.ModuleId;
            by9 = file.B9;
            files.Add(file);
        }
        ModuleVersion.StoreAndIndexLists(files, modules);

        Msg reply = new(MsgPatchRelayAck);
        reply.WriteByte(1);
        Engine.SendMsg(massive.SessionId, reply);
        PatchFileCount = wCount;
        if (wCount == 0)
        {
            Log.Printf(0, "start patch relay : 0 files, nothing to fetch");
            return;
        }

        FileTransMgr.BuildRecvQueueAndStart(massive.SessionId, $"{byModuleId}_{by9}", files);
        Log.Printf(0, $"start patch relay : {wCount}");
    }

    // Relayed: closes the client sessions and the open files, answers 0xA309 {1}.
    private void OnMsg_6308(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Engine.CleanupDisconnectedSessions();
        Engine.CloseAllFiles();
        Msg reply = new(MsgPatchDoneAck);
        reply.WriteByte(1);
        SendRelayReply(msg!.SessionId, dwRelayId, reply);
        Log.Printf(0, "preparing patch is completed !!!");
    }
}
