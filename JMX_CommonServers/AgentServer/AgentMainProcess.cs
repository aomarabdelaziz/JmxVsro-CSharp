using System.Net;
using JmxVsro.AgentServer.Protocol;
using JmxVsro.AgentServer.Tokens;
using JmxVsro.AgentServer.Users;
using JmxVsro.AgentServer.XTrap;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;

namespace JmxVsro.AgentServer;

/// <summary>
/// The AgentServer's main process (task <see cref="ServerApp.TaskMain"/>).
/// </summary>
/// <remarks>
/// It keeps the GatewayServer's login tokens, logs the clients in (with the GlobalManager and the
/// game server), passes the users' packets to the game server and the game server's packets to
/// them, and runs the XTrap challenges and the traffic filter. The handlers are split into
/// partial files: <c>.Login</c>, <c>.Relay</c> (game server → clients) and <c>.Management</c>
/// (requests of the GlobalManager). This file has the client filter and the user → game server
/// relay, which every client packet goes through.
/// </remarks>
public sealed partial class AgentMainProcess(TrafficFilterSettings trafficFilter, bool xtrapDetection = false, bool loginIPCheck = true) : ServerProcessMain
{
    private const byte TimerTokens = 2;
    private const uint TokenCheckPeriodMs = 3000;

    private long _relayedMessages;
    private long _relayedBytes;

    public AgentUserRegistry Users { get; } = new(trafficFilter);
    public LoginTokenStore Tokens { get; } = new();
    public XTrapModule XTrap { get; } = new();

    /// <summary>
    /// Server.cfg <c>xtrap_detection service_on</c>: a user XTrap reports is logged
    /// ("[For Xtrap] Hack Detect!!") and disconnected, and refused client messages are reported as
    /// suspects, as the original AgentServer.exe does. Off (the default) is the behaviour of the
    /// patched AgentServer.exe of the vSRO files: XTrap still runs, its results are ignored.
    /// </summary>
    public bool XTrapDetection { get; } = xtrapDetection;

    /// <summary>
    /// Server.cfg <c>login_ip_check</c> (on unless "off"): a login is accepted only from the
    /// address the client logged in from at the Gateway (the address in its token), as the
    /// original does. Off is for a test client on a server PC with several addresses, whose
    /// connections to different AgentServers come from different own addresses.
    /// </summary>
    public bool LoginIPCheck { get; } = loginIPCheck;

    /// <summary>Messages and bytes sent to clients from the game server (for the window).</summary>
    public (long Messages, long Bytes) RelayedToClients => (Interlocked.Read(ref _relayedMessages), Interlocked.Read(ref _relayedBytes));

    // Name in the framework's log lines, as in the original.
    protected override string RuntimeClassName => "CAgentMainProcess";

    private static ushort GlobalManagerId => ServerArch.SelfBody?.Division?.GlobalManagerId ?? 0;

    // ---------------------------------------------------------------------------------------
    // Life cycle

    /// <summary>The base initialisation, then the token timeout check every 3 s.</summary>
    public override bool Initialize(ProcessTask owner, object? param)
    {
        if (!base.Initialize(owner, param))
            return false;
        RegisterTimer(TimerTokens, TokenCheckPeriodMs, _ =>
        {
            Tokens.ExpireOld();
            return true;
        });
        return true;
    }

    /// <summary>
    /// The message loop with the XTrap pass (at most once a second, before a message). A handler
    /// that throws closes the message's session after the suspect report.
    /// </summary>
    public override void Run(ProcessTask task, int index)
    {
        while (!task.IsStopping || RunAfterStop)
        {
            if (!task.Queue.Pop(out Msg? msg))
                break;
            if (msg is not null)
                DispatchProtected(msg);
        }
    }

