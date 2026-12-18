using OpenVSRO.BSNet;
using OpenVSRO.GatewayServer.Protocol;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// The multiprocess user certifier (UserCertifier.cpp).
//
// A login request (0x6102) becomes a UserCertifierJob that the main process hands to one of the
// 30 certifier processes (ServerProcessOverlap, round-robin). There Prepare checks the client
// session and Execute runs the certification handler of this server's division (CertifyDB).
// Back on the main process OnComplete (handler result Ok) hands the login to an AgentServer of
// the shard through the GlobalManager (0x6200); OnFail reports a wrong password to the
// GlobalManager (0x6111) or answers the client with 0xA102 {2, ...}.
public sealed class UserCertifierJob : OverlapJobLocal
{
    // Relayed to the GlobalManager: {DWORD client address, DWORD JID, BYTE content}; its answer
    // is 0xA203.
    public const ushort MsgLoginGrantReq = 0x6200;

    public CertifyParam? Param { get; private set; }
    public int ProcessIndex { get; private set; }   // certifier process (0..29) = DB connection index
    public ushort ShardId { get; private set; }
    public int Result { get; private set; } = CertifyResult.Error;
    private long _certifyStart;
    public uint CertifyElapsed { get; private set; }

    // Init, then a new certification record for the session. False when the client address
    // cannot be read.
    public bool Setup(ProcessTask owner, int nProcessIndex, uint dwSessionId, string id, string password,
                      byte byContentId, ushort wShardId)
    {
        Init(owner);
        if (!GatewayData.GetSessionPeerAddress(dwSessionId, out uint dwIP))
            return false;
        ProcessIndex = nProcessIndex;
        ShardId = wShardId;
        Param?.Release();
        CertifyParam param = CertifyParam.Alloc();
        param.ContentId = byContentId;
        param.Id = id;
        param.Password = password;
        param.SessionId = dwSessionId;
        param.ClientIP = dwIP;
        if (byContentId == 2 || byContentId == 24)
            param.FreeParam = new CertifyFreeParam();
        Param = param;
        _certifyStart = Environment.TickCount64;
        CertifyElapsed = 0;
        return true;
    }

    public override void ReturnToPool()
    {
        // A record the job still holds (a job that never got its answer) is dropped.
        Param?.Release();
        Param = null;
        base.ReturnToPool();
    }

    // UserCertifier_IsSessionStillValid: the session is open and still has the address of the
    // request; a session with another address is closed.
    public bool IsSessionStillValid()
    {
        if (Param == null || NetEngine.Current == null)
            return false;
        if (NetEngine.Current.GetSessionSocketState(Param.SessionId) == -1)
            return false;
        if (!GatewayData.GetSessionPeerAddress(Param.SessionId, out uint dwIP))
            return false;
        if (dwIP != Param.ClientIP)
        {
            NetEngine.Current.DisconnectSession(Param.SessionId, CloseReason.IntentionalKill);
            return false;
        }
        return true;
    }

    public override bool Prepare() => IsSessionStillValid();

    // RunCertify: the certification handler; true for Ok.
    public override bool Execute()
    {
        if (Param == null)
            return false;
        Result = CertifyDB.Certify(ProcessIndex, Param);
        return Result == CertifyResult.Ok;
    }

    private void TakeElapsed()
    {
        CertifyElapsed = (uint)(Environment.TickCount64 - _certifyStart);
        GatewayData.AddTimingStat(CertifyElapsed);
    }

    private static void SendLoginAck(uint dwSessionId, byte byResult, byte byCode)
    {
        Msg reply = new(GatewayOpcodes.LoginAck);
        reply.WriteByte(byResult);
        reply.WriteByte(byCode);
        NetEngine.Current?.SendMsg(dwSessionId, reply);
    }

    private void DropParam()
    {
        Param?.Release();
        Param = null;
    }

