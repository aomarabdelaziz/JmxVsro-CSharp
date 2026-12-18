using System.Buffers.Binary;
using System.Net;
using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// A user move request (0x6207) while it waits for the new body's answer (the context of the
// 0x6208 relay).
public sealed class MoveRequest
{
    public uint SessionId;      // session the request came from
    public uint UserSession;
    public uint JID;
    public ushort BodyId;       // new target body
    public uint RelayId;        // of the request
}

// The pending multi-session relay of a server session: 0x220F collects the opcode and the
// target sessions, 0x220E sends its data to them.
public sealed class AgentBroadcast
{
    public ushort RealMsgId;    // 0 while nothing is collected
    public readonly List<uint> Targets = [];
}

// Main process of AgentServer (task TaskMain). Besides the framework packets it keeps the login
// tokens of the gateway, logs the clients in (with the GlobalManager and the game server),
// relays their packets to the game server and the game server's packets to them, and runs the
// XTrap challenges and the traffic filter.
public sealed class AgentMainProcess : ServerProcessMain
{
    // client
    public const ushort MsgLoginReq = 0x6103;           // DWORD token, string ID, string password, BYTE content, 6 bytes MAC
    public const ushort MsgLoginAck = 0xA103;           // {1} or {2, error}
    public const ushort MsgBillingNotice = 0x6902;      // to the client: BYTE, BYTE, DWORD
    // GatewayServer (relayed)
    public const ushort MsgTokenReq = 0x6203;
    public const ushort MsgTokenAck = 0xA203;           // {1, DWORD token, WORD body} or {2}
    // GlobalManager
    public const ushort MsgUserLoginReq = 0x6201;       // relayed, context = session
    public const ushort MsgUserLoginAck = 0xA201;
    public const ushort MsgUserLogout = 0x6202;         // massive: WORD n, n * DWORD JID
    public const ushort MsgUserLogoutAck = 0xA202;      // massive: WORD
    public const ushort MsgKickUsers = 0x2206;          // WORD n, n * DWORD session
    public const ushort MsgMoveUserReq = 0x6207;        // relayed: DWORD session, DWORD JID, WORD body
    public const ushort MsgMoveUserAck = 0xA207;        // {DWORD JID, 1} or {DWORD JID, 2, error}
    public const ushort MsgBanUserReq = 0x620D;         // relayed: DWORD JID
    public const ushort MsgBanUserAck = 0xA20D;
    public const ushort MsgBillingNoticeReq = 0x6902;   // relayed: DWORD JID, BYTE, BYTE, DWORD
    public const ushort MsgBillingNoticeAck = 0xA902;
    public const ushort MsgBillingBanReq = 0x6905;      // relayed: DWORD JID
    public const ushort MsgBillingBanAck = 0xA905;
    // game server
    public const ushort MsgShardLoginReq = 0x6204;      // relayed to the user's home body
    public const ushort MsgShardLoginAck = 0xA204;
    public const ushort MsgShardLogout = 0x6205;        // DWORD JID, relayed
    public const ushort MsgShardLogoutAck = 0xA205;
    public const ushort MsgMoveTargetReq = 0x6208;      // relayed to the new body, context = request
    public const ushort MsgMoveTargetAck = 0xA208;
    public const ushort MsgRelayToClient = 0x2209;      // DWORD session, WORD opcode, data
    public const ushort MsgRelayToSessions = 0x220A;    // data, n * DWORD session, WORD n, WORD opcode
    public const ushort MsgRelayMultiData = 0x220E;     // data for the list of 0x220F
    public const ushort MsgRelayMultiList = 0x220F;     // WORD opcode, WORD n, n * DWORD session

    public static AgentMainProcess? Instance { get; private set; }

    // Messages and bytes relayed to clients since the monitor graph last read them.
    public static long MsgSentCount;
    public static long MsgSentBytes;

    private readonly Dictionary<uint, AgentBroadcast> _broadcasts = [];

    // Move requests by context handle (the original passed the request's address).
    private readonly Dictionary<uint, MoveRequest> _moves = [];
    private uint _nextMoveHandle;

    protected override string RuntimeClassName => "CAgentMainProcess";

    // The base initialisation, then the token timeout timer (3 s).
    public override bool Initialize(ProcessTask owner, object? param)
    {
        if (!base.Initialize(owner, param))
            return false;
        Instance = this;
        RegisterTimer(TokenManager.TimerId, TokenManager.TimerPeriod, OnTimer);
        return true;
    }

    private bool OnTimer(byte byTimerId)
    {
        if (byTimerId == TokenManager.TimerId)
            TokenManager.Instance.CheckTimeout();
        return true;
    }

