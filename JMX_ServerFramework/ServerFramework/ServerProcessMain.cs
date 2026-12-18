using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.ServerFramework;

// The main process of a server module (CServerProcessMain, 2008 framework with the 0x631D
// handler): session events, server certification, server cords, server state, massive message
// reassembly and the file transfer of the patch files. Modules derive from it and override the
// hooks.
public class ServerProcessMain : ServerProcessBase
{
    public const ushort MsgServerStatus = 0x2005;

    private static readonly string[] s_netEngineErrors =
    [
        "GOOD", "TIMEOUT", "UNKNOWN", "SESSION_LOST", "BUFFER_FULL", "TOO_MANY_OUTSTANDING",
        "NODATA_TO_SEND", "NO_MSGTARGET", "INVALID_SOCKET", "INVALID_SESSION",
        "FAILED_TO_TRANSFILE", "INVALID_SEQUENCE", "INVALID_CHECKSUM", "INVALID_MSGSIZE",
        "FAILED_TO_ACCEPT", "INVALID_TARGET_FILE", "NET_ACCESSED_BEFORE_HANDSHAKE",
        "INVALID_MSG_HEADER", "COMPLETION_TARGET_MISMATCH", "TARGET_TASK_LOST",
        "FAILED_TO_CREATE_SESSION", "NERR_PEER_DOESNT_RESPONSE",
    ];

    // "HandShaking 직후에 Session이 끊김 하다!" (CP949 in the original).
    private const string HandshakeLostFormat = "HandShaking 직후에 Session이 끊김 하다![SessionID: {0}]";

    // Unfinished 0x600D messages by session.
    private readonly Dictionary<uint, MassiveMsg> _massive = [];

    protected override string RuntimeClassName => "CServerProcessMain";

    public ServerProcessMain()
    {
        UseTimer = true;
        UseOverlapJob = true;
        ServerArch.StateObserver = OnServerBodyStateChanged;
    }

    // The name of the engine error in HIWORD(reason).
    public static string NetEngineErrorName(uint dwReason)
    {
        uint dwError = (dwReason >> 16) & 0x7FFF;
        return dwError < s_netEngineErrors.Length ? s_netEngineErrors[dwError] : "OUT_OF_RANGE";
    }

    private static void SendByte(uint dwSessionId, ushort wOpcode, byte b)
    {
        Msg msg = new(wOpcode);
        msg.WriteByte(b);
        Engine.SendMsg(dwSessionId, msg);
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(SessionEvent.Connected, OnSessionCreated);
        RegisterHandler(SessionEvent.Handshaked, OnSessionHandshaked);
        RegisterHandler(SessionEvent.Closed, OnSessionLost);
        RegisterHandler(SessionEvent.FileProgress, OnMsg_1004);
        RegisterHandler(SessionEvent.FileDone, OnMsg_1005);
        RegisterHandler(SessionEvent.FileFailed, OnMsg_1006);
        RegisterHandler(0x2001, OnMsg_2001);
        RegisterHandler(0x2002, OnMsg_2002);
        RegisterHandler(0x6003, OnMsg_6003);
        RegisterHandler(0xA003, OnMsg_A003);
        RegisterHandler(FileTransMgr.OpcodeReq, OnMsg_6004);
        RegisterHandler(FileTransMgr.OpcodeAck, OnMsg_A004);
        RegisterHandler(MsgServerStatus, OnMsg_2005);
        RegisterHandler(0x6005, OnMsg_6005);
        RegisterHandler(0x6006, OnMsg_6006);
        RegisterHandler(0xA006, OnMsg_A006);
        RegisterHandler(0x6300, OnMsg_6300);
        RegisterHandler(0x6303, OnMsg_6303);
        RegisterHandler(MassiveMsg.Opcode600D, OnMsg_600D);
        RegisterHandler(0x2311, OnMsg_2311);
        // The 2007 framework (FarmManager 0x402500) has no 0x631D handler.
        if (!ServerGlobals.Framework2007)
            RegisterHandler(0x631D, OnMsg_631D);
    }

