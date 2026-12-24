using JmxVsro.BSNet;
using JmxVsro.GlobalManager.Jobs.Smc;
using JmxVsro.ServerFramework;

namespace JmxVsro.GlobalManager.Smc;

// Patches.
//  1. Prepare (0x7104): every DownloadServer and every GatewayServer in service confirms 0x6308,
//     then a job sends the latest version and files of the module to the SMC.
//  2. Upload (0x7100): the module version and its file list; the files are fetched from the SMC
//     with the framework's file transfer.
//  3. Deliver: the DownloadServers get the file list (0x6305) and fetch the files from here.
//  4. When every DownloadServer has every file, the patch is recorded and the GatewayServers and
//     DownloadServers get the new versions. The SMC sees the progress as 0x3101 / 0x3102.
public sealed partial class ServiceManager
{
    /// <summary>An uploaded patch on its way to the DownloadServers.</summary>
    private sealed class PatchUpload
    {
        public PatchStep Step = PatchStep.None;
        public SmcConsole? Uploader;
        public ModuleVersionRecord Module = new();
        public ushort FileCount;
        public ushort FilesLeft;        // files the SMC still sends
        public readonly Dictionary<uint, PatchTarget> Targets = [];     // by session

        public void Reset()
        {
            Step = PatchStep.None;
            Uploader = null;
            FileCount = 0;
            FilesLeft = 0;
            Targets.Clear();
        }
    }

    /// <summary>A patch preparation waiting for the front servers.</summary>
    private sealed class PatchPreparation
    {
        public bool IsActive;
        public uint SessionId;          // the SMC
        public byte ModuleId;
        public byte ContentId;
        public readonly HashSet<ushort> WaitingBodies = [];

        public void Reset()
        {
            IsActive = false;
            WaitingBodies.Clear();
        }
    }

    private readonly object _patchSync = new();
    private readonly PatchUpload _upload = new();
    private readonly PatchPreparation _preparation = new();

    private void RegisterPatchHandlers()
    {
        OnMassiveRequest(0x7100, OnUploadPatch);
        OnAnswer(0xA305, OnPatchRelayAnswer);
        OnRequest(0x7104, OnPreparePatch);
        // 0xA309 as in the original (upstream fix 704be1cb): the DownloadServers and GatewayServers
        // answer 0x6308 with it. Registered as 0xA308, the answers were passed on and dropped.
        OnRequest(0xA309, OnPreparePatchAnswer);
    }