    // The base loop plus the XTrap challenge pass once a second; a handler that throws closes
    // the message's session (after the suspect report).
    public override void Run(ProcessTask task, int nIndex)
    {
        if (task.IsStopping)
            return;
        while (!task.IsStopping || RunAfterStop)
        {
            if (!task.Queue.Pop(out Msg? msg))
                break;
            if (msg != null)
                DispatchProtected(msg);
        }
    }

    private void DispatchProtected(Msg msg)
    {
        try
        {
            XTrap.TickBroadcast(Environment.TickCount64);
            Dispatch(msg, 0, 0, null);
            CheckMsgFullyConsumed(msg);
        }
        catch (Exception e)
        {
            ReportSuspect(msg.Opcode, msg.SessionId);
            Log.Printf(0x1000000, $"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
            if (NetEngine.Current != null && msg.SessionId != 0)
                Engine.DisconnectSession(msg.SessionId, CloseReason.IntentionalKill);
            msg.SkipRemaining();
        }
    }

    // Deletes the pending multi-session relays, then the base.
    public override void SignalStop()
    {
        _broadcasts.Clear();
        base.SignalStop();
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(MsgTokenReq, OnMsg_6203);
        RegisterHandler(MsgLoginReq, OnMsg_6103);
        RegisterHandler(MsgUserLoginAck, OnMsg_A201);
        RegisterHandler(MsgShardLoginAck, OnMsg_A204);
        RegisterHandler(MsgUserLogoutAck, OnMsg_A202);
        RegisterHandler(MsgShardLogoutAck, (m, r, c, x) => { });
        RegisterHandler(MsgKickUsers, OnMsg_2206);
        RegisterHandler(MsgMoveUserReq, OnMsg_6207);
        RegisterHandler(MsgMoveTargetAck, OnMsg_A208);
        RegisterHandler(MsgRelayToClient, OnMsg_2209);
        RegisterHandler(MsgRelayToSessions, OnMsg_220A);
        RegisterHandler(MsgRelayMultiData, OnMsg_220E);
        RegisterHandler(MsgRelayMultiList, OnMsg_220F);
        RegisterHandler(MsgBanUserReq, OnMsg_620D);
        RegisterHandler(MsgBillingNoticeReq, OnMsg_6902);
        RegisterHandler(MsgBillingBanReq, OnMsg_6905);
        RegisterHandler(XTrap.MsgXTrap, OnMsg_2113);
    }

    // ---------------------------------------------------------------------------------------
    // Helpers

    private static ushort GlobalManagerId => ServerArch.SelfBody?.Division?.GlobalManagerId ?? 0;

    private static void Disconnect(uint dwSessionId) => Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);

    // The logout notice to the GlobalManager: 0x6202 {WORD 1, DWORD JID}.
    private void SendLogoutToGlobalManager(User user, bool bLogFailure)
    {
        MassiveMsg logout = new(MassiveMode.Write) { Opcode = MsgUserLogout };
        logout.WriteUInt16(1);
        logout.WriteUInt32(user.JID);
        if (!RelayMassiveMsgToBody(logout, GlobalManagerId, 0, 0, 0) && bLogFailure)
            Log.Printf(0x1000000, KoreanText([0xC5, 0xAB, 0xC0, 0xCF, 0xB3, 0xB5, 0xB3, 0xD7]) + "..");   // "Big trouble.."
    }

