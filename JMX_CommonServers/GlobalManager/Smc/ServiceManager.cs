using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs.Smc;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

/// <summary>
/// The service manager (CServiceManagerProcess): the requests of the service manager consoles
/// (SMC). Requests 0x7xxx are answered with 0xBxxx.
/// </summary>
/// <remarks>
/// Requests for other servers are relayed (0x6008) with a <see cref="RelayContext"/>, and the SMC
/// is answered when the answer (0xA008) or the relay failure comes back. It belongs to the main
/// process, which passes it the messages it has no handler for, the closed sessions, the relay
/// failures and the file transfer events; everything runs on the main process thread.
/// <para>
/// The handlers are split by topic into partial files: <c>.Login</c>, <c>.Bodies</c>,
/// <c>.Shards</c>, <c>.Users</c>, <c>.Admin</c> and <c>.Patch</c>.
/// </para>
/// </remarks>
public sealed partial class ServiceManager
{
    private delegate void Handler(Msg? msg, uint relayId, uint context, MassiveMsg? massive);

    private readonly GlobalManagerMainProcess _main;
    private readonly Dictionary<ushort, Handler> _handlers = [];
    private readonly RelayContextTable _relays = new();
    private readonly object _consolesSync = new();
    private readonly Dictionary<uint, SmcConsole> _consoles = [];

    public ServiceManager(GlobalManagerMainProcess main)
    {
        _main = main;
        RegisterLoginHandlers();
        RegisterBodyHandlers();
        RegisterShardHandlers();
        RegisterUserHandlers();
        RegisterAdminHandlers();
        RegisterPatchHandlers();
    }

    private ProcessTask? Task => _main.Owner;

    /// <summary>The logged-in consoles (a copy, for the module window).</summary>
    public SmcConsole[] GetConsoles()
    {
        lock (_consolesSync)
            return [.. _consoles.Values];
    }

    private SmcConsole? FindConsole(uint sessionId)
    {
        lock (_consolesSync)
            return _consoles.GetValueOrDefault(sessionId);
    }

    // ---------------------------------------------------------------------------------------
    // Dispatch

    /// <summary>
    /// The handler of the message's opcode, else an answer passed on to its SMC. False for a
    /// request without a handler (left to the main process).
    /// </summary>
    public bool Dispatch(Msg? msg, MassiveMsg? massive, uint relayId, uint context)
    {
        ushort opcode = massive?.Opcode ?? msg?.Opcode ?? 0;
        if (msg is null && massive is null)
            return true;
        if (_handlers.TryGetValue(opcode, out Handler? handler))
        {
            handler(msg, relayId, context, massive);
            return true;
        }
        return massive is not null ? PassOnAnswer(massive, context) : PassOnAnswer(msg!, context);
    }

    /// <summary>A request of an SMC.</summary>
    private void OnRequest(ushort opcode, Action<Msg> handler) =>
        _handlers[opcode] = (msg, relayId, context, massive) => Packet(msg, relayId, context, massive, m => handler(m));

    /// <summary>A massive request of an SMC.</summary>
    private void OnMassiveRequest(ushort opcode, Action<MassiveMsg> handler) =>
        _handlers[opcode] = (msg, relayId, context, massive) =>
        {
            if (massive is not null)
                handler(massive);
            else
                PassOnAnswer(msg!, context);
        };

    /// <summary>The answer of a relayed request; the context identifies the SMC.</summary>
    private void OnAnswer(ushort opcode, Action<Msg, uint> handler) =>
        _handlers[opcode] = (msg, relayId, context, massive) => Packet(msg, relayId, context, massive, m => handler(m, context));

    /// <summary>A request relayed to this server; the relay ID is for the reply.</summary>
    private void OnRelayedRequest(ushort opcode, Action<Msg, uint> handler) =>
        _handlers[opcode] = (msg, relayId, context, massive) => Packet(msg, relayId, context, massive, m => handler(m, relayId));

    private void Packet(Msg? msg, uint relayId, uint context, MassiveMsg? massive, Action<Msg> handler)
    {
        if (msg is not null)
            handler(msg);
        else
            PassOnAnswer(massive!, context);
    }

    // Requests (0x2xxx, 0x3xxx) are left to the main process.
    private static bool IsRequest(ushort opcode) => (opcode & 0x2000) != 0 || (opcode & 0x3000) == 0x3000;

    /// <summary>
    /// The answer of a request passed on for an SMC (0x7203, 0x4023): 0xB203 {1, WORD opcode, the
    /// answer without its leading account name}; the account name goes to the audit log.
    /// </summary>
    private bool PassOnAnswer(Msg msg, uint context)
    {
        if (IsRequest(msg.Opcode))
            return false;
        if (_relays.Take(context) is not { } relay)
        {
            // No SMC to answer (the original used the context as it was).
            msg.SkipRemaining();
            return true;
        }
        Msg reply = new Msg(0xB203).WriteByte(1).WriteUInt16(msg.Opcode);
        string text = msg.Opcode != 0x8004 ? msg.ReadString() : string.Empty;
        reply.WriteBytes(msg.UnreadSpan);
        byte result = msg.UnreadSize > 0 ? msg.ReadByte() : (byte)0;
        if (result != 2 && text.Length > 0)
            AuditAnswer(relay.SmcSession, AnswerLogType(msg.Opcode), text);
        Send(relay.SmcSession, reply);
        msg.SkipRemaining();
        return true;
    }