    // ForwardLoginToAgentServer: the account was certified. The login goes to an AgentServer of
    // the shard through the GlobalManager, 0x6200 {DWORD address, DWORD JID, BYTE content of the
    // shard}, or the client gets 0xA102 {2, code} (CheckAgentLogin).
    public override bool OnComplete()
    {
        TakeElapsed();
        if (IsSessionStillValid())
        {
            CertifyParam param = Param!;
            param.AgentBody = ShardConditionManager.PickAgentServer(ShardId);
            byte byCode = CheckAgentLogin(param, out byte byContent);
            if (byCode == 0)
            {
                GatewayData.GetSessionPeerAddress(param.SessionId, out _, out param.ClientIP, out param.ClientPort);
                Msg login = new(MsgLoginGrantReq);
                login.WriteUInt32(param.ClientIP);
                login.WriteUInt32(param.JID);
                login.WriteByte(byContent);
                GatewayMainProcess main = GatewayMainProcess.Instance!;
                if (!main.RelayMsgToBody(login, GatewayData.GlobalManagerBodyId, 0, 0, param.Handle))
                {
                    Log.Printf(0x2000000, "[MultiprocessUserCertifier] RelayMsg Failed");
                    SendLoginAck(param.SessionId, 2, 6);
                    param.Release();
                }
                Param = null;
                return true;
            }
            SendLoginAck(param.SessionId, 2, byCode);
        }
        DropParam();
        return false;
    }

    // The checks before the hand-over; 0 when the login may go on, then byContent is the content
    // ID of the AgentServer's shard. 4 no AgentServer, 6 no age check record, 10 / 11 too young
    // for the shard (11: test shard, name with "#$T"), 5 shard full, 13 GM account without
    // privileged address.
    public static byte CheckAgentLogin(CertifyParam param, out byte byContent)
    {
        byContent = 0;
        CertShard? shard = param.AgentBody?.Shard;
        if (shard == null)
            return 4;
        byContent = shard.ContentId;
        if ((byContent == 2 || byContent == 24) && !param.Id.Contains("#$", StringComparison.Ordinal))
        {
            if (param.FreeParam == null)
            {
                Log.Printf(0x2000000, "[MultiprocessUserCertifier] m_pCertParam == NULL || m_pCertParam->dwFreeParam1 == NULL");
                return 6;
            }
            bool bTestShard = shard.Name.Contains("#$T", StringComparison.Ordinal);
            int nAge = param.FreeParam.Age;
            if (param.ContentId != 24)
            {
                if (nAge < 15)
                    return (byte)(bTestShard ? 11 : 10);
                if (nAge < 18 && !bTestShard)
                    return 10;
            }
        }
        if (shard.CurrentUsers >= shard.MaxUser)
        {
            // The original passes the content security group and the setting value in this order.
            uint dwIgnore = CertData.GetIgnoreShardMaxUserValue();
            if (!CertData.ContainsIP(param.SecContent, dwIgnore))
                return 5;
        }
        if ((param.SecContent != 3 || param.SecPrimary != 3) && !PrivilegedIPManager.IsPrivilegedIP(param.ClientIP))
        {
            Log.Printf(0x2000000, $"[{param.Id}] login refused (GM cannot login from the PC that has not privileged ip) - {GatewayData.IPv4ToString(param.ClientIP)}");
            return 13;
        }
        return 0;
    }

    // OnCertifyComplete: the handler failed. A wrong password goes to the GlobalManager
    // (0x6111 {ID, 0}), which counts the failures and answers with 0xA111; everything else is
    // answered here. The record is released unless the relay took it.
    public override bool OnFail()
    {
        TakeElapsed();
        if (!IsSessionStillValid())
        {
            DropParam();
            return false;
        }
        CertifyParam param = Param!;
        if (Result == CertifyResult.WrongPassword)
        {
            Msg msg = new(GatewayOpcodes.ValidationFailReq);
            msg.WriteString(param.Id);
            msg.WriteByte(0);
            if (!GatewayMainProcess.Instance!.RelayMsgToBody(msg, GatewayData.GlobalManagerBodyId, 0, 0, param.Handle))
            {
                Log.Printf(0x2000000, "[MultiprocessUserCertifier] RelayMsg Failed");
                SendLoginAck(param.SessionId, 2, 6);
                DropParam();
                return true;
            }
        }
        else
        {
            SendLoginFailure(param, Result);
            param.Release();
        }
        Param = null;
        return true;
    }