    private void DispatchProtected(Msg msg)
    {
        try
        {
            RunXTrapPassIfDue();
            Dispatch(msg, 0, 0, null);
            CheckMsgFullyConsumed(msg);
        }
        catch (Exception e)
        {
            ReportSuspect(msg.Opcode, msg.SessionId);
            Log.Warning($"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
            if (NetEngine.Current is not null && msg.SessionId != 0)
                Disconnect(msg.SessionId);
            msg.SkipRemaining();
        }
    }

    public override void SignalStop()
    {
        _multiRelays.Clear();
        base.SignalStop();
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterLoginHandlers();
        RegisterRelayHandlers();
        RegisterManagementHandlers();
    }

    // ---------------------------------------------------------------------------------------
    // Client filter and the user → game server relay

    /// <summary>
    /// While in service, a client session may send only the login packets and packets with bit
    /// 0x1000 and without 0x8800, and before its login the login packets only
    /// (<see cref="AgentProtocol.NeedsUser"/>); anything else is reported and closes it.
    /// </summary>
    public override void Dispatch(Msg? msg, uint relayId, uint context, MassiveMsg? massive)
    {
        ushort opcode = massive?.Opcode ?? msg!.Opcode;
        uint sessionId = massive?.SessionId ?? msg!.SessionId;
        if (massive is not null)
            msg = null;
        if (sessionId != 0 && ServerArch.SelfBody?.State == 5 && IsRefusedFromClient(opcode, sessionId, msg, massive)
            && ServerArch.FindCordBySession(sessionId) is null)
        {
            msg?.SkipRemaining();
            if (massive is not null)
                DropPendingMassive(sessionId, massive);
            ReportSuspect(opcode, sessionId);
            Disconnect(sessionId);
            return;
        }
        base.Dispatch(msg, relayId, context, massive);
    }

    private bool IsRefusedFromClient(ushort opcode, uint sessionId, Msg? msg, MassiveMsg? massive)
    {
        bool loginPacket = IsLoginPacket(msg, massive);
        return AgentProtocol.NeedsServerCord(opcode, (opcode & 0x1000) == 0 && loginPacket)
            || AgentProtocol.NeedsUser(opcode, loginPacket) && Users.Find(sessionId) is null;
    }

    private bool IsLoginPacket(Msg? msg, MassiveMsg? massive)
    {
        ushort opcode = msg is not null
            ? msg.Opcode == MassiveMsg.Opcode600D ? PeekMassiveOpcode(msg) : msg.Opcode
            : massive?.Opcode ?? 0;
        return AgentProtocol.IsLoginOpcode(opcode);
    }

    /// <summary>
    /// A packet of a user goes to its target body with the JID appended (after the traffic
    /// filter). The received message itself is sent on: no copy. Massive messages of users are dropped.
    /// </summary>
    /// <remarks>
    /// Not in the original (fix of the C++ OpenVSRO): until a game server has the user, the packets go
    /// to the shard manager, which cannot tell them from those of the game servers. A client in the
    /// character selection could send 0x7005 {JID, 4} (the user of any JID is disconnected) or 0x34BB
    /// (the level 3 uniques spawn). A late game packet can also come after a restart, so what is not
    /// of the character selection is dropped, not punished.
    /// </remarks>
    protected override void OnUnhandledMsg(Msg? msg, uint relayId, uint context, MassiveMsg? massive)
    {
        if (massive is not null)
        {
            if (massive.Opcode is (>= 0x6314 and <= 0x6316) or 0xA314)
                return;
            msg = null;
        }
        uint sessionId = massive?.SessionId ?? msg!.SessionId;
        if (Users.Find(sessionId) is not { } user)
        {
            base.OnUnhandledMsg(msg, relayId, context, massive);
            return;
        }
        if (!Users.CheckTraffic(user))
        {
            Log.Printf(Log.FatalToFileFlags, $"[TrafficFilter] Heavy traffic is occured by [{user.Account}]. disconnected.");
            msg?.SkipRemaining();
            Disconnect(user.SessionId);
            return;
        }
        if (msg is null)
            return;
        if (user.TargetBodyId == user.HomeBodyId && !AgentProtocol.IsLobbyOpcode(msg.Opcode))
        {
            Log.Printf(Log.FatalToFileFlags, $"[Lobby] [{user.Account}] sent 0x{msg.Opcode:X} from the character selection. dropped.");
            msg.SkipRemaining();
            return;
        }
        if (msg.WritePos + 4 > msg.Capacity)
            msg.AllocLargeBuffer(msg.WritePos + 4);
        msg.WriteUInt32(user.JID);
        if (!ServerArch.SendToBody(user.TargetBodyId, msg))
            msg.SkipRemaining();
    }

    // ---------------------------------------------------------------------------------------
    // Relay failures, lost cords and sessions

    protected override void OnRelayFailed(ushort opcode, uint context)
    {
        switch (opcode)
        {
            case AgentOpcodes.UserLoginReq when Users.Find(context) is { } user:
                SendLoginFailure(user.SessionId, LoginError.Unavailable);
                Users.Unregister(user.SessionId);
                return;
            case AgentOpcodes.ShardLoginReq when Users.Find(context) is { } user:
                SendLoginFailure(user.SessionId, LoginError.Unavailable);
                SendLogoutToGlobalManager(user, logFailure: false);
                Users.Unregister(user.SessionId);
                return;
            case AgentOpcodes.MoveTargetReq:
                if (_moves.Remove(context, out MoveRequest? request))
                    SendRelayReply(request.RequestSession, request.RelayId, AgentProtocol.MoveFailure(request.JID, 2));
                return;
            case AgentOpcodes.UserLoginReq:
            case AgentOpcodes.ShardLoginReq:
            case AgentOpcodes.UserLogout:
            case AgentOpcodes.ShardLogout:
                return;
        }
        Log.Warning($"unhandled relay msg error : wRealMsgID : 0x{opcode:X} : dwParam : 0x{context:X}");
    }

    /// <summary>
    /// The cord to a body is gone (FarmManagers aside): its users are disconnected and logged out
    /// at the GlobalManager, and this server goes back to state 4.
    /// </summary>
    protected override void OnCordClosed(ServerCord cord, ServerBody? peer)
    {
        if (peer is null || peer.Module == ServerArch.FindModuleByName("FarmManager"))
            return;
        List<AgentUser> lost = Users.UsersOfBody(peer.Id);
        MassiveMsg logout = new(MassiveMode.Write) { Opcode = AgentOpcodes.UserLogout };
        logout.WriteUInt16((ushort)lost.Count);
        foreach (AgentUser user in lost)
        {
            Disconnect(user.SessionId);
            logout.WriteUInt32(user.JID);
            Users.Unregister(user.SessionId);
        }
        if (_multiRelays.TryGetValue(cord.SessionId, out MultiRelay? pending))
            pending.Reset();
        RelayMassiveMsgToBody(logout, GlobalManagerId, 0, 0, 0);
        Log.Printf(Log.FatalToFileFlags, $"{peer.Id}:{peer.Module?.Name} is blind : {(ushort)lost.Count} users are banned");
        ServerApp.Current?.SetServerState(4);
    }

    /// <summary>A client session was lost: logout at the GlobalManager and the game server.</summary>
    protected override void OnSessionClosed(uint sessionId)
    {
        if (Users.Find(sessionId) is not { } user)
            return;
        SendLogoutToGlobalManager(user, logFailure: false);
        RelayMsgToBody(new Msg(AgentOpcodes.ShardLogout).WriteUInt32(user.JID), user.HomeBodyId, 0, 0, user.SessionId);
        DropPendingMassive(sessionId, null);
        Users.Unregister(user.SessionId);
    }

    // ---------------------------------------------------------------------------------------
    // XTrap

    /// <summary>
    /// The challenge pass: every user whose step is due gets 0x2113 {1, 1, data}. A detection
    /// (non-zero XTrap_CS_Step1) is logged and the session closed after the pass when
    /// <see cref="XTrapDetection"/> is on; otherwise it is ignored, as the patched AgentServer.exe does.
    /// </summary>
    private void RunXTrapPassIfDue()
    {
        long now = Environment.TickCount64;
        if (!XTrap.IsPassDue(now))
            return;
        Span<byte> challenge = stackalloc byte[XTrapModule.PacketSize];
        List<uint>? detected = null;
        foreach (AgentUser user in Users.GetUsers())
        {
            challenge.Clear();
            if (!XTrap.TryChallenge(user, now, challenge, out uint result))
                continue;
            Msg msg = new Msg(AgentOpcodes.XTrap, true).WriteByte(1).WriteByte(1);
            msg.WriteBytes(challenge);
            Engine.SendMsg(user.SessionId, msg);
            if (result != 0 && XTrapDetection)
            {
                Log.Fatal($"[For Xtrap] Hack Detect!! {user.Account}");
                Log.Printf(Log.FatalToFileFlags, $"[For Xtrap] Hack Detect!! {user.Account}");
                (detected ??= []).Add(user.SessionId);
            }
        }
        foreach (uint sessionId in detected ?? [])
            Disconnect(sessionId);
    }

    /// <summary>0x2113 {BYTE type 2, BYTE step 2, 1024 bytes} from a user: the answer to a challenge.</summary>
    private void OnXTrapAnswer(Msg msg)
    {
        if (Users.Find(msg.SessionId) is not { } user)
        {
            msg.SkipRemaining();
            return;
        }
        if (msg.ReadByte() != 2)
        {
            Log.Fatal(KoreanTexts.XTrapWrongPacket);
            msg.SkipRemaining();
            return;
        }
        Span<byte> answer = stackalloc byte[1 + XTrapModule.PacketSize];
        msg.ReadBytes(answer);
        if (answer[0] == 2)
            XTrap.CheckAnswer(user, answer[1..]);
    }

    // ---------------------------------------------------------------------------------------
    // Helpers

    private static void Disconnect(uint sessionId) => Engine.DisconnectSession(sessionId, CloseReason.IntentionalKill);

    private static void SendLoginFailure(uint sessionId, LoginError error) => Engine.SendMsg(sessionId, AgentProtocol.LoginFailure(error));

    /// <summary>0x6202 {WORD 1, DWORD JID} to the GlobalManager.</summary>
    private void SendLogoutToGlobalManager(AgentUser user, bool logFailure)
    {
        MassiveMsg logout = new(MassiveMode.Write) { Opcode = AgentOpcodes.UserLogout };
        logout.WriteUInt16(1).WriteUInt32(user.JID);
        if (!RelayMassiveMsgToBody(logout, GlobalManagerId, 0, 0, 0) && logFailure)
            Log.Warning(KoreanTexts.BigTrouble);
    }

    /// <summary>The peer address of a session (IPv4-mapped addresses as IPv4); network order, 0 when not IPv4.</summary>
    private static bool TryGetPeerAddress(uint sessionId, out string ip, out uint ipValue)
    {
        ipValue = 0;
        if (NetEngine.Current is null || !NetEngine.Current.GetSessionPeerAddress(sessionId, out ip, out _))
        {
            ip = string.Empty;
            return false;
        }
        if (IPAddress.TryParse(ip, out IPAddress? address))
        {
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            ip = address.ToString();
            if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                ipValue = BitConverter.ToUInt32(address.GetAddressBytes());
        }
        return true;
    }

    /// <summary>
    /// "WARNING!! A SUSPECT DETECTED!!!" for a refused or faulting client message, when
    /// <see cref="XTrapDetection"/> is on (the patched AgentServer.exe logs nothing here).
    /// </summary>
    private void ReportSuspect(ushort opcode, uint sessionId)
    {
        if (!XTrapDetection)
            return;
        AgentUser? user = Users.Find(sessionId);
        bool hasAddress = TryGetPeerAddress(sessionId, out string ip, out _);
        string text = user is not null
            ? $"WARNING!! A SUSPECT DETECTED!!! JID[{user.JID}] IP[{(hasAddress ? ip : user.IP.ToString(System.Globalization.CultureInfo.InvariantCulture))}] UserID[{user.Account}] MsgID[0x{opcode:x}]"
            : hasAddress
                ? $"WARNING!! A SUSPECT DETECTED!!! MsgID[0x{opcode:x}] IP[{ip}]"
                : $"WARNING!! A SUSPECT DETECTED!!! MsgID[0x{opcode:x}]";
        Log.Printf(Log.FatalToFileFlags, text);
    }
}