    private bool PassOnAnswer(MassiveMsg msg, uint context)
    {
        if (IsRequest(msg.Opcode))
            return false;
        if (_relays.Take(context) is not { } relay)
        {
            msg.ReleaseMsgs();
            return true;
        }
        MassiveMsg reply = SmcReply.NewMassive(0xB203).WriteByte(1).WriteUInt16(msg.Opcode);
        string text = GmUtil.ReadMassiveString(msg);
        reply.AppendFrom(msg, true);
        byte result = msg.UnreadSize > 0 ? msg.ReadByte() : (byte)0;
        if (result != 2)
            AuditAnswer(relay.SmcSession, AnswerLogType(msg.Opcode), text);
        reply.SendTo(relay.SmcSession, false);
        return true;
    }

    // SMLog_GetAnswerType: the log type of a passed-on answer.
    private static SmcLogType AnswerLogType(ushort opcode) => opcode switch
    {
        0x8004 => (SmcLogType)0x14,
        0x8001 or 0x800E => (SmcLogType)0x17,
        0x8002 or 0x8005 or 0x8008 or 0x800C or 0x8010 => (SmcLogType)0x15,
        0x8007 => (SmcLogType)0x16,
        0x8009 or 0x800A => (SmcLogType)0x10,
        _ => SmcLogType.Query,
    };

    // ---------------------------------------------------------------------------------------
    // Events of the main process

    /// <summary>A relay for an SMC failed: the failure answer of its request.</summary>
    public void OnRelayFailed(ushort opcode, uint context)
    {
        switch (opcode)
        {
            case 0x6308:    // patch preparation and shard service type: no SMC context
            case 0x6312:
                return;
            case 0x6310:    // shard setting: the context is the SMC session itself
                SendShardSettingFailure(context);
                return;
        }

        if (_relays.Take(context) is not { } relay)
            return;
        Msg? reply = opcode switch
        {
            0x620D => new Msg(0xB201).WriteByte(2).WriteByte(2),
            0x6300 => new Msg(0xB005).WriteByte(2).WriteUInt16(relay.BodyId),
            0x6301 => BodyCommandFailure(0xB006, 3, relay.BodyId),
            0x6302 => BodyCommandFailure(0xB007, 3, relay.BodyId),
            0x631D => BodyCommandFailure(0xB308, 3, relay.BodyId),
            0x6303 => new Msg(0xB008).WriteByte(2).WriteByte(1).WriteByte((byte)relay.Value).WriteUInt16(relay.BodyId),
            0x6304 => new Msg(0xB009).WriteByte(2).WriteByte(2).WriteUInt16(relay.BodyId),
            0x6307 => new Msg(0xB202).WriteUInt16(relay.BodyId).WriteByte(2),
            // A request opcode has no answer (the original kept its context).
            _ when (opcode & 0x2000) != 0 => null,
            _ => new Msg(0xB203).WriteByte(2).WriteUInt16(relay.BodyId).WriteUInt16((ushort)relay.Value),
        };
        if (reply is not null)
            Send(relay.SmcSession, reply);
    }

    /// <summary>An SMC logged out: its patch work is dropped.</summary>
    public void OnSessionClosed(uint sessionId)
    {
        SmcConsole? console = FindConsole(sessionId);
        if (console is null)
            return;
        ServerArch.NotifySessions.Remove(sessionId);
        Log.Notify($"sm user logout : {console.Account}");
        if (console == _upload.Uploader && _upload.Step != PatchStep.None)
            CancelPatchUpload();
        if (_preparation.IsActive && sessionId == _preparation.SessionId)
            _preparation.Reset();
        Audit(sessionId, SmcLogType.LoginLogout, $"Logout : {console.Account}");
        lock (_consolesSync)
            _consoles.Remove(sessionId);
    }

    /// <summary>The automated punishment of the failed-validation tracking (_RegisterAutomatedPunishment).</summary>
    public bool RegisterAutomatedPunishment(string account, string punisher, string guide, string description, uint blockMinutes)
    {
        if (PostJob(AutomatedPunishmentJob.Create(Task, account, punisher, guide, description, blockMinutes)))
            return true;
        Log.Warning($"RegisterAutomatedServerPunishment Failed for User[{account}]");
        return false;
    }

    // ---------------------------------------------------------------------------------------
    // Audit log (_SMCLog): every line is a job.

    /// <summary>A line of the console's account (cut to MAX_PATH characters, as the original).</summary>
    private void Audit(uint sessionId, SmcLogType type, string text) =>
        AuditAnswer(sessionId, type, text.Length > 259 ? text[..259] : text);

    private void AuditAnswer(uint sessionId, SmcLogType type, string text)
    {
        if (FindConsole(sessionId) is { } console)
            PostJob(SmcAuditJob.Create(Task, console.Account, (byte)type, text));
    }

    private void AuditUser(string account, string text) =>
        PostJob(SmcAuditJob.Create(Task, account, (byte)SmcLogType.UserText, text));

    // ---------------------------------------------------------------------------------------
    // Helpers

    private bool PostJob(OverlapJobLocal job) => _main.SendOverlapJob(job, null);

    /// <summary>Relays the message with a new context; false (and the context dropped) when it failed.</summary>
    private bool Relay(Msg msg, ushort bodyId, RelayContext context)
    {
        uint handle = _relays.Add(context);
        if (_main.RelayMsgToBody(msg, bodyId, 0, 0, handle))
            return true;
        _relays.Remove(handle);
        return false;
    }

    private void BroadcastToConsoles(Msg msg)
    {
        foreach (SmcConsole console in GetConsoles())
            Send(console.SessionId, msg);
    }

    // The queries of the handlers: the division DB, connection 1.
    private static DBQuery DivisionQuery(int rowSize = 0x104) => new(GmDB.Default, 1, rowSize);

    private static void Send(uint sessionId, Msg msg) => SmcReply.Send(sessionId, msg);

    private static Msg BodyCommandFailure(ushort opcode, byte error, ushort bodyId) =>
        new Msg(opcode).WriteByte(2).WriteByte(error).WriteUInt16(bodyId);
}
