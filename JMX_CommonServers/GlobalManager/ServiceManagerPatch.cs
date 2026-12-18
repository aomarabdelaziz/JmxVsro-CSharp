using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// CServiceManagerProcess: patches. The SMC prepares a patch (0x7104: every DownloadServer and
// every GatewayServer in service confirms 0x6308, then a PreparePatch job runs), uploads it
// (0x7100: the module version and its file list; GlobalManager then requests the files from
// the SMC through the framework file transfer) and GlobalManager passes it to the
// DownloadServers (0x6305 with the file list; they request the files). When every
// DownloadServer has all files the patch is recorded (RecordPatchData) and the DownloadServers
// reload the versions. Progress goes to the SMC as 0x3101 / 0x3102.
public sealed partial class ServiceManagerProcess
{
    // The progress messages to the uploading SMC. The original passes the session as the
    // encryption flag of the message.
    private static void SendPatchProgress(SMUser user, ushort wOpcode, byte byStep, byte byResult, SMPatchTarget? target = null)
    {
        Msg msg = new(wOpcode, user.SessionId != 0);
        msg.WriteByte(byStep);
        msg.WriteByte(byResult);
        if (target != null)
        {
            msg.WriteUInt16(target.Body.Id);
            msg.WriteUInt16(target.FilesLeft);
        }
        Send(user.SessionId, msg);
    }

    public static void SendPatchBusy(uint dwSessionId)
    {
        Msg msg = NewMsg(0x3103);
        msg.WriteByte(1);
        Send(dwSessionId, msg);
    }

    // 0x7100 (massive) {MODULE_VERSION, WORD count, count MODULE_VERSION_FILE}: the upload.
    private void OnMsg_7100(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        MassiveMsg m = massive!;
        uint dwSessionId = m.SessionId;
        if (PatchUploading)
        {
            SendPatchBusy(dwSessionId);
            return;
        }
        if (FindUser(dwSessionId) == null)
            return;
        ModuleVersion.FreeAllData();
        PatchModule = new ModuleVersionRecord();
        m.Read(PatchModule.Raw);
        ushort wCount = m.ReadUInt16();
        PatchFileCount = wCount;
        List<ModuleVersionRecord> modules = [];
        List<ModuleVersionFile> files = [];
        for (int i = wCount; i > 0; --i)
        {
            ModuleVersionFile file = new();
            m.Read(file.Raw);
            files.Add(file);
        }
        ModuleVersion.StoreAndIndexLists(files, modules);
        PatchUploading = true;
        PatchUser = FindUser(dwSessionId);
        PatchFilesLeft = wCount;
        PatchStep = 0;
        Msg reply = NewMsg(0xB100);
        reply.WriteByte(1);
        Send(dwSessionId, reply);
        string subDir = $"{PatchModule.ModuleId}_{PatchModule.Raw[5]}";
        if (!FileTransMgr.BuildRecvQueueAndStart(dwSessionId, subDir, files))
            OnFileFailed();
    }

    // {BYTE result}: 2 cancels the upload.
    private void OnMsg_A305(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (!PatchUploading || PatchUser == null)
            return;
        if (msg!.ReadByte() == 2)
            CancelPatchUpload();
    }

    // -----------------------------------------------------------------------------------------
    // The file transfer events.

    public bool IsPatchDelivered()
    {
        foreach (SMPatchTarget target in PatchTargets.Values)
        {
            if (target.FilesLeft > 0)
                return false;
        }
        return true;
    }

    public bool SendPatchToDownloadServers()
    {
        PatchStep = 1;
        CertModule? download = ServerArch.FindModuleByName("DownloadServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != download)
                continue;
            if (body.State != 5)
                return false;
            ServerCord? cord = ServerArch.FindRoute(body.Id);
            if (cord == null || cord.SessionId == 0)
                return false;
            PatchTargets.TryAdd(cord.SessionId, new SMPatchTarget
            {
                Body = body,
                SessionId = cord.SessionId,
                FilesLeft = PatchFileCount,
            });
        }
        if (PatchTargets.Count == 0)
            return false;
        List<ModuleVersionFile> files = ModuleVersion.Files ?? [];
        foreach (SMPatchTarget target in PatchTargets.Values)
        {
            MassiveMsg msg = SMJobUtil.NewReply(0x6305);
            msg.WriteUInt16((ushort)files.Count);
            foreach (ModuleVersionFile file in files)
                msg.Write(file.Raw);
            msg.SendTo(target.SessionId, false);
            target.Sent = true;
        }
        return true;
    }

