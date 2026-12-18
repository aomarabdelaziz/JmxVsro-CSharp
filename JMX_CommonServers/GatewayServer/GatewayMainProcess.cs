using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// Main process of GatewayServer (task TaskMain). Besides the framework packets it runs the
// client login: version check, shard list, notices, certification and the hand-over to the
// AgentServer. It also owns the UDP ping echo service.
//
// Login contexts: the relays and captcha requests of a login carry the handle of its
// CertifyParam (the original: its address). An answer whose record was released already is
// dropped.
public sealed class GatewayMainProcess : ServerProcessMain
{
    public const ushort MsgVersionReq = 0x6100;         // BYTE content, string module, DWORD version
    public const ushort MsgVersionAck = 0xA100;         // massive
    public const ushort MsgShardListReq = 0x6101;
    public const ushort MsgShardListAck = 0xA101;
    public const ushort MsgLoginReq = 0x6102;           // BYTE content, string ID, string password, WORD shard
    public const ushort MsgLoginAck = 0xA102;
    public const ushort MsgNoticeReq = 0x6104;          // [BYTE article type]
    public const ushort MsgNoticeAck = 0xA104;          // massive
    public const ushort MsgShardUsers = 0x6105;         // BYTE n, n * (WORD shard, WORD users)
    public const ushort MsgFarmManagerReq = 0x6106;
    public const ushort MsgFarmManagerAck = 0xA106;
    public const ushort MsgFindUserAck = 0xA200;        // GlobalManager, answer of 0x6200
    public const ushort MsgLoginGrantedAck = 0xA203;
    public const ushort MsgAgentLoginReq = 0x6203;      // relayed to the AgentServer
    public const ushort MsgModuleVersionAck = 0xA306;   // massive, from the DivisionManager
    public const ushort MsgReloadArticleReq = 0x6307;   // relayed
    public const ushort MsgReloadArticleAck = 0xA307;
    public const ushort MsgPatchDoneReq = 0x6308;       // relayed
    public const ushort MsgPatchDoneAck = 0xA309;
    public const ushort MsgShardServiceReq = 0x6312;    // relayed, WORD shard (0: all)
    public const ushort MsgShardServiceAck = 0xA312;
    public const ushort MsgIBUVAnswerReq = 0x6323;
    public const ushort MsgIBUVAnswerAck = 0xA323;
    public const ushort MsgValidationFailReq = 0x6111;  // relayed to the GlobalManager
    public const ushort MsgValidationOkReq = 0x6112;
    public const ushort MsgValidationFailAck = 0xA111;
    public const ushort MsgValidationOkAck = 0xA112;

    public static GatewayMainProcess? Instance { get; private set; }

    private readonly UdpPingServer _udpPing = new();

    protected override string RuntimeClassName => "CGatewayMainProcess";

    // ReturnConst_0: 0x6100 and 0x6102 skip the packet and close the session when this is set.
    // Always false.
    public static bool IsClientRequestBlocked => false;

    // InitDispatcher: the base initialisation, then the UDP ping service (its failure is only
    // logged).
    public override bool Initialize(ProcessTask owner, object? param)
    {
        if (!base.Initialize(owner, param))
            return false;
        Instance = this;
        _udpPing.Open(string.Empty, UdpPingServer.Port);
        if (_udpPing.Resume())
            Log.Printf(0, "UDP Ping Service was Started!");
        else
            Log.Printf(0x2000000, "Failed To Start UDP Ping Service!");
        return true;
    }

    public override void SignalStop()
    {
        _udpPing.Stop();
        base.SignalStop();
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(MsgVersionReq, OnMsg_6100);
        RegisterHandler(MsgShardListReq, OnMsg_6101);
        RegisterHandler(MsgLoginReq, OnMsg_6102);
        RegisterHandler(MsgFindUserAck, OnMsg_A200);
        RegisterHandler(MsgLoginGrantedAck, OnMsg_A203);
        RegisterHandler(MsgModuleVersionAck, OnMsg_A306);
        RegisterHandler(MsgReloadArticleReq, OnMsg_6307);
        RegisterHandler(MsgNoticeReq, OnMsg_6104);
        RegisterHandler(MsgShardUsers, OnMsg_6105);
        RegisterHandler(MsgPatchDoneReq, OnMsg_6308);
        RegisterHandler(MsgShardServiceReq, OnMsg_6312);
        RegisterHandler(MsgFarmManagerReq, OnMsg_6106);
        RegisterHandler(IBUVMsg.ImageAck, OnMsg_A321);
        RegisterHandler(MsgIBUVAnswerReq, OnMsg_6323);
        RegisterHandler(MsgValidationFailAck, OnMsg_A111);
        RegisterHandler(MsgValidationOkAck, OnMsg_A112);
    }