    // 0x2001 {string module, BYTE not certified}: introduction of a server. Before the
    // certification the peer is the certification server (0x6003 request). Afterwards the
    // session becomes a cord; accepted sessions answer with their own introduction, and a
    // certified peer gets this server's state (0x2005) and the query for its states (0x6005).
    protected virtual void OnMsg_2001(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string module = msg!.ReadString();
        byte bNotCertified = msg.ReadByte();
        uint dwSessionId = msg.SessionId;

        ServerBody? self = ServerArch.SelfBody;
        if (self == null)
        {
            Engine.ExcludeSessionFromCleanup(dwSessionId);
            Msg req = new(0x6003);
            req.WriteString(ServerGlobals.ServiceName);
            req.WriteString(ServerGlobals.PublicIPText);
            Engine.SendMsg(dwSessionId, req);
            return;
        }

        ServerCord? cord = ServerArch.OnCordEstablished(dwSessionId, module, out bool bRefused);
        if (bRefused)
            return;
        if (Engine.GetSessionSocketState(dwSessionId) == 0)
        {
            if (bNotCertified != 0)
                Engine.ExcludeSessionFromCleanup(dwSessionId);
            Msg ack = new(0x2001);
            ack.WriteString(ServerGlobals.ServiceName);
            ack.WriteByte(0);
            Engine.SendMsg(dwSessionId, ack);
        }

        if (cord != null)
        {
            ServerArch.UpdateCordStatusAndNotify(cord.Id, 2, 0);
            OnCordEstablished(cord, cord.FindPeerOfSelf());
        }
        else
        {
            if (ServerArch.FindModuleByName(module) == null)
            {
                Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
                Log.Printf(0x1000000, $"disconnected unknown module : {module}");
                return;
            }
            if (ServerGlobals.ReportConnectionLog)
                Log.Printf(0, $"setup cord [{dwSessionId}]: {module}");
        }

        if (bNotCertified != 0)
            return;

        MassiveMsg status = new(MassiveMode.Write) { Opcode = MsgServerStatus };
        status.WriteByte(1);
        status.WriteByte(0);
        status.WriteByte(1);
        status.WriteUInt16(self.Id);
        status.WriteInt32(self.State);
        status.WriteByte(2);
        status.SendTo(dwSessionId, false);

        MassiveMsg query = new(MassiveMode.Write) { Opcode = 0x6005 };
        query.WriteByte(3);
        query.WriteByte(0);
        if (ServerGlobals.Framework2007)
        {
            // FarmManager 0x4029c0 (FM-002): every other body routed through this cord, then the
            // cords of those bodies.
            List<ServerBody> routed = [];
            if (cord != null)
            {
                foreach (ServerBody body in ServerArch.Bodies ?? [])
                {
                    if (body != self && ServerArch.FindRoute(body.Id) == cord)
                        routed.Add(body);
                }
            }
            foreach (ServerBody body in routed)
            {
                query.WriteByte(1);
                query.WriteUInt16(body.Id);
            }
            query.WriteByte(2);
            query.WriteByte(0);
            foreach (ServerBody body in routed)
            {
                foreach (ServerCord bodyCord in ServerArch.CollectCordsForBody(body.Id))
                {
                    query.WriteByte(1);
                    query.WriteUInt32(bodyCord.Id);
                }
            }
            query.WriteByte(2);
            query.SendTo(dwSessionId, false);
            return;
        }
        ushort wPeer = 0;
        if (cord != null)
        {
            wPeer = cord.FromId == self.Id ? cord.ToId : cord.FromId;
            query.WriteByte(1);
            query.WriteUInt16(wPeer);
        }
        query.WriteByte(2);
        query.WriteByte(0);
        if (cord != null)
        {
            foreach (ServerCord peerCord in ServerArch.CollectCordsForBody(wPeer))
            {
                query.WriteByte(1);
                query.WriteUInt32(peerCord.Id);
            }
        }
        query.WriteByte(2);
        query.SendTo(dwSessionId, false);
    }