    public void OnFileDone(uint dwSessionId)
    {
        if (PatchUser == null)
            return;
        if (PatchStep == 0)
        {
            // a file of the SMC was received
            if (dwSessionId != PatchUser.SessionId || PatchFilesLeft == 0)
                return;
            if (--PatchFilesLeft != 0)
                return;
            FileTransMgr.ClearPendingFiles();
            SendPatchProgress(PatchUser, 0x3101, 1, 1);
            if (SendPatchToDownloadServers())
                return;
            SendPatchProgress(PatchUser, 0x3102, 2, 1);
            CancelPatchUpload();
            return;
        }
        if (PatchStep != 1)
            return;
        // a DownloadServer received a file
        if (!PatchTargets.TryGetValue(dwSessionId, out SMPatchTarget? target) || target.FilesLeft == 0)
            return;
        --target.FilesLeft;
        if (!IsPatchDelivered())
        {
            SendPatchProgress(PatchUser, 0x3101, 1, 2, target);
            return;
        }
        SendPatchProgress(PatchUser, 0x3101, 2, 1);
        OverlapJobRecordPatchData record = OverlapJobRecordPatchData.Alloc();
        record.Setup(Task, PatchModule, ModuleVersion.Files, PatchUser.SessionId);
        PostJob(record);
        foreach (SMPatchTarget t in PatchTargets.Values)
        {
            OverlapJobModuleVersionData job = OverlapJobModuleVersionData.Alloc();
            job.Setup(Task, t.SessionId);
            PostJob(job);
        }
        PatchUploading = false;
        PatchStep = -1;
        PatchUser = null;
        PatchTargets.Clear();
    }

    public void OnFileFailed()
    {
        if (PatchUser == null)
            return;
        SendPatchProgress(PatchUser, 0x3102, 2, 2);
        CancelPatchUpload();
    }

    public void OnCordClosed()
    {
        if (!PatchUploading || PatchUser == null || PatchStep != 1)
            return;
        SendPatchProgress(PatchUser, 0x3102, 2, 2);
        CancelPatchUpload();
    }

    // -----------------------------------------------------------------------------------------
    // 0x7104 {BYTE module, BYTE}: prepare a patch; 0xA308 {BYTE result}: the answers of 0x6308.

    private static void SendPrepareResult(uint dwSessionId, byte byReason)
    {
        MassiveMsg msg = SMJobUtil.NewReply(0xB104);
        msg.WriteByte(2);
        msg.WriteByte(byReason);
        msg.SendTo(dwSessionId, false);
    }

    private void OnMsg_7104(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byModule = msg!.ReadByte();
        byte byPrepare181 = msg.ReadByte();
        if (PreparingPatch || PatchUploading)
        {
            Log.Printf(0x2000000, "another patch process is in progress...try later...");
            SendPrepareResult(msg.SessionId, 1);
            return;
        }
        PrepareModule = byModule;
        Prepare181 = byPrepare181;
        PreparingPatch = true;
        PrepareBodies.Clear();
        PrepareSession = msg.SessionId;
        CertModule? download = ServerArch.FindModuleByName("DownloadServer");
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != download && body.Module != gateway)
                continue;
            if (body.Module == gateway && body.State != 5 && body.State != 4)
                continue;
            PrepareBodies.Add(body.Id);
            // The context is the body ID.
            if (Process?.RelayMsgToBody(NewMsg(0x6308), body.Id, 0, 0, body.Id) != true)
            {
                PreparingPatch = false;
                PrepareBodies.Clear();
                Log.Printf(0x2000000, "can't relay 'prepare_patch_req' to associated front servers!!! check if online or not");
                SendPrepareResult(msg.SessionId, 2);
                return;
            }
        }
        if (PrepareBodies.Count == 0)
        {
            PreparingPatch = false;
            SendPrepareResult(PrepareSession, 2);
        }
    }

    private void OnMsg_A308(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        ServerCord? cord = ServerArch.FindCordBySession(msg.SessionId);
        if (cord == null)
        {
            Log.Printf(0x2000000, "'prepare_patch_ack' received but can't find server cord !!! what the hell -_-;");
            return;
        }
        if (!PreparingPatch)
        {
            Log.Printf(0x2000000, "invalid 'prepare_patch_ack', currently patch process is not working...");
            return;
        }
        ushort wSelf = ServerArch.SelfBody!.Id;
        ushort wPeer = cord.FromId == wSelf ? cord.ToId : cord.FromId;
        if (!PrepareBodies.Contains(wPeer))
        {
            Log.Printf(0x2000000, "'prepare_patch_req' faild! check configuration setting of Server Cord from _Certification DB ... (contact to Joymax server team)");
            return;
        }
        if (byResult == 2)
        {
            PreparingPatch = false;
            PrepareBodies.Clear();
            Log.Printf(0x2000000, "an associated front server has returned 'prepare_patch_ack' with fail... check it out!");
            SendPrepareResult(PrepareSession, 2);
            return;
        }
        PrepareBodies.Remove(wPeer);
        if (PrepareBodies.Count != 0)
            return;
        PreparingPatch = false;
        OverlapJobPreparePatch job = OverlapJobPreparePatch.Alloc();
        job.Setup(Task, PrepareSession, PrepareModule, Prepare181);
        PostJob(job);
    }
}