    // Korean texts of the log (code page 949).
    private static string KoreanText(byte[] bytes)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(949).GetString(bytes);
    }

    // 0xA103 {2, byError} to a client session.
    private static void SendLoginFailure(uint dwSessionId, byte byError)
    {
        Msg reply = new(MsgLoginAck, true);
        reply.WriteByte(2).WriteByte(byError);
        Engine.SendMsg(dwSessionId, reply);
    }

    // 0xA207 {DWORD JID, 2, byError}, answer to a move request.
    public static Msg NewMoveFailure(uint dwJID, byte byError)
    {
        Msg reply = new(MsgMoveUserAck);
        reply.WriteUInt32(dwJID).WriteByte(2).WriteByte(byError);
        return reply;
    }

    private static bool GetPeerAddress(uint dwSessionId, out string ip, out uint dwIP, out ushort wPort)
    {
        dwIP = 0;
        if (NetEngine.Current == null || !NetEngine.Current.GetSessionPeerAddress(dwSessionId, out ip, out wPort))
        {
            ip = string.Empty;
            wPort = 0;
            return false;
        }
        if (IPAddress.TryParse(ip, out IPAddress? address))
        {
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            ip = address.ToString();
            if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                dwIP = BitConverter.ToUInt32(address.GetAddressBytes());
        }
        return true;
    }

    // ---------------------------------------------------------------------------------------
    // Reports

    // The "WARNING!! A SUSPECT DETECTED!!!" report of a refused or faulting client message. The
    // patched AgentServer.exe logs nothing here (AGENT_XTRAP_DETECTION_OFF).
    public static void ReportSuspect(ushort wOpcode, uint dwSessionId)
    {
#if !AGENT_XTRAP_DETECTION_OFF
        User? user = UserManager.Instance.Find(dwSessionId);
        bool bAddress = GetPeerAddress(dwSessionId, out string ip, out _, out _);
        if (user != null)
        {
            if (bAddress)
                Log.Printf(0x2000001, $"WARNING!! A SUSPECT DETECTED!!! JID[{user.JID}] IP[{ip}] UserID[{user.Id}] MsgID[0x{wOpcode:x}]");
            else
                Log.Printf(0x2000001, $"WARNING!! A SUSPECT DETECTED!!! JID[{user.JID}] IP[{user.IP}] UserID[{user.Id}] MsgID[0x{wOpcode:x}]");
        }
        else if (bAddress)
        {
            Log.Printf(0x2000001, $"WARNING!! A SUSPECT DETECTED!!! MsgID[0x{wOpcode:x}] IP[{ip}]");
        }
        else
        {
            Log.Printf(0x2000001, $"WARNING!! A SUSPECT DETECTED!!! MsgID[0x{wOpcode:x}]");
        }
#endif
    }

    // ---------------------------------------------------------------------------------------
    // Client filter and user relays

    // The opcodes a client may send before it is a user; for 0x600D the inner opcode counts.
    public static bool IsLoginOpcode(ushort wOpcode) =>
        wOpcode is 0x2001 or 0x2002 or 0x2110 or 0x2113 or 0x6103 or 0x6110 or 0x6314 or 0x6316;

    private bool IsClientMsgAllowed(Msg? msg, MassiveMsg? massive)
    {
        ushort wOpcode = 0;
        if (msg != null)
        {
            wOpcode = msg.Opcode;
            if (wOpcode == MassiveMsg.Opcode600D)
                wOpcode = PeekMassiveOpcode(msg);
        }
        else if (massive != null)
        {
            wOpcode = massive.Opcode;
        }
        return IsLoginOpcode(wOpcode);
    }

    // The packet is checked against the server cords: without bit 0x1000 and not a login
    // packet, or with 0x8800.
    public static bool NeedsServerCord(ushort wOpcode, bool bLoginPacket) =>
        (wOpcode & 0x1000) == 0 && !bLoginPacket || (wOpcode & 0x8800) != 0;

    // While in service, a client session may send only the login packets and packets with bit
    // 0x1000 and without 0x8800 in the opcode; anything else closes it.
    public override void Dispatch(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode;
        uint dwSessionId;
        if (massive != null)
        {
            wOpcode = massive.Opcode;
            msg = null;
            dwSessionId = massive.SessionId;
        }
        else
        {
            wOpcode = msg!.Opcode;
            dwSessionId = msg.SessionId;
        }
        if (dwSessionId != 0 && ServerArch.SelfBody?.State == 5 &&
            NeedsServerCord(wOpcode, (wOpcode & 0x1000) == 0 && IsClientMsgAllowed(msg, massive)) &&
            ServerArch.FindCordBySession(dwSessionId) == null)
        {
            msg?.SkipRemaining();
            if (massive != null)
                DropPendingMassive(dwSessionId, massive);
            ReportSuspect(wOpcode, dwSessionId);
            Disconnect(dwSessionId);
            return;
        }
        base.Dispatch(msg, dwRelayId, dwContext, massive);
    }

    // A packet of a user goes to the game server with the JID at the end (traffic filter first);
    // massive messages of users are dropped.
    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId;
        if (massive != null)
        {
            dwSessionId = massive.SessionId;
            msg = null;
            ushort wOpcode = massive.Opcode;
            if (wOpcode >= 0x6314 && (wOpcode <= 0x6316 || wOpcode == 0xA314))
                return;
        }
        else
        {
            dwSessionId = msg!.SessionId;
        }
        User? user = UserManager.Instance.Find(dwSessionId);
        if (user == null)
        {
            base.OnUnhandledMsg(msg, dwRelayId, dwContext, massive);
            return;
        }
        if (!UserManager.Instance.CheckTraffic(user))
        {
            Log.Printf(0x2000001, $"[TrafficFilter] Heavy traffic is occured by [{user.Id}]. disconnected.");
            msg?.SkipRemaining();
            Disconnect(user.SessionId);
            return;
        }
        if (msg != null)
        {
            if (msg.WritePos + 4 > msg.Capacity)
                msg.AllocLargeBuffer(msg.WritePos + 4);
            msg.WriteUInt32(user.JID);
            if (!ServerArch.SendToBody(user.TargetBodyId, msg))
                msg.SkipRemaining();
        }
    }

    // A relay of 0x6201 / 0x6204 / 0x6208 failed.
    protected override void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
        switch (wOpcode)
        {
            case MsgUserLoginReq:
            {
                User? user = UserManager.Instance.Find(dwContext);
                if (user == null)
                    return;
                SendLoginFailure(user.SessionId, 3);
                UserManager.Instance.Unregister(user.SessionId);
                return;
            }
            case MsgUserLogout:
            case MsgShardLogout:
                return;
            case MsgShardLoginReq:
            {
                User? user = UserManager.Instance.Find(dwContext);
                if (user == null)
                    return;
                SendLoginFailure(user.SessionId, 3);
                SendLogoutToGlobalManager(user, false);
                UserManager.Instance.Unregister(user.SessionId);
                return;
            }
            case MsgMoveTargetReq:
            {
                if (!_moves.Remove(dwContext, out MoveRequest? request))
                    return;
                SendRelayReply(request.SessionId, request.RelayId, NewMoveFailure(request.JID, 2));
                return;
            }
        }
        Log.Printf(0x1000000, $"unhandled relay msg error : wRealMsgID : 0x{wOpcode:X} : dwParam : 0x{dwContext:X}");
    }

    // The cord to a body is gone: its users are dropped (logout to the GlobalManager) and
    // state 4 is set. FarmManager cords are ignored.
    protected override void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
        if (peer == null || peer.Module == ServerArch.FindModuleByName("FarmManager"))
            return;
        List<User> removed = UserManager.Instance.Users
            .Where(u => u.HomeBodyId == peer.Id || u.TargetBodyId == peer.Id).ToList();
        MassiveMsg logout = new(MassiveMode.Write) { Opcode = MsgUserLogout };
        logout.WriteUInt16((ushort)removed.Count);
        foreach (User user in removed)
        {
            Disconnect(user.SessionId);
            logout.WriteUInt32(user.JID);
        }
        UserManager.Instance.RemoveForBody(peer.Id);
        if (_broadcasts.TryGetValue(cord.SessionId, out AgentBroadcast? broadcast))
        {
            broadcast.RealMsgId = 0;
            broadcast.Targets.Clear();
        }
        RelayMassiveMsgToBody(logout, GlobalManagerId, 0, 0, 0);
        Log.Printf(0x2000001, $"{peer.Id}:{peer.Module?.Name} is blind : {(ushort)removed.Count} users are banned");
        ServerApp.Current?.SetServerState(4);
    }

    // A client session was lost: logout at the GlobalManager and the game server.
    protected override void OnSessionClosed(uint dwSessionId)
    {
        User? user = UserManager.Instance.Find(dwSessionId);
        if (user == null)
            return;
        SendLogoutToGlobalManager(user, false);
        Msg logout = new(MsgShardLogout);
        logout.WriteUInt32(user.JID);
        RelayMsgToBody(logout, user.HomeBodyId, 0, 0, user.SessionId);
        DropPendingMassive(dwSessionId, null);
        UserManager.Instance.Unregister(user.SessionId);
    }

    // ---------------------------------------------------------------------------------------
    // Login

    // 0x6203 (relayed from the GatewayServer) {DWORD client address, string ID, string password,
    // DWORD JID, BYTE, BYTE security groups, WORD, DWORD}: answers 0xA203 {1, DWORD token ID,
    // WORD this body} or {2}.
    private void OnMsg_6203(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Token token = TokenManager.Instance.Create();
        token.ClientIP = msg!.ReadUInt32();
        token.Id = msg.ReadString();
        token.Password = msg.ReadString();
        token.JID = msg.ReadUInt32();
        token.SecPrimary = msg.ReadByte();
        token.SecContent = msg.ReadByte();
        token.W50 = msg.ReadUInt16();
        token.Dw54 = msg.ReadUInt32();
        Msg reply = new(MsgTokenAck);
        if (TokenManager.Instance.Add(token))
        {
            reply.WriteByte(1);
            reply.WriteUInt32(token.TokenId);
            reply.WriteUInt16(ServerArch.SelfBody!.Id);
        }
        else
        {
            reply.WriteByte(2);
        }
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // 0x6103 {DWORD token ID, string ID, string password, BYTE content, 6 bytes MAC} from a
    // client. A wrong content closes the session without answer. Failures answer 0xA103
    // {2, error} and close the session: 3 not in service, unknown token or no peer address,
    // 1 token check failed, 2 the session is a user already, 3 no route to the GlobalManager.
    // Otherwise the user is registered and the login goes to the GlobalManager (0x6201); its
    // answer (0xA201) continues it.
    private void OnMsg_6103(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.SessionId;
        uint dwTokenId = msg.ReadUInt32();
        string id = msg.ReadString();
        string password = msg.ReadString();
        byte byContent = msg.ReadByte();
        uint dwMacLow = msg.ReadUInt32();
        ushort wMacHigh = msg.ReadUInt16();
        ServerBody? self = ServerArch.SelfBody;
        CertShard? shard = self?.Shard;
        if (shard == null || byContent != shard.ContentId)
        {
            Log.Printf(0x2000001, "Someone tried to login using strange client that has another content id");
            Disconnect(dwSessionId);
            return;
        }
        // AS-005 of the C++ rewrite: without a peer address the login is refused ({2, 3}).
        bool bHasPeer = GetPeerAddress(dwSessionId, out _, out uint dwIP, out _);
        Msg reply = new(MsgLoginAck, true);
        if (self!.State != 5 || !bHasPeer || !TokenManager.Instance.GetExtra(dwTokenId, out ushort w50, out uint dw54))
        {
            reply.WriteByte(2).WriteByte(3);
        }
        else if (!TokenManager.Instance.Consume(dwTokenId, dwIP, id, password, out uint dwJID,
                                                out byte bySecPrimary, out byte bySecContent))
        {
            reply.WriteByte(2).WriteByte(1);
        }
        else
        {
            long qwNow = Environment.TickCount64;
            User user = new()
            {
                SessionId = dwSessionId,
                JID = dwJID,
                Id = id,
                SecPrimary = bySecPrimary,
                SecContent = bySecContent,
                HomeBodyId = shard.ManagerId,
                TargetBodyId = shard.ManagerId,
                MacLow = dwMacLow,
                MacHigh = wMacHigh,
                IP = dwIP,
                LoginResult = 0,
            };
            user.ResetTrafficCounter(qwNow);
            if (XTrap.SessionInit(user) == 0)
            {
                user.XTrapTick = qwNow;
            }
            else if (XTrap.IsLoaded)
            {
                // "[For Xtrap] SessionInit failed user : %s " (Korean, code page 949)
                string text = $"[For Xtrap] SessionInit {KoreanText([0xBD, 0xC7, 0xC6, 0xD0])} {KoreanText([0xC0, 0xAF, 0xC0, 0xFA])} : {user.Id} ";
                Log.Printf(0x2000000, text);
                Log.Printf(0x2000001, text);
            }
            if (!UserManager.Instance.Register(user))
            {
                user.Dispose();
                reply.WriteByte(2).WriteByte(2);
            }
            else
            {
                Msg login = new(MsgUserLoginReq);
                login.WriteUInt32(dwIP);
                login.WriteUInt32(dwJID);
                login.WriteString(id);
                login.WriteByte(byContent);
                login.WriteUInt16(shard.Id);
                login.WriteUInt16(self.Id);
                login.WriteUInt32(dwMacLow);
                login.WriteUInt16(wMacHigh);
                login.WriteUInt16(w50);
                login.WriteUInt32(dw54);
                if (RelayMsgToBody(login, GlobalManagerId, 0, 0, user.SessionId))
                    return;
                UserManager.Instance.Unregister(user.SessionId);
                reply.WriteByte(2).WriteByte(3);
                Log.Printf(0x2000000, "You check the 'Cert', this problem is Cert's input sequence is wrong, check the Agent & GameServer Sequence");
            }
        }
        Engine.SendMsg(dwSessionId, reply);
        Disconnect(dwSessionId);
    }

    // 0xA201 {DWORD, BYTE result, ...} of the GlobalManager to 0x6201 (context = session):
    // result 2 {BYTE error}: 0xA103 {2, 6 / 5 for error 6 / 2, else 3}, the user is dropped.
    // Otherwise {BYTE, WORD}: the login goes to the game server (0x6204); without route
    // 0xA103 {2, 3}, the logout to the GlobalManager and the user is dropped.
    private void OnMsg_A201(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        msg!.ReadUInt32();
        byte byResult = msg.ReadByte();
        User? user = UserManager.Instance.Find(dwContext);
        if (user == null)
        {
            msg.SkipRemaining();
            return;
        }
        if (byResult == 2)
        {
            SendLoginFailure(user.SessionId, MapGlobalLoginError(msg.ReadByte()));
            UserManager.Instance.Unregister(user.SessionId);
            return;
        }
        user.LoginResult = msg.ReadByte();
        Msg login = new(MsgShardLoginReq);
        login.WriteUInt32(user.JID);
        login.WriteUInt32(user.SessionId);
        login.WriteByte(user.SecPrimary);
        login.WriteByte(user.SecContent);
        login.WriteString(user.Id);
        login.WriteUInt32(user.IP);
        login.WriteByte(user.LoginResult);
        login.WriteUInt32(user.MacLow);
        login.WriteUInt16(user.MacHigh);
        login.WriteUInt16(msg.ReadUInt16());
        if (RelayMsgToBody(login, user.HomeBodyId, 0, 0, user.SessionId))
            return;
        if (user.HomeBodyId == 0)
            Log.Printf(0x2000000, "there is no assigned startup server! This may occur C10 error code! plz contact to Joymax server license manager!");
        SendLoginFailure(user.SessionId, 3);
        SendLogoutToGlobalManager(user, true);
        UserManager.Instance.Unregister(user.SessionId);
    }

    public static byte MapGlobalLoginError(byte byError) => byError == 6 ? (byte)6 : byError == 2 ? (byte)5 : (byte)3;

    public static byte MapShardLoginError(byte byError) => byError switch { 2 => 2, 3 => 4, _ => 3 };

    // 0xA204 {BYTE result} of the game server to 0x6204 (context = session): 0xA103 {1}, or
    // for result 2 {BYTE error}: 0xA103 {2, 2 / 4 / 3 for error 2 / 3 / other}, the logout to
    // the GlobalManager, the session closed and the user dropped.
    private void OnMsg_A204(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        User? user = UserManager.Instance.Find(dwContext);
        if (user == null)
        {
            msg.SkipRemaining();
            return;
        }
        if (byResult != 2)
        {
            Msg reply = new(MsgLoginAck, true);
            reply.WriteByte(1);
            Engine.SendMsg(user.SessionId, reply);
            return;
        }
        SendLoginFailure(user.SessionId, MapShardLoginError(msg.ReadByte()));
        SendLogoutToGlobalManager(user, false);
        Disconnect(user.SessionId);
        UserManager.Instance.Unregister(user.SessionId);
    }

    // 0xA202 (massive) {WORD}: the GlobalManager's answer to a logout, read and dropped.
    private void OnMsg_A202(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (massive != null)
            massive.ReadUInt16();
        else
            msg?.SkipRemaining();
    }

    // ---------------------------------------------------------------------------------------
    // GlobalManager requests

    // 0x2206 {WORD n, n * DWORD session}: the sessions are closed; the logout of their JIDs (0
    // for unknown sessions) goes to the GlobalManager.
    private void OnMsg_2206(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wCount = msg!.ReadUInt16();
        MassiveMsg logout = new(MassiveMode.Write) { Opcode = MsgUserLogout };
        logout.WriteUInt16(wCount);
        for (int i = 0; i < wCount; ++i)
        {
            uint dwSessionId = msg.ReadUInt32();
            User? user = UserManager.Instance.Find(dwSessionId);
            if (user == null)
            {
                logout.WriteUInt32(0);
                continue;
            }
            logout.WriteUInt32(user.JID);
            Disconnect(dwSessionId);
            UserManager.Instance.Unregister(dwSessionId);
        }
        RelayMassiveMsgToBody(logout, GlobalManagerId, 0, 0, 0);
    }

    // 0x6207 {DWORD session, DWORD JID, WORD body} (relayed): moves the user's packets to
    // another body after that body agreed (0x6208 {JID, session}, answer 0xA208). 0xA207
    // {JID, 2, error}: 1 no user, 5 other JID, 3 the body is the current one, 2 no route.
    private void OnMsg_6207(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwUserSession = msg!.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        ushort wBodyId = msg.ReadUInt16();
        User? user = UserManager.Instance.Find(dwUserSession);
        if (user == null)
        {
            SendRelayReply(msg.SessionId, dwRelayId, NewMoveFailure(dwJID, 1));
            return;
        }
        if (user.JID != dwJID)
        {
            SendRelayReply(msg.SessionId, dwRelayId, NewMoveFailure(dwJID, 5));
            return;
        }
        if (user.TargetBodyId == wBodyId)
        {
            SendRelayReply(msg.SessionId, dwRelayId, NewMoveFailure(dwJID, 3));
            return;
        }
        Msg move = new(MsgMoveTargetReq);
        move.WriteUInt32(user.JID);
        move.WriteUInt32(user.SessionId);
        MoveRequest request = new()
        {
            SessionId = msg.SessionId,
            UserSession = dwUserSession,
            BodyId = wBodyId,
            JID = dwJID,
            RelayId = dwRelayId,
        };
        uint dwHandle = AddMove(request);
        if (RelayMsgToBody(move, wBodyId, 0, 0, dwHandle))
            return;
        _moves.Remove(dwHandle);
        SendRelayReply(msg.SessionId, dwRelayId, NewMoveFailure(dwJID, 2));
    }

    private uint AddMove(MoveRequest request)
    {
        do
        {
            if (++_nextMoveHandle == 0)
                ++_nextMoveHandle;
        } while (_moves.ContainsKey(_nextMoveHandle));
        _moves.Add(_nextMoveHandle, request);
        return _nextMoveHandle;
    }

    // 0xA208 {BYTE result} of the new body (context = the move request): 0xA207 {JID, 1} and the
    // user's packets go to the new body, or {JID, 2, 1} without user / {JID, 2, 4} when refused.
    private void OnMsg_A208(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        if (!_moves.Remove(dwContext, out MoveRequest? request))
            return;
        User? user = UserManager.Instance.Find(request.UserSession);
        Msg reply;
        if (user == null)
        {
            reply = NewMoveFailure(request.JID, 1);
        }
        else if (byResult != 1)
        {
            reply = NewMoveFailure(request.JID, 4);
        }
        else
        {
            user.TargetBodyId = request.BodyId;
            reply = new Msg(MsgMoveUserAck);
            reply.WriteUInt32(request.JID).WriteByte(1);
        }
        SendRelayReply(request.SessionId, request.RelayId, reply);
    }

    // 0x620D {DWORD JID} (relayed): closes the user's session; 0xA20D {1}, or {2, DWORD JID}
    // without user.
    private void OnMsg_620D(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        User? user = UserManager.Instance.FindByJID(dwJID);
        Msg reply = new(MsgBanUserAck);
        if (user == null)
        {
            reply.WriteByte(2).WriteUInt32(dwJID);
        }
        else
        {
            Disconnect(user.SessionId);
            Log.Printf(0, $"ban user from division manager : {user.Id}");
            reply.WriteByte(1);
        }
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // 0x6902 {DWORD JID, BYTE, BYTE, DWORD} (relayed): passed to the user's client as 0x6902
    // {BYTE, BYTE, DWORD}; 0xA902 {1} in any case.
    private void OnMsg_6902(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        byte b1 = msg.ReadByte();
        byte b2 = msg.ReadByte();
        uint dw = msg.ReadUInt32();
        User? user = UserManager.Instance.FindByJID(dwJID);
        if (user != null)
        {
            Msg notice = new(MsgBillingNotice, true);
            notice.WriteByte(b1).WriteByte(b2).WriteUInt32(dw);
            Engine.SendMsg(user.SessionId, notice);
        }
        Msg reply = new(MsgBillingNoticeAck);
        reply.WriteByte(1);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // 0x6905 {DWORD JID} (relayed): like 0x620D for the billing; 0xA905 {1} or {2}.
    private void OnMsg_6905(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        Msg reply = new(MsgBillingBanAck);
        User? user = UserManager.Instance.FindByJID(dwJID);
        if (user == null)
        {
            reply.WriteByte(2);
        }
        else
        {
            Disconnect(user.SessionId);
            Log.Printf(0, $"ban user from division manager<billing> : {user.Id}");
            reply.WriteByte(1);
        }
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // ---------------------------------------------------------------------------------------
    // Relays to clients

    private static void CountSent(Msg msg)
    {
        Interlocked.Increment(ref MsgSentCount);
        Interlocked.Add(ref MsgSentBytes, (ushort)(msg.PayloadSize + Msg.HeaderSize));
    }

    // 0x2209 {DWORD session, WORD opcode, data}: the data goes to the session with the opcode.
    // A short packet is skipped.
    private void OnMsg_2209(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (msg!.UnreadSize < 6)
        {
            msg.SkipRemaining();
            return;
        }
        uint dwSessionId = msg.ReadUInt32();
        ushort wRealMsgId = msg.ReadUInt16();
        Msg relay = new(wRealMsgId);
        relay.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        Engine.SendMsg(dwSessionId, relay);
        CountSent(relay);
    }

    // 0x220A {data, n * DWORD session, WORD n, WORD opcode}: the data, given the opcode, goes to
    // each session (the list is walked from its end).
    private void OnMsg_220A(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (!SplitSessionList(msg!, out ushort wRealMsgId, out Msg? relay, out uint[] sessions))
        {
            msg!.SkipRemaining();
            return;
        }
        msg!.SkipRemaining();
        for (int i = sessions.Length - 1; i >= 0; --i)
        {
            if (sessions[i] == 0)
            {
                Log.Printf(0x2000000, $"there is invalid session id at relay msg (multi list) : real_msg_id[0x{wRealMsgId:X}]");
                continue;
            }
            Engine.SendMsg(sessions[i], relay!);
            CountSent(relay!);
        }
    }

    // The parts of a 0x220A payload: the message to send (the data with the opcode) and the
    // session list in its order. False when the payload is too short for its list (the original
    // read outside the packet then).
    public static bool SplitSessionList(Msg msg, out ushort wRealMsgId, out Msg? relay, out uint[] sessions)
    {
        relay = null;
        sessions = [];
        ReadOnlySpan<byte> payload = msg.PayloadSpan;
        wRealMsgId = 0;
        if (payload.Length < 4)
            return false;
        wRealMsgId = BinaryPrimitives.ReadUInt16LittleEndian(payload[^2..]);
        int nCount = BinaryPrimitives.ReadUInt16LittleEndian(payload[^4..]);
        int nDataSize = payload.Length - 4 * nCount - 4;
        if (nDataSize < 0)
            return false;
        sessions = new uint[nCount];
        for (int i = 0; i < nCount; ++i)
            sessions[i] = BinaryPrimitives.ReadUInt32LittleEndian(payload[(nDataSize + 4 * i)..]);
        relay = new Msg(wRealMsgId);
        if (msg.IsEncrypted)
            relay.SetEncryptFlag();
        relay.WriteBytes(payload[..nDataSize]);
        return true;
    }

    // 0x220E {data}: the data goes, with the opcode collected by 0x220F, to the sessions
    // collected for this server session; then the collection is reset.
    private void OnMsg_220E(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (!_broadcasts.TryGetValue(msg!.SessionId, out AgentBroadcast? broadcast))
        {
            Log.Printf(0x2000000, "RELAY_MSG_TO_CLIENT_MULTI_DATA : there is no broadcast object");
            msg.SkipRemaining();
            return;
        }
        if (broadcast.RealMsgId == 0 || broadcast.Targets.Count == 0)
        {
            Log.Printf(0x2000000, "RELAY_MSG_TO_CLIENT_MULTI_DATA : realmsgid is null or target is empty");
            msg.SkipRemaining();
            return;
        }
        msg.Opcode = broadcast.RealMsgId;
        foreach (uint dwTarget in broadcast.Targets)
        {
            Engine.SendMsg(dwTarget, msg);
            CountSent(msg);
        }
        msg.SkipRemaining();
        broadcast.RealMsgId = 0;
        broadcast.Targets.Clear();
    }

    // 0x220F {WORD opcode, WORD n, n * DWORD session}: collects targets for the next 0x220E of
    // this server session; refused (logged) while targets of another opcode are collected.
    private void OnMsg_220F(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wRealMsgId = msg!.ReadUInt16();
        if (!_broadcasts.TryGetValue(msg.SessionId, out AgentBroadcast? broadcast))
            _broadcasts.Add(msg.SessionId, broadcast = new AgentBroadcast());
        if (broadcast.RealMsgId != 0 && broadcast.RealMsgId != wRealMsgId)
        {
            Log.Printf(0x2000000, $"RELAY_MSG_TO_CLIENT_MULTI_LIST failed : realmsgid is different [0x{wRealMsgId:X}] - [0x{broadcast.RealMsgId:X}]");
            msg.SkipRemaining();
            return;
        }
        broadcast.RealMsgId = wRealMsgId;
        ushort wCount = msg.ReadUInt16();
        for (int i = 0; i < wCount; ++i)
            broadcast.Targets.Add(msg.ReadUInt32());
    }

    // ---------------------------------------------------------------------------------------
    // XTrap

    // 0x2113 {BYTE type, ...} from a user: type 2 {BYTE step, 1024 bytes}: step 2 goes to
    // XTrap_CS_Step3. Other types are logged ("wrong packet sent!!").
    private void OnMsg_2113(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        User? user = UserManager.Instance.Find(msg!.SessionId);
        if (user == null)
        {
            msg.SkipRemaining();
            return;
        }
        byte byType = msg.ReadByte();
        if (byType != 2)
        {
            // "[For Xtrap] wrong packet sent!!" (Korean, code page 949)
            Log.Printf(0x2000000, $"[For Xtrap] {KoreanText([0xC0, 0xDF, 0xB8, 0xF8, 0xB5, 0xC8])} {KoreanText([0xC6, 0xD0, 0xC5, 0xB6])} {KoreanText([0xC0, 0xFC, 0xBC, 0xDB])}!!");
            msg.SkipRemaining();
            return;
        }
        byte[] answer = new byte[1 + XTrap.PacketSize];
        msg.ReadBytes(answer);
        if (answer[0] == 2)
            XTrap.Step3(user, answer.AsSpan(1));
    }
}