    protected virtual void OnMsg_2002(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        msg?.SkipRemaining();
    }

    // 0x6003 {module, public IP}: certification request (certification server).
    protected virtual void OnMsg_6003(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = 0xA003 };
        ServerArch.OnCertificationRequest(msg!, reply);
        reply.SendTo(msg!.SessionId, false);
    }

    // 0xA003 (massive) {BYTE result, architecture}: the certification answer. Sets the pending
    // state, makes the certification session the cord to the parent body, opens the listener,
    // connects the outgoing cords and initialises the local data (directly on the global
    // manager, on the overlap task otherwise).
    protected virtual void OnMsg_A003(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte bResult = 0;
        if (massive != null && massive.UnreadSize > 0)
            bResult = massive.ReadByte();
        if (bResult != 1 || massive == null || !ServerArch.ParseCertification(massive))
        {
            Log.Printf(0x1000000, "Server certification failed or architecture incomplete");
            // Not in the original: what the certification server was asked to find.
            Log.Printf(0x1000000, $"certification request was : module [{ServerGlobals.ServiceName}], public ip [{ServerGlobals.PublicIPText}] (set PublicIP in Server.cfg if this is not the address of this server)");
            ServerApp.PostQuit();
            return;
        }
        Log.Printf(0, "successfully server certificated");
        ServerApp app = ServerApp.Current!;
        app.SetServerState(app.PendingState);

        ServerBody self = ServerArch.SelfBody!;
        ServerBody? parent = ServerArch.FindBody(self.ParentId);
        if (parent != null)
        {
            ServerCord? cord = ServerArch.OnCordEstablished(massive.SessionId, parent.Module!.Name);
            if (cord != null)
            {
                if (!ServerGlobals.CertificationKeepAlive)
                {
                    Engine.AddKeepAliveTarget(ServerGlobals.CertificationIP, (ushort)ServerGlobals.CertificationPort,
                                              null, ServerApp.TaskMain, massive.SessionId);
                }
                ServerArch.UpdateCordStatusAndNotify(cord.Id, 2, 0);
                OnCordEstablished(cord, cord.FindPeerOfSelf());
            }
            else
            {
                Engine.DisconnectSession(massive.SessionId, CloseReason.IntentionalKill);
                Log.Printf(0x1000000, "ServerCord no found. Session Closed!");
            }
        }

        if (!app.CreateListener())
        {
            ServerApp.PostQuit();
            return;
        }
        ServerArch.ConnectOutgoingCords();

        if (self.Id == self.Division!.GlobalManagerId)
        {
            app.OnControlMsg(new Msg(ServerApp.ControlInitLocalData));
            return;
        }
        OverlapJobInitializeLocalData job = OverlapJobInitializeLocalData.Alloc();
        job.Init(Owner);
        if (!SendOverlapJob(job, null))
            ServerApp.PostQuit();
    }

    // 0x6004 {DWORD file ID, DWORD offset}: a client asks for a patch file; 0xA004 {0} when it
    // is unknown or cannot be sent.
    protected virtual void OnMsg_6004(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwFileId = msg!.ReadUInt32();
        uint dwOffset = msg.ReadUInt32();
        ModuleVersionFile? file = ModuleVersion.FindFile(dwFileId);
        if (file == null)
        {
            Log.Printf(0x2000000, $"client requested to transfer abnormal file : {dwFileId}");
            SendByte(msg.SessionId, FileTransMgr.OpcodeAck, 0);
            return;
        }
        string subDir = $"{file.ModuleId}_{file.B9}";
        if (!FileTransMgr.SendFileTo(subDir, file.Name, msg.SessionId, file.FilePath, dwOffset))
            SendByte(msg.SessionId, FileTransMgr.OpcodeAck, 0);
    }

    // 0xA004 {BYTE result}: answer of the transfer server to a file request.
    protected virtual void OnMsg_A004(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte bResult = msg!.ReadByte();
        if (bResult == 1)
        {
            if (msg.SessionId == FileTransMgr.ServerSession && FileTransMgr.SendNextQueuedFile() < 0)
                OnFileFailed(msg.SessionId);
            return;
        }
        Log.Printf(0x2000000, "file transfer failed : transfer server cannot send file");
        if (msg.SessionId == FileTransMgr.ServerSession && FileTransMgr.RecvQueue.Count != 0)
            OnFileFailed(msg.SessionId);
    }

    // 0x2005 (massive) {BYTE flags, [0, {1, WORD body, int state}..., 2],
    // [0, {1, DWORD cord, DWORD status}..., 2]}: states of other bodies and cords.
    protected virtual void OnMsg_2005(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self == null || massive == null)
            return;

        byte bFlags = massive.ReadByte();
        byte bMark;
        if ((bFlags & 1) != 0)
        {
            massive.ReadByte();
            bMark = massive.ReadByte();
            while (bMark != 2)
            {
                ushort wBodyId = massive.ReadUInt16();
                int nState = massive.ReadInt32();
                bMark = massive.ReadByte();
                if (wBodyId != self.Id)
                    ServerArch.SetBodyStateAndBroadcast(nState, wBodyId, massive.SessionId);
            }
        }
        if ((bFlags & 2) != 0)
        {
            massive.ReadByte();
            bMark = massive.ReadByte();
            while (bMark != 2)
            {
                uint dwCordId = massive.ReadUInt32();
                uint dwStatus = massive.ReadUInt32();
                bMark = massive.ReadByte();
                ServerCord? cord = ServerArch.FindCordById(dwCordId);
                if (cord != null && cord.ToId != self.Id && cord.FromId != self.Id)
                    ServerArch.UpdateCordStatusAndNotify(dwCordId, dwStatus, massive.SessionId);
            }
        }
    }

    // 0x6005 (massive): query of body states and cord statuses; answered with 0x2005 (unknown
    // entries with 0).
    protected virtual void OnMsg_6005(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (massive == null)
            return;
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = MsgServerStatus };
        byte bFlags = massive.ReadByte();
        reply.WriteByte(bFlags);
        byte bMark;
        if ((bFlags & 1) != 0)
        {
            massive.ReadByte();
            bMark = massive.ReadByte();
            reply.WriteByte(0);
            while (bMark != 2)
            {
                ushort wBodyId = massive.ReadUInt16();
                bMark = massive.ReadByte();
                ServerBody? body = ServerArch.FindBody(wBodyId);
                reply.WriteByte(1);
                reply.WriteUInt16(wBodyId);
                reply.WriteInt32(body?.State ?? 0);
            }
            reply.WriteByte(2);
        }
        if ((bFlags & 2) != 0)
        {
            massive.ReadByte();
            bMark = massive.ReadByte();
            reply.WriteByte(0);
            while (bMark != 2)
            {
                uint dwCordId = massive.ReadUInt32();
                bMark = massive.ReadByte();
                ServerCord? cord = ServerArch.FindCordById(dwCordId);
                reply.WriteByte(1);
                reply.WriteUInt32(dwCordId);
                reply.WriteUInt32(cord?.Status ?? 0);
            }
            reply.WriteByte(2);
        }
        reply.SendTo(massive.SessionId, false);
    }

    protected virtual void OnMsg_6006(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
    }

    protected virtual void OnMsg_A006(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
    }

    // CONNECTED {DWORD session, DWORD role}: accepted sessions start the handshake (options 6,
    // random seeds and key); without a server body the session is closed.
    protected virtual void OnSessionCreated(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        uint dwRole = msg.ReadUInt32();
        if (dwRole != 0)
            return;

        if (!CanAcceptSession(dwSessionId))
        {
            Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
            return;
        }

        if (ServerArch.SelfBody == null)
        {
            Log.Printf(0x1000000, "g_pServerBodyOfMyself IS NULL. Session Closed!");
            Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
            return;
        }

        HandshakeParam param = new()
        {
            Options = (SecurityOptions)6,
            CountSeed = (uint)(ServerGlobals.Rand() % 255 + 1),
            CrcSeed = (uint)(ServerGlobals.Rand() % 255 + 1),
        };
        for (int i = 0; i < 8; ++i)
            param.BlowFishKey[i] = (byte)(ServerGlobals.Rand() % 255 + 1);
        Engine.StartHandshake(dwSessionId, param);
        if (ServerGlobals.ReportConnectionLog)
            Log.Printf(0, $"session created [{dwSessionId}] and set session encoding context");
    }

    // CLOSED {DWORD session, DWORD reason}: drops an unfinished massive message; for a cord the
    // relays routed through it fail (locally or with 0xA008 {2} to their source) and the cord
    // closes, otherwise OnSessionClosed.
    protected virtual void OnSessionLost(Msg? msg, uint dwRelayIdArg, uint dwContextArg, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        uint dwReason = msg.ReadUInt32();
        if (ServerGlobals.ReportConnectionLog)
        {
            // The 2011 framework writes every line to the fatal log too (AgentServer 0x42c690).
            bool b2011 = ServerGlobals.Framework2011;
            switch ((ushort)dwReason)
            {
                case 0:
                    Log.Printf(b2011 ? 0x2000001u : 0x1000000u, $"Session Lost [{dwSessionId}]: NETENGINE_ERROR-{NetEngineErrorName(dwReason)}");
                    break;
                case 1:
                    Log.Printf(b2011 ? 0x2000001u : 0u, $"Session Lost [{dwSessionId}]: INTENTIONAL_KILL");
                    break;
                case 2:
                    Log.Printf(b2011 ? 0x2000001u : 0x1000000u, $"Session Lost [{dwSessionId}]: STALE_SESSION");
                    break;
                case 3:
                    Log.Printf(b2011 ? 0x2000001u : 0x1000000u, $"Session Lost [{dwSessionId}]: CLOSED_BY_PEER");
                    break;
                case 4:
                    Log.Printf(b2011 ? 0x2000001u : 0x1000000u, $"Session Lost [{dwSessionId}]: ENGINE_SHUTDOWN");
                    break;
            }
        }

        if (_massive.Remove(dwSessionId, out MassiveMsg? pending))
            pending.ReleaseMsgs();

        ServerCord? cord = ServerArch.FindCordBySession(dwSessionId);
        if (cord == null)
        {
            OnSessionClosed(dwSessionId);
            return;
        }

        ushort wSelf = ServerArch.SelfBody!.Id;
        lock (OverlapJobs.Sync)
        {
            foreach ((uint dwId, OverlapJob job) in OverlapJobs.Jobs.ToArray())
            {
                if (job is not OverlapJobRelayMsg relay || ServerArch.FindRoute(relay.TargetBody) != cord)
                    continue;
                if (relay.SourceBody == wSelf || relay.SourceBody == 0)
                {
                    OnRelayFailed(relay.Opcode, relay.Context);
                }
                else
                {
                    Msg fail = new(MsgRelayAck);
                    fail.WriteByte(RelayResultFailed);
                    fail.WriteUInt32(relay.SourceJobId);
                    fail.WriteUInt16(relay.Opcode);
                    ServerArch.SendToBody(relay.SourceBody, fail);
                }
                OverlapJobs.Jobs.Remove(dwId);
                relay.ReturnToPool();
            }
        }

        OnCordClosed(cord, cord.FindPeerOfSelf());
        ServerArch.OnCordClosed(dwSessionId);
    }

    // HANDSHAKED {DWORD session, DWORD param}: a connected session introduces this server
    // (0x2001 {module, not certified}).
    protected virtual void OnSessionHandshaked(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        msg.ReadUInt32();
        if (ServerGlobals.ReportConnectionLog)
            Log.Printf(0, $"session handshaked [{dwSessionId}]");

        int nState = Engine.GetSessionSocketState(dwSessionId);
        if (nState == -1)
        {
            if (ServerGlobals.ReportConnectionLog)
                Log.Printf(0x1000000, string.Format(HandshakeLostFormat, dwSessionId));
        }
        else if (nState == 1)
        {
            Msg hello = new(0x2001);
            hello.WriteString(ServerGlobals.ServiceName);
            hello.WriteByte(ServerArch.SelfBody == null ? (byte)1 : (byte)0);
            Engine.SendMsg(dwSessionId, hello);
        }
    }

    protected virtual void OnMsg_1004(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        uint dwBytes = msg.ReadUInt32();
        OnFileProgress(dwSessionId, dwBytes);
    }

    // FILE_DONE {DWORD session, DWORD file handle}, the file in Attachment.
    protected virtual void OnMsg_1005(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        uint dwFile = msg.ReadUInt32();
        if (FileTransMgr.OnFileDone(msg.Attachment as TransferFile, dwFile, dwSessionId) >= 0)
            OnFileDone(dwSessionId, 0);
    }

    protected virtual void OnMsg_1006(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        msg.ReadUInt32();
        FileTransMgr.OnFileFailed(dwSessionId);
        OnFileFailed(dwSessionId);
    }

    // 0x6300 (relayed): answered with 0xA300 {1}.
    protected virtual void OnMsg_6300(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Msg reply = new(0xA300);
        reply.WriteByte(1);
        SendRelayReply(msg!.SessionId, dwRelayId, reply);
    }

    // 0x6303 {BYTE mode} (relayed): mode 1 → state 5, mode 2 → state 4 when CheckModeChange
    // allows it; 0xA303 {result, check, mode}.
    protected virtual void OnMsg_6303(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte bResult = 2;
        byte byMode = msg!.ReadByte();
        byte bCheck = CheckModeChange(byMode);
        if (bCheck == 0)
        {
            if (byMode == 1)
                ServerApp.Current!.SetServerState(5);
            else if (byMode == 2)
                ServerApp.Current!.SetServerState(4);
            bResult = 1;
        }
        Msg reply = new(0xA303);
        reply.WriteByte(bResult);
        reply.WriteByte(bCheck);
        reply.WriteByte(byMode);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // 0x600D {BYTE header, ...}: header {1, WORD part count, WORD opcode} starts a massive
    // message of the session, parts {0, data} fill it; the complete message is dispatched.
    protected virtual void OnMsg_600D(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte bHeader = msg!.ReadByte();
        uint dwSessionId = msg.SessionId;
        if (bHeader != 0)
        {
            ushort wPartCount = msg.ReadUInt16();
            ushort wOpcode = msg.ReadUInt16();
            if (_massive.Remove(dwSessionId, out MassiveMsg? old))
                old.ReleaseMsgs();
            MassiveMsg created = new(MassiveMode.Read);
            created.SetRecvHeader(wOpcode, wPartCount);
            _massive[dwSessionId] = created;
            return;
        }
        if (!_massive.TryGetValue(dwSessionId, out MassiveMsg? received))
            return;
        if (received.AddRecvPart(msg))
        {
            received.SessionId = dwSessionId;
            _massive.Remove(dwSessionId);
            try
            {
                Dispatch(null, 0, 0, received);
            }
            finally
            {
                received.ReleaseMsgs();
            }
        }
    }

    // GetMassiveOpcode: the opcode a 0x600D part belongs to, without moving the read position.
    // A header part {1, WORD count, WORD opcode} gives its opcode (0 while the session has an
    // unfinished massive message, or when it is short); a data part the opcode of the session's
    // unfinished message (0 without one).
    protected ushort PeekMassiveOpcode(Msg msg)
    {
        ReadOnlySpan<byte> data = msg.UnreadSpan;
        if (data.Length == 0)
            return 0;
        _massive.TryGetValue(msg.SessionId, out MassiveMsg? pending);
        if (data[0] == 1)
        {
            if (pending != null || data.Length < 5)
                return 0;
            return BinaryPrimitives.ReadUInt16LittleEndian(data[3..]);
        }
        return pending?.Opcode ?? 0;
    }

    // Drops the unfinished massive message of a session (unless it is keep).
    protected void DropPendingMassive(uint dwSessionId, MassiveMsg? keep)
    {
        if (_massive.TryGetValue(dwSessionId, out MassiveMsg? pending) && pending != keep)
        {
            _massive.Remove(dwSessionId);
            pending.ReleaseMsgs();
        }
    }

    // 0x2311 {WORD shard, BYTE type, string name | WORD max user}: shard change, forwarded to
    // the child bodies.
    protected virtual void OnMsg_2311(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wShardId = msg!.ReadUInt16();
        byte bType = msg.ReadByte();
        ServerBody self = ServerArch.SelfBody!;
        if (bType == 0)
        {
            string name = msg.ReadString();
            CertShard? shard = ServerArch.FindShard(wShardId);
            if (shard == null)
                return;
            Log.Printf(0, $"shard [{shard.Id}] name changed : {shard.Name} -> {name}");
            shard.Name = name;
            foreach (ServerBody body in ServerArch.Bodies ?? [])
            {
                if (body == self || body.ParentId != self.Id)
                    continue;
                Msg fwd = new(0x2311);
                fwd.WriteUInt16(wShardId);
                fwd.WriteByte(bType);
                fwd.WriteString(name);
                ServerArch.SendToBody(body.Id, fwd);
            }
            return;
        }

        ushort wMaxUser = msg.ReadUInt16();
        CertShard? maxShard = ServerArch.FindShard(wShardId);
        if (maxShard == null)
            return;
        Log.Printf(0, $"shard [{maxShard.Name}] max user changed : {maxShard.MaxUser} -> {wMaxUser}");
        maxShard.MaxUser = wMaxUser;
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body == self || body.ParentId != self.Id)
                continue;
            Msg fwd = new(0x2311);
            fwd.WriteUInt16(wShardId);
            fwd.WriteByte(bType);
            fwd.WriteUInt16(wMaxUser);
            ServerArch.SendToBody(body.Id, fwd);
        }
    }

    // 0x631D: state 7.
    protected virtual void OnMsg_631D(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ServerApp.Current!.SetServerState(7);
    }

    // -------------------------------------------------------------------------------------------
    // Hooks

    protected virtual void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
    }

    protected virtual void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
    }

    protected virtual void OnServerBodyStateChanged(ServerBody body, int nOldState)
    {
    }

    protected virtual void OnSessionClosed(uint dwSessionId)
    {
    }

    /// <summary>
    /// Called for every accepted session (clients and servers that connect to this one) before
    /// the handshake starts. Returning false closes the session at once (e.g. a user limit).
    /// </summary>
    protected virtual bool CanAcceptSession(uint sessionId) => true;

    /// <summary>Asks the GlobalManager for the patch file data (sent with 0x6306, no payload).</summary>
    public const ushort MsgPatchDataRequest = 0x6306;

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

    // 0 when the mode change is allowed: mode 1 from state 4 with every cord connected, mode 2
    // from state 5; 3 otherwise.
    protected virtual byte CheckModeChange(byte byMode)
    {
        ServerBody self = ServerArch.SelfBody!;
        if (byMode == 1)
        {
            if (self.State == 4)
            {
                ServerArch.CountCordsForBody(self.Id, out uint nCords, out uint nConnected);
                if (nCords == nConnected)
                    return 0;
            }
        }
        else if (byMode == 2 && self.State == 5)
        {
            return 0;
        }
        return 3;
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
}