    /// <summary>The patch work (for the module window).</summary>
    public PatchStatus GetPatchStatus()
    {
        lock (_patchSync)
        {
            return new PatchStatus(_upload.Step, _upload.Uploader?.Account, _upload.Module.ModuleId, _upload.FilesLeft,
                _upload.FileCount, _upload.Targets.Count, _upload.Targets.Values.Count(t => t.Sent),
                _preparation.IsActive, _preparation.ModuleId, _preparation.WaitingBodies.Count);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Upload

    /// <summary>0x7100 (massive) {MODULE_VERSION, WORD count, count × MODULE_VERSION_FILE}: the upload.</summary>
    private void OnUploadPatch(MassiveMsg msg)
    {
        uint sessionId = msg.SessionId;
        if (_upload.Step != PatchStep.None)
        {
            SendPatchBusy(sessionId);
            return;
        }
        if (FindConsole(sessionId) is not { } uploader)
            return;

        ModuleVersion.FreeAllData();
        ModuleVersionRecord module = new();
        msg.Read(module.Raw);
        ushort count = msg.ReadUInt16();
        List<ModuleVersionFile> files = new(count);
        for (int i = 0; i < count; i++)
        {
            ModuleVersionFile file = new();
            msg.Read(file.Raw);
            files.Add(file);
        }
        ModuleVersion.StoreAndIndexLists(files, []);

        lock (_patchSync)
        {
            _upload.Module = module;
            _upload.FileCount = count;
            _upload.FilesLeft = count;
            _upload.Uploader = uploader;
            _upload.Step = PatchStep.Receiving;
        }
        Send(sessionId, new Msg(0xB100).WriteByte(1));
        if (!FileTransMgr.BuildRecvQueueAndStart(sessionId, $"{module.ModuleId}_{module.Raw[5]}", files))
            OnFileFailed();
    }

    /// <summary>0x3103 {1}: another patch is in progress.</summary>
    private static void SendPatchBusy(uint sessionId) => Send(sessionId, new Msg(0x3103).WriteByte(1));

    /// <summary>0xA305 {BYTE result} of a DownloadServer: 2 cancels the upload.</summary>
    private void OnPatchRelayAnswer(Msg msg, uint context)
    {
        if (_upload.Step == PatchStep.None || _upload.Uploader is null)
            return;
        if (msg.ReadByte() == 2)
            CancelPatchUpload();
    }

    private void CancelPatchUpload()
    {
        FileTransMgr.ClearPendingFiles();
        lock (_patchSync)
            _upload.Reset();
        ModuleVersion.FreeAllData();
        Log.Warning("patch upload is canceled");
    }

    // Progress to the uploading SMC (the original passed the session as the encryption flag).
    private static void SendPatchProgress(SmcConsole uploader, ushort opcode, byte step, byte result, PatchTarget? target = null)
    {
        Msg msg = new Msg(opcode, uploader.SessionId != 0).WriteByte(step).WriteByte(result);
        if (target is not null)
            msg.WriteUInt16(target.Body.Id).WriteUInt16(target.FilesLeft);
        Send(uploader.SessionId, msg);
    }

    /// <summary>
    /// The DownloadServers in service get the file list (0x6305); false when one is not in
    /// service or not connected, or there is none.
    /// </summary>
    private bool DeliverToDownloadServers()
    {
        lock (_patchSync)
        {
            _upload.Step = PatchStep.Delivering;
            CertModule? download = ServerArch.FindModuleByName("DownloadServer");
            foreach (ServerBody body in ServerArch.Bodies ?? [])
            {
                if (body.Module != download)
                    continue;
                if (body.State != 5 || ServerArch.FindRoute(body.Id) is not { SessionId: not 0 } cord)
                    return false;
                _upload.Targets.TryAdd(cord.SessionId, new PatchTarget(body, cord.SessionId, _upload.FileCount));
            }
            if (_upload.Targets.Count == 0)
                return false;
        }

        List<ModuleVersionFile> files = ModuleVersion.Files ?? [];
        foreach (PatchTarget target in _upload.Targets.Values)
        {
            MassiveMsg list = SmcReply.NewMassive(0x6305).WriteUInt16((ushort)files.Count);
            foreach (ModuleVersionFile file in files)
                list.Write(file.Raw);
            list.SendTo(target.SessionId, false);
            target.Sent = true;
        }
        return true;
    }

    /// <summary>A file transfer finished: a file of the SMC arrived, or a DownloadServer has one.</summary>
    public void OnFileDone(uint sessionId)
    {
        if (_upload.Uploader is not { } uploader)
            return;
        if (_upload.Step == PatchStep.Receiving)
        {
            if (sessionId != uploader.SessionId || _upload.FilesLeft == 0)
                return;
            lock (_patchSync)
                _upload.FilesLeft--;
            if (_upload.FilesLeft != 0)
                return;
            FileTransMgr.ClearPendingFiles();
            SendPatchProgress(uploader, 0x3101, 1, 1);
            if (DeliverToDownloadServers())
                return;
            SendPatchProgress(uploader, 0x3102, 2, 1);
            CancelPatchUpload();
            return;
        }
        if (_upload.Step != PatchStep.Delivering)
            return;

        if (!_upload.Targets.TryGetValue(sessionId, out PatchTarget? target) || target.FilesLeft == 0)
            return;
        lock (_patchSync)
            target.FilesLeft--;
        if (_upload.Targets.Values.Any(t => t.FilesLeft > 0))
        {
            SendPatchProgress(uploader, 0x3101, 1, 2, target);
            return;
        }

        // Every DownloadServer has the patch: record it, and send the new versions to them.
        SendPatchProgress(uploader, 0x3101, 2, 1);
        PostJob(RecordPatchJob.Create(Task, _upload.Module, ModuleVersion.Files, uploader.SessionId));
        foreach (PatchTarget delivered in _upload.Targets.Values)
            PostJob(SendModuleVersionsJob.Create(Task, delivered.SessionId));
        lock (_patchSync)
            _upload.Reset();
    }

    /// <summary>A file transfer failed: the upload is canceled.</summary>
    public void OnFileFailed()
    {
        if (_upload.Uploader is not { } uploader)
            return;
        SendPatchProgress(uploader, 0x3102, 2, 2);
        CancelPatchUpload();
    }

    /// <summary>A cord closed while the patch was delivered: the upload is canceled.</summary>
    public void OnCordClosed()
    {
        if (_upload.Step != PatchStep.Delivering || _upload.Uploader is not { } uploader)
            return;
        SendPatchProgress(uploader, 0x3102, 2, 2);
        CancelPatchUpload();
    }

    // ---------------------------------------------------------------------------------------
    // Preparation

    /// <summary>0x7104 {BYTE module, BYTE content}: every front server must confirm (0x6308, context = body ID).</summary>
    private void OnPreparePatch(Msg msg)
    {
        byte moduleId = msg.ReadByte();
        byte contentId = msg.ReadByte();
        if (_preparation.IsActive || _upload.Step != PatchStep.None)
        {
            Log.Fatal("another patch process is in progress...try later...");
            SendPrepareFailure(msg.SessionId, 1);
            return;
        }

        lock (_patchSync)
        {
            _preparation.Reset();
            _preparation.IsActive = true;
            _preparation.ModuleId = moduleId;
            _preparation.ContentId = contentId;
            _preparation.SessionId = msg.SessionId;
        }
        CertModule? download = ServerArch.FindModuleByName("DownloadServer");
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != download && body.Module != gateway)
                continue;
            if (body.Module == gateway && body.State is not (4 or 5))
                continue;
            lock (_patchSync)
                _preparation.WaitingBodies.Add(body.Id);
            if (!_main.RelayMsgToBody(new Msg(0x6308), body.Id, 0, 0, body.Id))
            {
                lock (_patchSync)
                    _preparation.Reset();
                Log.Fatal("can't relay 'prepare_patch_req' to associated front servers!!! check if online or not");
                SendPrepareFailure(msg.SessionId, 2);
                return;
            }
        }
        if (_preparation.WaitingBodies.Count == 0)
        {
            lock (_patchSync)
                _preparation.IsActive = false;
            SendPrepareFailure(_preparation.SessionId, 2);
        }
    }

