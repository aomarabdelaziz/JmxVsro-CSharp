using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.SMC.Core;

// What the console's task needs from the main window. Every call may come from the task's
// thread; the frame runs them on the UI thread.
public interface ISmcFrame
{
    // A message the task does not handle itself (msg, or massive for a completed massive
    // message): to the architecture or the plugins.
    void PostDispatch(Msg? msg, MassiveMsg? massive);
    // Runs the action on the UI thread (the architecture is used there only).
    void Post(Action action);
    // The division manager identified itself (bWrongPeer false) or the peer was not one (true).
    void PostConnected(bool bWrongPeer);
    // The session to the division manager closed.
    void PostDisconnected();
    // Closes the main window.
    void PostClose();
}

// The console's task (CSMProcess): logs in to the division manager, keeps the session alive and
// hands every other message to the frame window.
public sealed class SmcProcess : ServiceObject
{
    // Protocol version of the login (0x7001); the division manager refuses other values. The
    // login dialog shows it.
    public const uint ProtocolVersion = 24;

    private readonly SmcNet _net;
    private readonly SmcSetting _setting;
    private ISmcFrame _frame = null!;
    private System.Threading.Timer? _timer;
    private MassiveMsg? _massive;                   // being received
    private readonly Dictionary<ushort, Action<Msg?, MassiveMsg?>> _handlers = [];

    public SmcProcess(SmcNet net, SmcSetting setting)
    {
        _net = net;
        _setting = setting;
    }

    // param is the frame window. Every opcode goes to OnUnhandledMsg but those registered here.
    public override bool Initialize(ProcessTask owner, object? param)
    {
        base.Initialize(owner, param);
        _frame = (ISmcFrame)param!;
        _handlers[SessionEvent.Connected] = OnSessionConnected;
        _handlers[SessionEvent.Closed] = OnSessionClosed;
        _handlers[SessionEvent.Handshaked] = OnSessionHandshaked;
        _handlers[0x2001] = OnMsg_2001;
        _handlers[0x2007] = OnTimer;
        _handlers[MassiveMsg.Opcode600D] = OnMsg_600D;
        _handlers[0xB001] = OnMsg_B001;
        _handlers[0xB002] = OnMsg_B002;
        _handlers[0xB203] = OnMsg_B203;
        return true;
    }

    // Pops the task's messages and calls their handlers.
    public override void Run(ProcessTask task, int nIndex)
    {
        while (!task.IsStopping)
        {
            if (!task.Queue.Pop(out Msg? msg))
                break;
            if (msg == null)
                continue;
            try
            {
                if (_handlers.TryGetValue(msg.Opcode, out Action<Msg?, MassiveMsg?>? handler))
                    handler(msg, null);
                else
                    OnUnhandledMsg(msg, null);
            }
            catch (Exception e)
            {
                SmcLog.Write(SmcLog.Fatal, $"msg handler failed : 0x{msg.Opcode:x} : {e.Message}");
            }
        }
    }

    // Stops the timer.
    public override void SignalStop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void OnUnhandledMsg(Msg? msg, MassiveMsg? massive) => _frame.PostDispatch(msg, massive);

    private static void OnSessionConnected(Msg? msg, MassiveMsg? massive)
    {
        msg!.ReadUInt32();
        msg.ReadUInt32();
    }

    private void OnSessionClosed(Msg? msg, MassiveMsg? massive)
    {
        msg!.ReadUInt32();
        msg.ReadUInt32();
        _frame.PostDisconnected();
        SmcLog.Write(SmcLog.Fatal, "connection closed");
        _net.IsConnected = false;
    }

    // The security handshake finished: 0x2001 {"ServiceManager", 0} and the timer.
    private void OnSessionHandshaked(Msg? msg, MassiveMsg? massive)
    {
        uint dwSessionId = msg!.ReadUInt32();
        msg.ReadUInt32();
        Msg identity = new(0x2001);
        identity.WriteString("ServiceManager");
        identity.WriteByte(0);
        NetEngine.Current?.SendMsg(dwSessionId, identity);
        ProcessTask owner = Owner!;
        _timer = new System.Threading.Timer(_ => owner.Queue.Push(new Msg(0x2007)), null, TimerPeriodMs, TimerPeriodMs);
    }

    private const int TimerPeriodMs = (int)SmcNet.TimerPeriod;

    // 0x2001 {string module, BYTE}: a GlobalManager gets the login 0x7001 {ID, MD5 password,
    // MD5 SSNumber2, DWORD protocol version}; any other peer is disconnected.
    private void OnMsg_2001(Msg? msg, MassiveMsg? massive)
    {
        string module = msg!.ReadString();
        msg.ReadByte();
        if (!Ansi.EqualsNoCase(module, "GlobalManager"))
        {
            NetEngine.Current?.DisconnectSession(msg.SessionId, OpenVSRO.BSNet.CloseReason.IntentionalKill);
            _frame.PostConnected(true);
            return;
        }
        _frame.PostConnected(false);
        Msg login = new(0x7001);
        login.WriteString(_setting.UserId);
        login.WriteString(_setting.PasswordMD5);
        login.WriteString(_setting.SSNumber2MD5);
        login.WriteUInt32(ProtocolVersion);
        NetEngine.Current?.SendMsg(msg.SessionId, login);
        _net.IsConnected = true;
    }