    // UserCertifier_SendLoginFailure
    public static void SendLoginFailure(CertifyParam param, int nResult)
    {
        NetEngine.Current?.SendMsg(param.SessionId, BuildLoginFailure(param, nResult));
    }

    public static Msg BuildLoginFailure(CertifyParam param, int nResult)
    {
        Msg reply = new(GatewayOpcodes.LoginAck);
        reply.WriteByte(2);
        switch (nResult)
        {
            case CertifyResult.Result2:
                reply.WriteByte(2);
                reply.WriteByte(2);
                break;
            case CertifyResult.NoAccount:
                reply.WriteByte(2);
                reply.WriteByte(3);
                Log.Printf(0x1000000, $"there is no account info [{param.Id}]");
                break;
            case CertifyResult.Blocked:
                reply.WriteByte(2);
                reply.WriteByte(1);
                reply.WriteString(param.BlockReason);
                reply.WriteBytes(param.BlockEnd.AsSpan(0, CertifyParam.BlockEndSize));
                Log.Printf(0x1000000, $"user blocked [{param.Id}]");
                break;
            default:
                Log.Printf(0x2000000, $"cannot certify user : unstable server condition ({nResult})");
                reply.WriteByte(6);
                break;
        }
        return reply;
    }
}

// The 30 certifier processes (task TaskCertifierFirst + i) with a round-robin cursor.
public static class UserCertifier
{
    public const uint TaskCertifierFirst = 0x0100000A;
    public const int ProcessCount = 30;

    private static readonly List<(uint TaskId, ProcessTask Task)> s_tasks = [];
    private static int s_next;

    // UserCertifier_InitProcessOverlapPool: registers and starts the certifier processes. False
    // when one cannot be started.
    public static bool InitProcessPool(NetEngine engine)
    {
        for (int i = 0; i < ProcessCount; ++i)
        {
            uint dwTaskId = TaskCertifierFirst + (uint)i;
            if (!engine.RegisterProactor(dwTaskId, new ServerProcessOverlap(), null) ||
                !engine.StartProactorWorkers(dwTaskId, 1))
            {
                return false;
            }
            s_tasks.Add((dwTaskId, engine.GetProactor(dwTaskId)!));
        }
        s_next = 0;
        return true;
    }

    // UserCertifierMap_NextCyclic: the next certifier process (wrapping).
    public static (uint TaskId, ProcessTask Task) NextProcess()
    {
        s_next = (s_next + 1) % s_tasks.Count;
        return s_tasks[s_next];
    }

    // UserCertifier_StartJob: certifies the login on the next certifier process; the answer goes
    // to the main process. 0 when the job was sent, Error otherwise.
    public static int StartJob(ServerProcessBase main, ProcessTask ownerTask, uint dwSessionId, string id,
                               string password, byte byContentId, ushort wShardId)
    {
        if (s_tasks.Count == 0)
            return CertifyResult.Error;
        (uint dwTaskId, ProcessTask task) = NextProcess();
        UserCertifierJob job = new();
        job.AcquireId();
        if (!job.Setup(ownerTask, (int)(dwTaskId - TaskCertifierFirst), dwSessionId, id, password, byContentId, wShardId))
        {
            job.ReturnToPool();
            return CertifyResult.Error;
        }
        // SendOverlapJob recycles the job on queue failure.
        if (!main.SendOverlapJob(job, task))
            return CertifyResult.Error;
        return 0;
    }
}
