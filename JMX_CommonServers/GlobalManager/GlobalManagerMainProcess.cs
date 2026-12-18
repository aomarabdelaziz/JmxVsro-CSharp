using System.Runtime.InteropServices;
using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Billing;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// Main process of GlobalManager (task TaskMain): the content users (logins of the AgentServers),
// the shard requests, billing, punishments, the user validation, the silk history requests
// (passed to the slave) and the daily play time reset. Messages it has no handler for go to the
// service manager (SMC requests and the answers of their relays).
public sealed class GlobalManagerMainProcess : ServerProcessMain
{
    public const ushort MsgUserCheckReq = 0x6200;
    public const ushort MsgUserCheckAck = 0xA200;
    public const ushort MsgUserLoginReq = 0x6201;
    public const ushort MsgUserLoginAck = 0xA201;
    public const ushort MsgUserLogoutReq = 0x6202;
    public const ushort MsgUserLogoutAck = 0xA202;
    public const ushort MsgCheckCharNameReq = 0x620B;
    public const ushort MsgShardUsersReq = 0x620C;
    public const ushort MsgShardUsersAck = 0xA20C;
    public const ushort MsgCharCreateReq = 0x620E;
    public const ushort MsgCharCreateAck = 0xA20E;
    public const ushort MsgCharDeleteReq = 0x620F;
    public const ushort MsgCharDeleteAck = 0xA20F;
    public const ushort MsgCharRenameReq = 0x6210;
    public const ushort MsgCharRenameAck = 0xA210;
    public const ushort MsgValidationFailedReq = 0x6111;
    public const ushort MsgValidationFailedAck = 0xA111;
    public const ushort MsgValidationPassedReq = 0x6112;
    public const ushort MsgValidationPassedAck = 0xA112;
    public const ushort MsgModuleVersionReq = 0x6306;
    public const ushort MsgBilling6900Req = 0x6900;
    public const ushort MsgBilling6900Ack = 0xA900;
    public const ushort MsgBilling6904Req = 0x6904;
    public const ushort MsgBilling6904Ack = 0xA904;
    public const ushort MsgPunishmentReq = 0x6318;
    public const ushort MsgPunishmentAck = 0xA318;
    public const ushort MsgSlaveJob = 0x6319;
    public const ushort MsgSilkHistoryReq = 0x631A;
    public const ushort MsgSilkHistoryParam = 0xA31C;
    public const ushort MsgDivisionNotify = 0x631C;
    public const ushort MsgPlayTimeRestart = 0x2320;
    public const ushort MsgBroadcastToShards = 0x2327;
    public const ushort MsgPlayTimeReset = 0x231F;

    public const byte TimerShardUserCount = 0x1E;   // 1 s
    public const byte TimerCash = 0x1F;             // 5 s
    public const byte TimerShardStatus = 0x20;      // 10 s
    public const byte TimerShardUser = 0x21;        // 300 s
    public const byte TimerPunishment = 0x22;       // 60 s
    public const byte TimerPlayTimeReset = 0x23;    // at midnight
    public const byte TimerValidationDay = 0x28;    // 1 s

    public const string BillingIni = "./billing.ini";

    public static GlobalManagerMainProcess? Instance { get; private set; }

    public readonly ServiceManagerProcess SM = new();
    public IBillingMgr? BillingMgr { get; private set; }
    public int LastPlayTimeReset;           // __time32_t of the last daily reset
    private long _cashTick;
    private long _shardStatusTick;
    private static readonly string s_unknownShardText = Ansi.Encoding.GetString([0xBE, 0xC6, 0xBB, 0xD4, 0xBD, 0xCE]);

    protected override string RuntimeClassName => "CGlobalManagerMainProcess";

    // The base initialisation, then the billing manager (./billing.ini), which must start.
    public override bool Initialize(ProcessTask owner, object? param)
    {
        if (!base.Initialize(owner, param))
            return false;
        BillingMgr = null;
        Instance = this;
        CreateBillingMgr();
        if (!BillingMgr!.Start())
        {
            Log.Printf(0x2000000, "BillingMgr- Failed to Start Service!");
            return false;
        }
        Log.Printf(0, "BillingMgr- Service Initialized!");
        return true;
    }