    // 0x2007 (timer): 0x7204 (user counts) and the keep-alive 0x2002 when nothing was sent for
    // KeepAliveInterval.
    private void OnTimer(Msg? msg, MassiveMsg? massive)
    {
        NetEngine.Current?.SendMsg(_net.SessionId, new Msg(0x7204));
        if (!_net.IsConnected || _net.SessionId == 0)
            return;
        if (Environment.TickCount64 - _net.LastSendTick < SmcNet.KeepAliveInterval)
            return;
        NetEngine.Current?.SendMsg(_net.SessionId, new Msg(0x2002));
        _net.UpdateLastSendTick();
    }

    // 0x600D: {BYTE 1, WORD parts, WORD opcode} starts a massive message, {BYTE 0, data} is a
    // part of it.
    private void OnMsg_600D(Msg? msg, MassiveMsg? massive)
    {
        byte bHeader = msg!.ReadByte();
        if (bHeader != 0)
        {
            ushort wPartCount = msg.ReadUInt16();
            ushort wOpcode = msg.ReadUInt16();
            _massive?.ReleaseMsgs();
            _massive = new MassiveMsg(MassiveMode.Read);
            _massive.SetRecvHeader(wOpcode, wPartCount);
            return;
        }
        // A part without a header is ignored.
        if (_massive == null || !_massive.AddRecvPart(msg))
            return;
        MassiveMsg received = _massive;
        _massive = null;
        received.SessionId = msg.SessionId;
        if (_handlers.TryGetValue(received.Opcode, out Action<Msg?, MassiveMsg?>? handler))
            handler(null, received);
        else
            OnUnhandledMsg(null, received);
    }

    // Login answer {BYTE 2, BYTE error} or {BYTE 1, BYTE security group, BYTE division,
    // security data}; then 0x7002 asks for the architecture.
    private void OnMsg_B001(Msg? msg, MassiveMsg? massive)
    {
        if (massive == null)
        {
            msg?.SkipRemaining();
            return;
        }
        byte byResult = massive.ReadByte();
        if (byResult == 2)
        {
            byte byError = massive.ReadByte();
            string? text = LoginErrorText(byError);
            _frame.Post(() =>
            {
                if (text != null)
                    MessageBox.Show(text, "fatal error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            });
            _frame.PostClose();
            return;
        }
        byte bySecurityGroup = massive.ReadByte();
        byte byDivisionId = massive.ReadByte();
        uint dwSessionId = massive.SessionId;
        _frame.Post(() =>
        {
            _setting.SecurityGroup = bySecurityGroup;
            SmcArchitecture arch = _net.Architecture!;
            arch.ReadSecurityData(massive);
            arch.SetCurrentDivision(byDivisionId);
            NetEngine.Current?.SendMsg(dwSessionId, new Msg(0x7002));
            _setting.LoggedIn = true;
        });
    }

    // The texts of the original (spelling kept).
    public static string? LoginErrorText(byte byError) => byError switch
    {
        1 => "cannot connect to division manager (wrong version)",
        2 => "cannot connect to division manager (invalid user info)",
        3 => "connot connect to division manager (server internal error)",
        4 => "connot connect to division manager (access denied)",
        _ => null,
    };

    // The architecture.
    private void OnMsg_B002(Msg? msg, MassiveMsg? massive)
    {
        if (massive == null)
        {
            msg?.SkipRemaining();
            return;
        }
        _frame.Post(() =>
        {
            if (!_net.Architecture!.Build(massive))
                SmcLog.Write(SmcLog.Fatal, "cannot build server architecture info");
            SmcLog.Write(SmcLog.Notify, "server manager login completed");
        });
    }

    // The failure form of 0xB203 for the frame window: 0xB203 {2, body, opcode}.
    private static Msg NewRelayFailedMsg(ushort wBodyId, ushort wOpcode)
    {
        SmcLog.Write(SmcLog.Fatal, $"shard startup server msg failed : server_id[{wBodyId}] msg_id[0x{wOpcode:X}]");
        Msg failed = new(0xB203);
        failed.WriteByte(2);
        failed.WriteUInt16(wBodyId);
        failed.WriteUInt16(wOpcode);
        return failed;
    }

    // Answer of a request relayed to a body (0x7203): {BYTE 1, WORD opcode, data} goes to the
    // frame window as a message with that opcode; {BYTE 2, WORD body, WORD opcode} as 0xB203
    // {2, body, opcode}.
    private void OnMsg_B203(Msg? msg, MassiveMsg? massive)
    {
        if (msg != null)
        {
            byte byResult = msg.ReadByte();
            if (byResult == 2)
            {
                ushort wBodyId = msg.ReadUInt16();
                ushort wOpcode = msg.ReadUInt16();
                _frame.PostDispatch(NewRelayFailedMsg(wBodyId, wOpcode), null);
                return;
            }
            msg.Opcode = msg.ReadUInt16();
            _frame.PostDispatch(msg, null);
            return;
        }
        if (massive == null)
            return;
        byte byMassiveResult = massive.ReadByte();
        if (byMassiveResult == 2)
        {
            ushort wBodyId = massive.ReadUInt16();
            ushort wOpcode = massive.ReadUInt16();
            _frame.PostDispatch(NewRelayFailedMsg(wBodyId, wOpcode), null);
            return;
        }
        massive.Opcode = massive.ReadUInt16();
        _frame.PostDispatch(null, massive);
    }
}