    /// <summary>0xA309 {BYTE result}: a front server confirmed; the last one starts the job.</summary>
    private void OnPreparePatchAnswer(Msg msg)
    {
        byte result = msg.ReadByte();
        if (ServerArch.FindCordBySession(msg.SessionId) is not { } cord)
        {
            Log.Fatal("'prepare_patch_ack' received but can't find server cord !!! what the hell -_-;");
            return;
        }
        if (!_preparation.IsActive)
        {
            Log.Fatal("invalid 'prepare_patch_ack', currently patch process is not working...");
            return;
        }
        ushort self = ServerArch.SelfBody!.Id;
        ushort peer = cord.FromId == self ? cord.ToId : cord.FromId;
        if (!_preparation.WaitingBodies.Contains(peer))
        {
            Log.Fatal("'prepare_patch_req' faild! check configuration setting of Server Cord from _Certification DB ... (contact to Joymax server team)");
            return;
        }
        if (result == 2)
        {
            lock (_patchSync)
                _preparation.Reset();
            Log.Fatal("an associated front server has returned 'prepare_patch_ack' with fail... check it out!");
            SendPrepareFailure(_preparation.SessionId, 2);
            return;
        }

        lock (_patchSync)
        {
            _preparation.WaitingBodies.Remove(peer);
            if (_preparation.WaitingBodies.Count != 0)
                return;
            _preparation.IsActive = false;
        }
        PostJob(PreparePatchJob.Create(Task, _preparation.SessionId, _preparation.ModuleId, _preparation.ContentId));
    }

    // (massive) 0xB104 {2, reason}: 1 busy, 2 a front server failed.
    private static void SendPrepareFailure(uint sessionId, byte reason) =>
        SmcReply.NewMassive(0xB104).WriteByte(2).WriteByte(reason).SendTo(sessionId, false);
}