    // ---------------------------------------------------------------------------------------
    // Helpers

    // 0xA102 {byResult, byCode} to the session.
    private static void SendLoginAck(uint dwSessionId, bool bEncrypted, byte byResult, byte byCode)
    {
        Msg reply = new(MsgLoginAck, bEncrypted);
        reply.WriteByte(byResult);
        reply.WriteByte(byCode);
        Engine.SendMsg(dwSessionId, reply);
    }

    // 0xA102 {2, code} to the client of the login, the session is closed and the login ends.
    private static void FailLogin(CertifyParam param, byte byCode)
    {
        SendLoginAck(param.SessionId, true, 2, byCode);
        Engine.DisconnectSession(param.SessionId, CloseReason.IntentionalKill);
        param.Release();
    }

    private static void Disconnect(uint dwSessionId) => Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);

    // OnRelayMsgError: a relay of a login failed: 0xA102 {2, 6} to the client.
    protected override void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
        switch (wOpcode)
        {
            case MsgAgentLoginReq:
            case MsgFindUserAck:
            // Not in the original: the relay of the login grant (0x6200) fails with its own
            // opcode, which the original only logged (the client waited, the record leaked).
            case UserCertifierJob.MsgLoginGrantReq:
                break;
            case MsgValidationFailReq:
                Log.Printf(0x1000000, "Unhandled Process User Validation Failure Req!");
                break;
            case MsgValidationOkReq:
                Log.Printf(0x1000000, "Unhandled Process User Validation Success Req!");
                break;
            default:
                Log.Printf(0x1000000, $"unhandled relay msg error : wRealMsgID : 0x{wOpcode:X} : dwParam : 0x{dwContext:X}");
                return;
        }
        CertifyParam? param = CertifyParam.Find(dwContext);
        if (param != null)
            FailLogin(param, 6);
    }

    protected override void OnSessionCreated(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        base.OnSessionCreated(msg, dwRelayId, dwContext, massive);
        Interlocked.Increment(ref GatewayData.SessionCreated);
    }

    // Counted; the session's pending captcha is dropped (and, not in the original, its record
    // released: nothing else holds it).
    protected override void OnSessionLost(Msg? msg, uint dwRelayIdArg, uint dwContextArg, MassiveMsg? massive)
    {
        uint dwSessionId = msg != null && msg.UnreadSize >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(msg.UnreadSpan) : 0;
        base.OnSessionLost(msg, dwRelayIdArg, dwContextArg, massive);
        Interlocked.Increment(ref GatewayData.SessionLost);
        CertifyParam? pending = IBUVTemporalCertParamMgr.Instance.FindBySession(dwSessionId);
        IBUVTemporalCertParamMgr.Instance.Remove(dwSessionId);
        pending?.Release();
    }

    // A shard body changed its state: the ready flags of the shards.
    protected override void OnServerBodyStateChanged(ServerBody body, int nOldState)
    {
        if (body.Shard != null)
            ShardConditionManager.RecomputeReadyFlags();
    }

    // ---------------------------------------------------------------------------------------
    // Client packets

    // 0xA100: {1} the version is current; {2, 4} the gateway is not in service; {2, 1} unknown
    // module or version newer than the latest; {2, 5} too old to be patched; {2, 3} no download
    // server; {2, 2, string address, WORD port, DWORD latest version, patch files} patch needed.
    private void OnMsg_6100(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.SessionId;
        if (IsClientRequestBlocked)
        {
            msg.SkipRemaining();
            Disconnect(dwSessionId);
            return;
        }
        if (msg.UnreadSize < 1)
        {
            InvalidVersionRequest(msg, 0);
            return;
        }
        byte byContentId = msg.ReadByte();
        if (msg.UnreadSize < 3)
        {
            InvalidVersionRequest(msg, 1);
            return;
        }
        string module = msg.ReadString();
        if (msg.UnreadSize < 4)
        {
            InvalidVersionRequest(msg, 2);
            return;
        }
        uint dwVersion = msg.ReadUInt32();

        MassiveMsg reply = new(MassiveMode.Write) { Opcode = MsgVersionAck };
        ServerBody? self = ServerArch.SelfBody;
        if (self == null)
        {
            reply.WriteByte(2).WriteByte(4);
            reply.SendTo(dwSessionId, false);
            return;
        }
        GatewayData.GetSessionPeerAddress(dwSessionId, out string ip, out uint dwIP, out _);
        if (PrivilegedIPManager.IsPrivilegedIP(dwIP))
        {
            Log.Printf(0x2000001, $"[GatewaySvr] Official IP Detected, Official IP Pass the 'In Service' Check ({GatewayData.IPv4ToString(dwIP)})");
        }
        else if (self.State != 5)
        {
            reply.WriteByte(2).WriteByte(4);
            reply.SendTo(dwSessionId, false);
            return;
        }

        CertModule? certModule = ServerArch.FindModuleByName(module);
        if (certModule == null || dwVersion == 0)
        {
            Log.Printf(0, $"someone tried to login with unknown client: [content id: {byContentId}, module name: {module}]");
            reply.WriteByte(2).WriteByte(1);
            Log.Printf(0x2000001, $"source ip for trying to exploit : {GatewayData.IPv4ToString(dwIP)}");
        }
        else
        {
            uint dwLatest = ModuleVersion.GetLatest(certModule.Id);
            if (GatewayData.ClientVersionIsBelowRequired(certModule, dwVersion))
            {
                reply.WriteByte(2).WriteByte(5);
            }
            else if (dwVersion > dwLatest)
            {
                Log.Printf(0, "client requested higher version than the latest version known to server! about to exploit?: " +
                              $"[contents: {byContentId}, module: {module}, requested ver: {dwVersion}, latest ver: {dwLatest}");
                reply.WriteByte(2).WriteByte(1);
                Log.Printf(0x2000001, $"source ip for trying to exploit : {ip}");
            }
            else if (dwVersion < dwLatest)
            {
                ServerBody? server = GatewayData.SelectPatchServer();
                if (server == null)
                {
                    Log.Printf(0, "can't find any available patch server!!!");
                    reply.WriteByte(2).WriteByte(3);
                }
                else
                {
                    reply.WriteByte(2).WriteByte(2);
                    reply.WriteString(server.Machine?.PublicIP ?? string.Empty);
                    reply.WriteUInt16(server.Port);
                    reply.WriteUInt32(dwLatest);
                    ModuleVersion.WritePatchFiles(reply, certModule.Id, dwVersion);
                }
            }
            else
            {
                reply.WriteByte(1);
            }
        }
        reply.SendTo(dwSessionId, false);
    }

    private static void InvalidVersionRequest(Msg msg, int nStep)
    {
        Log.Printf(0x1000000, $"certificate client module : invalid msg data ({nStep})");
        msg.SkipRemaining();
        Disconnect(msg.SessionId);
    }

    // 0xA101: farms (BYTE 1, BYTE ID, string name)..., BYTE 0, then the shards.
    private void OnMsg_6101(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Msg reply = new(MsgShardListAck);
        foreach (CertFarm farm in ServerArch.Farms ?? [])
        {
            reply.WriteByte(1);
            reply.WriteByte(farm.Id);
            reply.WriteString(farm.Name);
        }
        reply.WriteByte(0);
        GatewayData.GetSessionPeerAddress(msg!.SessionId, out uint dwIP);
        ShardConditionManager.WriteShardList(reply, PrivilegedIPManager.IsPrivilegedIP(dwIP));
        Engine.SendMsg(msg.SessionId, reply);
    }

    // 0xA104 (massive): the notices of the requested type; without one the type of the division
    // (1 for division 1, 2 otherwise).
    private void OnMsg_6104(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byType = msg!.UnreadSize >= 1
            ? msg.ReadByte()
            : (byte)(ServerArch.SelfBody?.DivisionId != 1 ? 2 : 1);
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = MsgNoticeAck };
        ArticleManager.Instance.WriteArticles(reply, byType);
        reply.SendTo(msg.SessionId, false);
    }

    // {BYTE n, n * (WORD shard, WORD users)}: the user counts of the shards.
    private void OnMsg_6105(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        int nCount = msg!.ReadByte();
        for (; nCount > 0; --nCount)
        {
            ushort wShardId = msg.ReadUInt16();
            ushort wUsers = msg.ReadUInt16();
            CertShard? shard = ServerArch.FindShard(wShardId);
            if (shard != null)
                shard.CurrentUsers = wUsers;
        }
    }

    // 0xA106: BYTE count, then (BYTE farm, DWORD address) per FarmManager.
    private void OnMsg_6106(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Msg reply = new(MsgFarmManagerAck);
        int nCount = Math.Min(GatewayData.FarmManagerAddrs.Count, 255);
        reply.WriteByte((byte)nCount);
        for (int i = 0; i < nCount; ++i)
        {
            reply.WriteByte(GatewayData.FarmManagerAddrs[i].FarmId);
            reply.WriteUInt32(GatewayData.FarmManagerAddrs[i].IP);
        }
        Engine.SendMsg(msg!.SessionId, reply);
    }

    // {BYTE content, string ID, string password, WORD shard}: the login is certified by a
    // certifier process (no answer here) or refused with 0xA102: {2, 7} unknown shard or content,
    // or no client address; {2, 6} address blocked for failed captchas or the job could not be
    // started; {2, 2, 2} the shard is not in service and the client is not privileged.
    private void OnMsg_6102(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.SessionId;
        if (IsClientRequestBlocked)
        {
            msg.SkipRemaining();
            Disconnect(dwSessionId);
            return;
        }
        byte byContentId = msg.ReadByte();
        string id = msg.ReadString();
        string password = msg.ReadString();
        ushort wShardId = msg.ReadUInt16();
        id = Ansi.ToLowerAscii(GatewayData.ReplaceQuotesWithSpace(id));

        CertShard? shard = ServerArch.FindShard(wShardId);
        ShardCondition? condition = ShardConditionManager.Find(wShardId);
        Msg reply = new(MsgLoginAck);
        if (shard == null || shard.ContentId != byContentId || condition == null ||
            !GatewayData.GetSessionPeerAddress(dwSessionId, out uint dwIP))
        {
            reply.WriteByte(2).WriteByte(7);
        }
        else if (IBUVIPBlockMgr.Instance.IsBlocked(dwIP))
        {
            reply.WriteByte(2).WriteByte(6);
        }
        else if (!PrivilegedIPManager.IsPrivilegedIP(dwIP) && condition.ServiceType != ShardCondition.ServiceOperating)
        {
            reply.WriteByte(2).WriteByte(2).WriteByte(2);
        }
        else
        {
            if (UserCertifier.StartJob(this, Owner!, dwSessionId, id, password, byContentId, wShardId) == 0)
                return;
            reply.WriteByte(2).WriteByte(6);
        }
        Engine.SendMsg(dwSessionId, reply);
    }

    // ---------------------------------------------------------------------------------------
    // Login results (context: the handle of the login's CertifyParam)

    // {DWORD, BYTE result}: 1 the account needs a captcha; otherwise BYTE error, mapped to
    // 0xA102.
    private void OnMsg_A200(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        msg!.ReadUInt32();
        byte byResult = msg.ReadByte();
        CertifyParam? param = CertifyParam.Find(dwContext);
        if (param == null)
        {
            msg.SkipRemaining();
            return;
        }
        if (byResult == 1)
        {
            RequestIBUVImage(param);
            return;
        }
        byte byError = msg.ReadByte();
        Engine.SendMsg(param.SessionId, BuildFindUserFailure(byError));
        Disconnect(param.SessionId);
        param.Release();
    }

    // 0xA102 {2, ...} of a FIND_CONTENT_USER error code.
    public static Msg BuildFindUserFailure(byte byError)
    {
        Msg reply = new(MsgLoginAck, true);
        reply.WriteByte(2);
        switch (byError)
        {
            case 1: reply.WriteByte(3); break;
            case 2: reply.WriteByte(8); break;
            case 3: reply.WriteByte(2).WriteByte(2); break;
            case 4: reply.WriteByte(2).WriteByte(4); break;
            case 5: reply.WriteByte(6); break;
            case 6: reply.WriteByte(9); break;
            default:
                Log.Printf(0x1000000, $"FIND_CONTENT_USER_ACK: Unknown ErrorCode : {byError}");
                reply.WriteByte(6);
                break;
        }
        return reply;
    }

    // {string ID, BYTE kind, BYTE close, DWORD failures, DWORD maximum}: kind 0 wrong password
    // (0xA102 {2, 1, failures, maximum}), kind 1 wrong captcha (0xA323 {2, failures, maximum}
    // and a new image unless the session is closed).
    private void OnMsg_A111(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        msg!.ReadString();
        byte byKind = msg.ReadByte();
        byte byClose = msg.ReadByte();
        uint dwFailures = msg.ReadUInt32();
        uint dwMaximum = msg.ReadUInt32();
        CertifyParam? param = CertifyParam.Find(dwContext);
        if (param == null)
            return;
        if (byKind == 0)
        {
            Msg reply = new(MsgLoginAck);
            reply.WriteByte(2).WriteByte(1);
            reply.WriteUInt32(dwFailures);
            reply.WriteUInt32(dwMaximum);
            Engine.SendMsg(param.SessionId, reply);
            if (byClose == 1)
            {
                Disconnect(param.SessionId);
                param.Release();
            }
            // The original keeps the record of a login that stays open (the client logs in again
            // with a new request); it is released here instead.
            else
            {
                param.Release();
            }
        }
        else if (byKind == 1)
        {
            Msg reply = new(MsgIBUVAnswerAck);
            reply.WriteByte(2);
            reply.WriteUInt32(dwFailures);
            reply.WriteUInt32(dwMaximum);
            Engine.SendMsg(param.SessionId, reply);
            if (byClose == 1)
            {
                Disconnect(param.SessionId);
                param.Release();
            }
            else
            {
                RequestIBUVImage(param);
            }
        }
        else
        {
            Log.Printf(0x1000000, $"OnMsg_A111: unknown validation kind {byKind}");
        }
    }

    // {string ID}: the account is valid; the login goes to the AgentServer chosen for it (0x6203
    // relayed), or fails with 0xA102 {2, 6} when there is no route.
    private void OnMsg_A112(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        CertifyParam? param = CertifyParam.Find(dwContext);
        if (param == null)
            return;
        if (param.Id != id)
            Log.Printf(0x1000000, $"OnMsg_A112: account mismatch ({param.Id}, {id})");
        Msg login = new(MsgAgentLoginReq);
        login.WriteUInt32(param.ClientIP);
        login.WriteString(param.Id);
        login.WriteString(param.Password);
        login.WriteUInt32(param.JID);
        login.WriteByte(param.SecPrimary);
        login.WriteByte(param.SecContent);
        login.WriteUInt16(param.W26C);
        login.WriteUInt32(param.Dw270);
        ushort wAgent = param.AgentBody?.Id ?? 0;
        if (param.AgentBody != null && RelayMsgToBody(login, wAgent, 0, 0, param.Handle))
            return;
        SendLoginAck(param.SessionId, true, 2, 6);
        Log.Printf(0x2000001, $"OnFRAMEWORKMSG_PROCESS_USER_VALIDATION_SUCCESS_ACK RelayMsg Failed (AgentSvrBodyID : {wAgent}, User Info ({param.JID}, {param.Id})");
        Disconnect(param.SessionId);
        param.Release();
    }

    // Answer of the login hand-over. {BYTE 1, DWORD token, WORD AgentServer body}: 0xA102 {1,
    // token, address of the AgentServer (the private one for clients in 192.168.0.x), WORD port};
    // otherwise 0xA102 {2, 6} and the session is closed.
    private void OnMsg_A203(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        CertifyParam? param = CertifyParam.Find(dwContext);
        if (param == null)
        {
            msg.SkipRemaining();
            return;
        }
        if (byResult == 1)
        {
            uint dwToken = msg.ReadUInt32();
            ushort wBodyId = msg.ReadUInt16();
            ServerBody? body = ServerArch.FindBody(wBodyId);
            if (body != null)
            {
                Msg reply = new(MsgLoginAck, true);
                reply.WriteByte(1);
                reply.WriteUInt32(dwToken);
                reply.WriteString(UsePrivateAddress(param.ClientIP) ? body.Machine?.PrivateIP : body.Machine?.PublicIP);
                reply.WriteUInt16(body.Port);
                Engine.SendMsg(param.SessionId, reply);
                param.Release();
                return;
            }
            Log.Printf(0x1000000, $"OnMsg_A203: unknown AgentServer body {wBodyId}");
        }
        FailLogin(param, 6);
    }

    // Clients in 192.168.0.x get the private address of the AgentServer.
    public static bool UsePrivateAddress(uint dwClientIP) => (dwClientIP & 0xFFFFFF) == 0xA8C0;

    // ---------------------------------------------------------------------------------------
    // Captcha

    // RequestIBUVImage: 0x6321 {context} to the queue of the IBUV process.
    private static void RequestIBUVImage(CertifyParam param)
    {
        Msg request = new(IBUVMsg.ImageReq);
        request.WriteUInt32(param.Handle);
        ProcessTask? task = IBUVProcess.Instance?.Owner;
        if (task == null || !task.Queue.Push(request))
            FailLogin(param, 6);
    }

    // Image of the IBUV process {DWORD context, BYTE result, (1:) BYTE, wstring code, WORD size,
    // image}: the code waits for the answer and the client gets 0x2322 {BYTE, WORD size, image}.
    // Otherwise 0xA102 {2, 6}, the session is closed and the record released.
    private void OnMsg_A321(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwParam = msg!.ReadUInt32();
        byte byResult = msg.ReadByte();
        CertifyParam? param = CertifyParam.Find(dwParam);
        if (param == null)
        {
            Log.Printf(0x2000001, "Invalid CertParam Pointer in OnFRAMEWORKMSG_IBUV_GENERATE_ACK");
            msg.SkipRemaining();
            return;
        }
        if (byResult == 1)
        {
            byte b = msg.ReadByte();
            param.IBUVCode = IBUVMsg.ReadWideString(msg);
            ushort wSize = msg.ReadUInt16();
            byte[] image = new byte[Math.Min((int)wSize, IBUVMsg.ImageSize)];
            msg.ReadBytes(image);
            msg.SkipRemaining();
            if (IBUVTemporalCertParamMgr.Instance.Register(param.SessionId, param))
            {
                Msg toUser = new(IBUVMsg.ImageToUser);
                toUser.WriteByte(b);
                toUser.WriteUInt16((ushort)image.Length);
                toUser.WriteBytes(image);
                Engine.SendMsg(param.SessionId, toUser);
                return;
            }
            SendLoginAck(param.SessionId, true, 2, 6);
            Log.Printf(0x2000001, $"Duplicated IBUV CertParam Registration Request!, User Info (Session: {param.SessionId}, Account: {param.Id})");
        }
        else
        {
            SendLoginAck(param.SessionId, true, 2, 6);
            Log.Printf(0x2000001, $"IBUV GENERATE Failed, User Info ({param.JID}, {param.Id})");
        }
        Disconnect(param.SessionId);
        param.Release();
    }

    // The client's captcha answer {string}: right, 0xA323 {1} and 0x6112 {ID} to the
    // GlobalManager; wrong, one more failure for the address and 0x6111 {ID, 1}. The
    // GlobalManager answers with 0xA112 / 0xA111. A failed relay gives 0xA102 {2, 6}.
    private void OnMsg_6323(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.SessionId;
        // The answer as bytes of the IBUV code page (1258), as the original converted it.
        int nLen = msg.ReadUInt16();
        byte[] answerBytes = new byte[Math.Min(nLen, msg.UnreadSize)];
        msg.ReadBytes(answerBytes);
        CertifyParam? param = IBUVTemporalCertParamMgr.Instance.FindBySession(dwSessionId);
        if (param == null)
        {
            SendLoginAck(dwSessionId, true, 2, 6);
            Log.Printf(0x2000001, "FRAMEWORKMSG_IMAGE_BASED_USER_VALIDATE_REQ Failed, No Registered CertParam!!");
            Disconnect(dwSessionId);
            return;
        }
        IBUVTemporalCertParamMgr.Instance.Remove(param.SessionId);
        string code = param.IBUVCode;
        param.IBUVCode = string.Empty;
        string answer = DecodeAnswer(answerBytes, IBUVProcess.Instance?.CodePageEncoding);
        if (code == answer)
        {
            IBUVIPBlockMgr.Instance.ClearFailures(param.ClientIP);
            Msg ack = new(MsgIBUVAnswerAck);
            ack.WriteByte(1);
            Engine.SendMsg(dwSessionId, ack);

            Msg relay = new(MsgValidationOkReq);
            relay.WriteString(param.Id);
            if (!RelayMsgToBody(relay, GatewayData.GlobalManagerBodyId, 0, 0, param.Handle))
            {
                Log.Printf(0x2000000, "[OnFRAMEWORKMSG_IMAGE_BASED_USER_VALIDATE_REQ] RelayMsg Failed");
                SendLoginAck(param.SessionId, false, 2, 6);
                Disconnect(param.SessionId);
                param.Release();
            }
        }
        else
        {
            IBUVIPBlockMgr.Instance.AddFailure(param.ClientIP);
            Msg relay = new(MsgValidationFailReq);
            relay.WriteString(param.Id);
            relay.WriteByte(1);
            if (!RelayMsgToBody(relay, GatewayData.GlobalManagerBodyId, 0, 0, param.Handle))
            {
                Log.Printf(0x2000000, "[OnFRAMEWORKMSG_IMAGE_BASED_USER_VALIDATE_REQ] RelayMsg Failed");
                SendLoginAck(param.SessionId, false, 2, 6);
                param.Release();
            }
        }
    }

    // MultiByteToWideChar of the answer into 255 characters.
    public static string DecodeAnswer(byte[] bytes, System.Text.Encoding? codePage)
    {
        string answer = (codePage ?? Ansi.Encoding).GetString(bytes);
        int nEnd = answer.IndexOf('\0');
        if (nEnd >= 0)
            answer = answer[..nEnd];
        return answer.Length > 255 ? answer[..255] : answer;
    }

    // ---------------------------------------------------------------------------------------
    // Server packets

    // 0xA306 (massive): BYTE result (2: failed), then the module versions and the patch files of
    // the DivisionManager, each as (record, BYTE more)... after a first BYTE more.
    private void OnMsg_A306(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (massive == null)
        {
            msg?.SkipRemaining();
            return;
        }
        if (massive.ReadByte() == 2)
        {
            Log.Printf(0x2000000, "cannot retrieve module version data from divisionmanager");
            return;
        }
        List<ModuleVersionRecord> modules = [];
        List<ModuleVersionFile> files = [];
        while (massive.ReadByte() != 0)
        {
            ModuleVersionRecord record = new();
            massive.Read(record.Raw);
            modules.Add(record);
        }
        while (massive.ReadByte() != 0)
        {
            ModuleVersionFile file = new();
            massive.Read(file.Raw);
            files.Add(file);
        }
        ModuleVersion.FreeAllData();
        ModuleVersion.StoreAndIndexLists(files, modules);
        Log.Printf(0, "retrieve module version data from divisionmanager");
    }

    // Relayed: reloads the notices, answers 0xA307.
    private void OnMsg_6307(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ArticleManager.ReloadFromDB();
        SendRelayReply(msg!.SessionId, dwRelayId, new Msg(MsgReloadArticleAck));
    }

    // Relayed: the patch files are ready; closed sessions are cleaned up, state 4, 0xA309 {1}.
    private void OnMsg_6308(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Engine.CleanupDisconnectedSessions();
        ServerApp.Current!.SetServerState(4);
        Msg reply = new(MsgPatchDoneAck);
        reply.WriteByte(1);
        SendRelayReply(msg!.SessionId, dwRelayId, reply);
        Log.Printf(0, "preparing patch is completed !!!");
    }

    // Relayed {WORD shard}: reloads the service type of the shard (0: all), answers 0xA312 {1}.
    private void OnMsg_6312(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wShardId = msg!.ReadUInt16();
        ShardConditionManager.RefreshServiceType(wShardId);
        Msg reply = new(MsgShardServiceAck);
        reply.WriteByte(1);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }
}