    public override void SignalStop()
    {
        if (BillingMgr != null)
        {
            BillingMgr.Stop();
            Log.Printf(0, "BillingMgr- Service Terminated!");
        }
        DestroyBillingMgr();
        base.SignalStop();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, EntryPoint = "GetPrivateProfileIntA")]
    private static extern uint GetPrivateProfileInt(string section, string key, int nDefault, string file);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, EntryPoint = "GetPrivateProfileStringA")]
    private static extern uint GetPrivateProfileString(string section, string key, string def, StringBuilder buffer,
                                                       uint nSize, string file);

    // [billing] type (0 dummy, 1 standard), port, poolsize, ip of ./billing.ini.
    private bool CreateBillingMgr()
    {
        uint nType = GetPrivateProfileInt("billing", "type", 0, BillingIni);
        ushort wPort = (ushort)GetPrivateProfileInt("billing", "port", 18810, BillingIni);
        ushort wPoolSize = (ushort)GetPrivateProfileInt("billing", "poolsize", 0x2000, BillingIni);
        StringBuilder address = new(16);
        GetPrivateProfileString("billing", "ip", "127.0.0.1", address, 16, BillingIni);
        if (nType != 0)
            Log.Printf(0, $"BILLING SERVER[type: {nType}, ip: {address}, port: {wPort}]");
        else
            Log.Printf(0, "BILLING SERVER[dummy]");
        BillingMgr = nType == 1 ? new StandardBillingMgr(this) : new DummyBillingMgr();
        if (!BillingMgr.Initialize(address.ToString(), wPort, wPoolSize))
        {
            Log.Printf(0x2000000, "BillingMgr- Initialization Failure!");
            return false;
        }
        Log.Printf(0, "BillingMgr- Created!");
        return true;
    }

    private void DestroyBillingMgr()
    {
        if (BillingMgr == null)
            return;
        BillingMgr.Stop();
        BillingMgr.Cleanup();
        BillingMgr.Release();
        BillingMgr = null;
        Log.Printf(0, "BillingMgr- Destroyed!");
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(MsgUserLoginReq, OnMsg_6201);
        RegisterHandler(MsgUserCheckReq, OnMsg_6200);
        RegisterHandler(MsgUserLogoutReq, OnMsg_6202);
        RegisterHandler(MsgCheckCharNameReq, OnMsg_620B);
        RegisterHandler(MsgModuleVersionReq, OnMsg_6306);
        RegisterHandler(MsgShardUsersReq, OnMsg_620C);
        RegisterHandler(0xAA00, OnMsg_Ignore);
        RegisterHandler(MsgCharCreateReq, (m, r, c, x) => ManageShardCharacter(m!, r, 0, MsgCharCreateAck));
        RegisterHandler(MsgCharDeleteReq, (m, r, c, x) => ManageShardCharacter(m!, r, 1, MsgCharDeleteAck));
        RegisterHandler(MsgCharRenameReq, (m, r, c, x) => ManageShardCharacter(m!, r, 2, MsgCharRenameAck));
        RegisterHandler(MsgBilling6900Req, OnMsg_6900);
        RegisterHandler(0x6901, OnMsg_Ignore);
        RegisterHandler(0xA902, OnMsg_Skip);
        RegisterHandler(0xA903, OnMsg_Skip);
        RegisterHandler(MsgBilling6904Req, OnMsg_6904);
        RegisterHandler(0xA905, OnMsg_A905);
        RegisterHandler(MsgPunishmentReq, OnMsg_6318);
        RegisterHandler(0xA317, OnMsg_Skip);
        RegisterHandler(MsgValidationFailedReq, OnMsg_6111);
        RegisterHandler(MsgValidationPassedReq, OnMsg_6112);
        RegisterHandler(MsgSilkHistoryReq, OnMsg_631A);
        RegisterHandler(MsgSilkHistoryParam, OnMsg_A31C);
        RegisterHandler(MsgPlayTimeRestart, OnMsg_2320);
        RegisterHandler(MsgBroadcastToShards, OnMsg_2327);
        SM.Init(Owner);
        RegisterTimer(TimerShardUserCount, 1000, OnShardUserCountTimer);
        RegisterTimer(TimerCash, 5000, OnCashTimer);
        RegisterTimer(TimerShardStatus, 10000, OnShardStatusTimer);
        RegisterTimer(TimerShardUser, 300000, OnShardUserTimer);
        SchedulePlayTimeReset(false);
        RegisterTimer(TimerValidationDay, 1000, OnValidationDayTimer);
        _cashTick = Environment.TickCount64;
        _shardStatusTick = Environment.TickCount64;
    }

    // The punishment timer, registered once the punishments are loaded.
    public void RegisterPunishmentTimer() => RegisterTimer(TimerPunishment, 60000, OnPunishmentTimer);

    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (!SM.Dispatch(msg, massive, dwRelayId, dwContext))
            base.OnUnhandledMsg(msg, dwRelayId, dwContext, massive);
    }

    protected override void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
        switch (wOpcode)
        {
            case 0x6318:
            case 0x6902:
            case 0x6903:
            case 0x6905:
            case 0x6A00:
            case 0xA317:
            case 0xA902:
                return;
            case 0xA111:
            case 0xA112:
                Log.Printf(0x1000000, $"IBUV Ack[{wOpcode}] Relay failed!");
                return;
        }
        SM.OnRelayFailed(wOpcode, dwContext);
    }

    // State 5 when every cord of this server is up (status 2 or 3), else 4. A FarmManager
    // coming up triggers the play time reset when the last one was not today (checked for every
    // connected cord before the first one that is not).
    protected override void OnCordEstablished(ServerCord cord, ServerBody? peer)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self == null)
            return;
        bool bAllUp = true;
        CertModule? farmManager = ServerArch.FindModuleByName("FarmManager");
        foreach (ServerCord c in ServerArch.CollectCordsForBody(self.Id))
        {
            if (c.Status != 2 && c.Status != 3)
            {
                bAllUp = false;
                break;
            }
            if (peer?.Module == farmManager && IsPlayTimeResetDue())
                OnPlayTimeResetTimer(TimerShardUser);
        }
        ServerArch.SetBodyStateAndBroadcast(bAllUp ? 5 : 4, self.Id, 0);
    }

    protected override void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self == null)
            return;
        bool bAllUp = true;
        foreach (ServerCord c in ServerArch.CollectCordsForBody(self.Id))
        {
            if (c.Status != 2 && c.Status != 3)
            {
                bAllUp = false;
                break;
            }
        }
        ServerArch.SetBodyStateAndBroadcast(bAllUp ? 5 : 4, self.Id, 0);
        SM.OnCordClosed();
    }

    // An AgentServer that leaves service takes its users with it.
    protected override void OnServerBodyStateChanged(ServerBody body, int nOldState)
    {
        if (body.Module != ServerArch.FindModuleByName("AgentServer"))
            return;
        if (nOldState == 5 && body.State != 5)
        {
            int nUsers = ContentUserManager.Instance.UnregisterByAgent(body.Id);
            Log.Printf(0x2000001, $"agent server is broken !!. all associated user is unregistered : {nUsers}");
        }
    }

    protected override void OnSessionClosed(uint dwSessionId) => SM.OnSessionClosed(dwSessionId);

    protected override void OnFileDone(uint dwSessionId, uint dwParam) => SM.OnFileDone(dwSessionId);

    protected override void OnFileFailed(uint dwSessionId) => SM.OnFileFailed();

    // -----------------------------------------------------------------------------------------
    // Helpers

    private static string FormatMAC(ReadOnlySpan<byte> mac) =>
        $"{mac[0]:X2}-{mac[1]:X2}-{mac[2]:X2}-{mac[3]:X2}-{mac[4]:X2}-{mac[5]:X2}";

    // ContentUser_SetRequest: the AgentServer session and relay of the user's billing request.
    private static void SetRequest(uint dwJID, uint dwSessionId, uint dwRelayId)
    {
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user != null)
        {
            user.SessionId = dwSessionId;
            user.RelayId = dwRelayId;
        }
    }

    // CGlobalManager::PostToSlave
    public static void PostToSlave(Msg msg) => GlobalManagerSlave.Instance?.Owner?.Queue.Push(msg);

    private void OnMsg_Ignore(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
    }

    private void OnMsg_Skip(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) => msg?.SkipRemaining();

    // -----------------------------------------------------------------------------------------
    // Content users

    private void OnMsg_2320(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user != null)
            user.PlayTime.Time = GmUtil.Now32();
    }

    // {IP, JID, account, content, shard, AgentServer, MAC (6), WORD play time, DWORD time}:
    // the user is registered and passed to the billing manager. 0xA201 {JID, 1, IP type, WORD
    // play time} or {JID, 2, error}; none when the billing manager answers later (2).
    private void OnMsg_6201(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwIP = msg!.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        string id = msg.ReadString();
        byte byContentId = msg.ReadByte();
        ushort wShardId = msg.ReadUInt16();
        ushort wAgentBodyId = msg.ReadUInt16();
        Span<byte> mac = stackalloc byte[6];
        msg.ReadBytes(mac);
        string strMAC = FormatMAC(mac);

        ContentUser user = new()
        {
            IP = dwIP,
            JID = dwJID,
            ID = id,
            ContentId = byContentId,
            ShardId = wShardId,
            AgentBodyId = wAgentBodyId,
            MAC = strMAC,
            IPType = 0,
        };
        ushort wPlayTime = msg.ReadUInt16();
        uint dwTime = msg.ReadUInt32();
        // Only the play time of today is kept; the start time stays 0 then.
        if (GmUtil.IsNotToday(unchecked((int)dwTime)))
            user.PlayTime.SetNow();
        else
            user.PlayTime.PlayTime = wPlayTime;

        byte byError = ContentUserManager.Instance.Register(user);
        if (byError != 0)
        {
            Msg fail = new(MsgUserLoginAck);
            fail.WriteUInt32(dwJID);
            fail.WriteByte(2);
            fail.WriteByte(byError);
            SendRelayReply(msg.SessionId, dwRelayId, fail);
            return;
        }

        Msg billing = new(MsgUserLoginReq);
        billing.WriteUInt32(dwIP);
        billing.WriteUInt32(dwJID);
        billing.WriteString(id);
        billing.WriteByte(byContentId);
        billing.WriteUInt16(wShardId);
        billing.WriteUInt16(wAgentBodyId);
        billing.WriteString(strMAC);
        SetRequest(dwJID, msg.SessionId, dwRelayId);
        int nResult = BillingMgr!.ProcessMsg(billing, msg.SessionId, dwRelayId);
        if (nResult != 2)
        {
            Msg reply = new(MsgUserLoginAck);
            reply.WriteUInt32(dwJID);
            if (nResult == 0)
            {
                reply.WriteByte(2);
                reply.WriteByte(6);
            }
            else
            {
                reply.WriteByte(1);
                reply.WriteByte(user.IPType);
                reply.WriteUInt16(user.PlayTime.PlayTime);
            }
            SendRelayReply(msg.SessionId, dwRelayId, reply);
        }
    }

    // {IP, JID, BYTE}: may the user log in? 0xA200 {JID, 1} or {JID, 2, error}.
    private void OnMsg_6200(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwIP = msg!.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        msg.ReadByte();
        Msg reply = new(MsgUserCheckAck);
        reply.WriteUInt32(dwJID);
        if (!BillingMgr!.IsReady())
        {
            reply.WriteByte(2);
            reply.WriteByte(6);
        }
        else
        {
            byte byError = ContentUserManager.Instance.CheckLogin(dwJID, dwIP);
            if (byError != 0)
            {
                reply.WriteByte(2);
                reply.WriteByte(byError);
            }
            else
            {
                reply.WriteByte(1);
            }
        }
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // (massive) {WORD count, count JIDs}: logouts, passed to the billing manager ({1, JID} for
    // one user, else parts of up to 1000 as {2, WORD n, n JIDs}); answered with the same list.
    private void OnMsg_6202(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        MassiveMsg m = massive!;
        ushort wCount = m.ReadUInt16();
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = MsgUserLogoutAck };
        reply.WriteUInt16(wCount);
        if (wCount == 1)
        {
            uint dwJID = m.ReadUInt32();
            reply.WriteUInt32(dwJID);
            Msg billing = new(MsgUserLogoutReq);
            billing.WriteByte(1);
            billing.WriteUInt32(dwJID);
            if (ContentUserManager.Instance.Unregister(dwJID, out _))
                BillingMgr!.ProcessMsg(billing, 0, 0);
        }
        else
        {
            // In parts of up to 1000 JIDs (one empty part for a count of 0).
            ushort wLeft = wCount;
            do
            {
                ushort wPart = wLeft >= 1000 ? (ushort)1000 : wLeft;
                Msg billing = new(MsgUserLogoutReq);
                billing.WriteByte(2);
                billing.WriteUInt16(wPart);
                for (int i = wPart; i > 0; --i)
                {
                    uint dwJID = m.ReadUInt32();
                    reply.WriteUInt32(dwJID);
                    billing.WriteUInt32(dwJID);
                    ContentUserManager.Instance.Unregister(dwJID, out _);
                }
                BillingMgr!.ProcessMsg(billing, 0, 0);
                wLeft = (ushort)(wLeft - wPart);
            } while (wLeft != 0);
        }
        SendRelayReplyMassive(m.SessionId, dwRelayId, reply);
    }

    // (massive) {WORD shard, WORD count, users}: the users of a shard (after the GlobalManager
    // restarted); answered 0xA20C.
    private void OnMsg_620C(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (massive == null)
            return;
        Msg billing = new(MsgShardUsersReq);
        ushort wShardId = massive.ReadUInt16();
        ushort wCount = massive.ReadUInt16();
        Log.Printf(0x2000001, $"shard id({wShardId}) count({wCount})");
        CertShard? shard = ServerArch.FindShard(wShardId);
        if (shard == null)
        {
            // The Korean text of the original (code page 949 bytes) with its source path and line.
            Log.Printf(0x2000000, $"{s_unknownShardText} D:\\WORK2005\\Source\\JMX_CommonServers\\GlobalManager\\GlobalManager.cpp(1597)");
        }
        else
        {
            byte[] mac = new byte[6];
            for (int i = wCount; i > 0; --i)
            {
                ContentUser user = new()
                {
                    IP = massive.ReadUInt32(),
                    JID = massive.ReadUInt32(),
                    ID = GmUtil.ReadMassiveString(massive),
                    AgentBodyId = massive.ReadUInt16(),
                };
                massive.Read(mac);
                ushort wPlayTime = massive.ReadUInt16();
                user.PlayTime.Time = GmUtil.Now32();
                user.ShardId = wShardId;
                user.PlayTime.PlayTime = wPlayTime;
                user.ContentId = shard.ContentId;
                user.MAC = FormatMAC(mac);
                ContentUserManager.Instance.Register(user);
            }
            BillingMgr!.ProcessMsg(billing, 0, 0);
            Log.Printf(0x2000001, $"concurrent shard user {wCount} added : shard id {shard.Name}");
        }
        SendRelayReply(massive.SessionId, dwRelayId, new Msg(MsgShardUsersAck));
    }

    // -----------------------------------------------------------------------------------------
    // Shard requests

    private void OnMsg_620B(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        OverlapJobCheckCharName job = OverlapJobCheckCharName.Alloc();
        job.Setup(Owner, msg!, msg!.SessionId, dwRelayId);
        SendOverlapJob(job, null);
    }

    // The module versions for a GatewayServer, DownloadServer or FarmManager (from state 4).
    private void OnMsg_6306(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self == null || self.State < 4)
            return;
        OverlapJobModuleVersionData job = OverlapJobModuleVersionData.Alloc();
        job.Setup(Owner, msg!.SessionId);
        SendOverlapJob(job, null);
    }

    // 0x620E / 0x620F / 0x6210 {WORD shard, ...}: a character job; {2} when the shard is unknown
    // or the request cannot be read.
    private void ManageShardCharacter(Msg msg, uint dwRelayId, byte byType, ushort wAckOpcode)
    {
        ushort wShardId = msg.ReadUInt16();
        OverlapJobManageShardCharacterData? job = null;
        if (ServerArch.FindShard(wShardId) != null)
        {
            job = OverlapJobManageShardCharacterData.Alloc();
            if (job.Setup(Owner, msg, dwRelayId, byType, wShardId))
            {
                SendOverlapJob(job, null);
                return;
            }
        }
        Msg reply = new(wAckOpcode);
        reply.WriteByte(2);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
        job?.ReturnToPool();
    }

    // {string account, BYTE check (0 login, 1 IBUV, 2 MOTP)}: a failed validation;
    // 0xA111 {account, check, punished, DWORD tolerance, DWORD failures}.
    private void OnMsg_6111(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwCount = 0;
        uint dwTolerance = 0;
        bool bPunished = false;
        string userId = msg!.ReadString();
        byte byCheck = msg.ReadByte();
        if (byCheck <= 2)
        {
            bPunished = UserValidationHistoryMgr.Instance.RecordFailure(userId, byCheck, out dwCount);
            dwTolerance = UserValidationHistoryMgr.Instance.Configs[byCheck].Tolerance;
        }
        Msg reply = new(MsgValidationFailedAck);
        reply.WriteString(userId);
        reply.WriteByte(byCheck);
        reply.WriteByte(bPunished ? (byte)1 : (byte)0);
        reply.WriteUInt32(dwTolerance);
        reply.WriteUInt32(dwCount);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    private void OnMsg_6112(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string userId = msg!.ReadString();
        UserValidationHistoryMgr.Instance.Clear(userId);
        Msg reply = new(MsgValidationPassedAck);
        reply.WriteString(userId);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // -----------------------------------------------------------------------------------------
    // Billing

    private void OnMsg_6900(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        Msg billing = new(MsgBilling6900Req);
        billing.WriteUInt32(dwJID);
        SetRequest(dwJID, msg.SessionId, dwRelayId);
        int nResult = BillingMgr!.ProcessMsg(billing, msg.SessionId, dwRelayId);
        if (nResult != 2)
        {
            Msg reply = new(MsgBilling6900Ack);
            reply.WriteUInt32(dwJID);
            reply.WriteByte(nResult == 1 ? (byte)1 : (byte)2);
            SendRelayReply(msg.SessionId, dwRelayId, reply);
        }
    }

    private void OnMsg_6904(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = BillingMgr!.ProcessMsg(msg!, msg!.SessionId, dwRelayId) != 0 ? (byte)1 : (byte)2;
        Msg reply = new(MsgBilling6904Ack);
        reply.WriteByte(byResult);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    private void OnMsg_A905(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (msg!.ReadByte() == 2)
            ContentUserManager.Instance.Unregister(msg.ReadUInt32(), out _);
    }

    // -----------------------------------------------------------------------------------------
    // Punishments and the slave

    private void OnMsg_6318(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        byte[] active = new byte[PunishmentMgr.ActiveBufferSize];
        PunishmentMgr.Instance.GetActive(dwJID, active);
        Msg reply = new(MsgPunishmentAck);
        reply.WriteUInt32(dwJID);
        reply.WriteBytes(active);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // {DWORD, WORD body, 14 bytes}: a silk history request for the slave (when the DWORD is 1).
    private void OnMsg_631A(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwValue = msg!.ReadUInt32();
        ushort wBodyId = msg.ReadUInt16();
        Span<byte> request = stackalloc byte[14];
        msg.ReadBytes(request);
        if (dwValue != 1)
            return;
        Msg slave = new(MsgSlaveJob);
        slave.WriteByte(1);
        slave.WriteUInt16(wBodyId);
        slave.WriteBytes(request);
        PostToSlave(slave);
    }

    // {string}: the silk history parameter for the slave.
    private void OnMsg_A31C(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string value = msg!.ReadString();
        Msg slave = new(MsgSlaveJob);
        slave.WriteByte(2);
        slave.WriteByte(0x10);
        slave.WriteString(value);
        PostToSlave(slave);
    }

    // {WORD opcode, data}: <opcode> {data} relayed to every shard manager.
    private void OnMsg_2327(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode = msg!.ReadUInt16();
        // The rest of the payload, the same data for every shard (the request is not consumed).
        byte[] data = msg.UnreadSpan.ToArray();
        foreach (CertShard shard in ServerArch.Shards ?? [])
        {
            Msg relay = new(wOpcode);
            relay.WriteBytes(data);
            RelayMsgToBody(relay, shard.ManagerId, 0, 0, 0);
        }
    }

    // -----------------------------------------------------------------------------------------
    // Timers

    private bool OnShardUserCountTimer(byte byTimerId)
    {
        if (ServerArch.SelfBody != null)
            ContentUserManager.BroadcastShardUserCount();
        return true;
    }

    private bool OnCashTimer(byte byTimerId)
    {
        if (ServerArch.SelfBody != null && Environment.TickCount64 - _cashTick >= 5000)
        {
            _cashTick = Environment.TickCount64;
            OverlapJobRefreshCommercialUserCash job = OverlapJobRefreshCommercialUserCash.Alloc();
            job.Init(Owner);
            SendOverlapJob(job, null);
        }
        return true;
    }

    private bool OnShardStatusTimer(byte byTimerId)
    {
        if (ServerArch.SelfBody != null && Environment.TickCount64 - _shardStatusTick >= 10000)
        {
            _shardStatusTick = Environment.TickCount64;
            OverlapJobRefreshShardStatus job = OverlapJobRefreshShardStatus.Alloc();
            job.Setup(Owner);
            SendOverlapJob(job, null);
        }
        return true;
    }

    private bool OnShardUserTimer(byte byTimerId)
    {
        if (ServerArch.SelfBody != null)
        {
            OverlapJobRefreshShardUser job = OverlapJobRefreshShardUser.Alloc();
            job.Setup(Owner);
            SendOverlapJob(job, null);
        }
        return true;
    }

    private bool OnPunishmentTimer(byte byTimerId)
    {
        if (ServerArch.SelfBody != null)
            PunishmentMgr.Instance.Tick();
        return true;
    }

    private bool OnValidationDayTimer(byte byTimerId)
    {
        if (ServerArch.SelfBody != null)
            UserValidationHistoryMgr.Instance.CheckDay();
        return true;
    }

    // The play time reset timer fires at the next midnight (local time).
    private void SchedulePlayTimeReset(bool bUpdate)
    {
        DateTime now = DateTime.Now;
        uint dwPeriod = (uint)(1000 * (86400 - (now.Hour * 3600 + now.Minute * 60 + now.Second)));
        if (bUpdate)
            SetTimerPeriod(TimerPlayTimeReset, dwPeriod);
        else
            RegisterTimer(TimerPlayTimeReset, dwPeriod, OnPlayTimeResetTimer);
    }

    // The last reset was not today.
    public bool IsPlayTimeResetDue()
    {
        // The original asserted that the last reset is known (it is loaded at startup).
        DateTime last = GmUtil.LocalOf(LastPlayTimeReset);
        return last.Date != DateTime.Now.Date;
    }

    // The daily reset: the play times of the account DB (job), of the users here and of the
    // shards (0x231F {WORD seconds since midnight} to every shard manager).
    private bool OnPlayTimeResetTimer(byte byTimerId)
    {
        SchedulePlayTimeReset(true);
        OverlapJobResetPlayTimeOfGlobalServer job = OverlapJobResetPlayTimeOfGlobalServer.Alloc();
        DateTime now = DateTime.Now;
        int nTime = GmUtil.Now32();
        LastPlayTimeReset = nTime;
        if (!job.Setup(1, nTime))
            return false;
        uint dwElapsed = (uint)(now.Hour * 3600 + now.Minute * 60 + now.Second);
        if (dwElapsed >= 0xFFFF)
            dwElapsed = 0xFFFF;
        SendOverlapJob(job, null);
        ContentUserManager.Instance.ResetPlayTimes();
        foreach (CertShard shard in ServerArch.Shards ?? [])
        {
            Msg relay = new(MsgPlayTimeReset);
            relay.WriteUInt16((ushort)dwElapsed);
            RelayMsgToBody(relay, shard.ManagerId, 0, 0, 0);
        }
        return true;
    }
}
