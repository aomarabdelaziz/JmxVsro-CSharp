using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs.Smc;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

// Control of the server bodies: ping, launch and shutdown, service mode, status, GatewayServer
// refresh, and requests passed on to a body.
public sealed partial class ServiceManager
{
    private const int GameServerRecordSize = 2443;

    private void RegisterBodyHandlers()
    {
        OnRequest(0x7005, OnPingBody);
        OnAnswer(0xA300, OnPingAnswer);
        OnRequest(0x7006, msg => SendToMachineManager(msg, 0x6301, 0xB006, "Launch Server REQ"));
        OnRequest(0x7007, msg => SendToMachineManager(msg, 0x6302, 0xB007, "Shutdown Server REQ"));
        OnRequest(0x7308, OnStopBody);
        OnAnswer(0xA301, (msg, context) => AnswerBodyCommand(msg, context, 0xB006));
        OnAnswer(0xA302, (msg, context) => AnswerBodyCommand(msg, context, 0xB007));
        OnAnswer(0xA31D, (msg, context) => AnswerBodyCommand(msg, context, 0xB308));
        OnRequest(0x7008, OnServiceMode);
        OnAnswer(0xA303, OnServiceModeAnswer);
        OnRequest(0x7009, OnBodyStatus);
        OnAnswer(0xA304, OnBodyStatusAnswer);
        OnRequest(0x7202, OnRefreshGateways);
        OnAnswer(0xA307, OnRefreshGatewayAnswer);
        OnRequest(0x7203, OnPassOnRequest);
        OnMassiveRequest(0x4023, OnPassOnGameServerRecords);
        OnAnswer(0x8023, OnGameServerRecordsAnswer);
    }

    /// <summary>0x7005 {WORD body}: a ping (0x6300); 0xB005 {1, body, DWORD ms} or {2, body}.</summary>
    private void OnPingBody(Msg msg)
    {
        ushort bodyId = msg.ReadUInt16();
        if (!Relay(new Msg(0x6300), bodyId, new RelayContext(msg.SessionId, bodyId, (uint)Environment.TickCount)))
            Send(msg.SessionId, new Msg(0xB005).WriteByte(2).WriteUInt16(bodyId));
    }

    private void OnPingAnswer(Msg msg, uint context)
    {
        msg.ReadByte();
        if (_relays.Take(context) is not { } relay)
            return;
        uint elapsed = (uint)Environment.TickCount - relay.Value;
        Send(relay.SmcSession, new Msg(0xB005).WriteByte(1).WriteUInt16(relay.BodyId).WriteUInt32(elapsed));
    }

    /// <summary>
    /// 0x7006 / 0x7007 {WORD body}: launch or shut down a body through its machine's MachineManager
    /// (0x6301 / 0x6302 {module}); {2, 4, body} for an unknown body, {2, 3, body} when the relay fails.
    /// </summary>
    private void SendToMachineManager(Msg msg, ushort relayOpcode, ushort replyOpcode, string logText)
    {
        ushort bodyId = msg.ReadUInt16();
        Audit(msg.SessionId, SmcLogType.ServerControl, $"{logText} : {bodyId}");
        if (ServerArch.FindBody(bodyId) is not { } body)
        {
            Send(msg.SessionId, BodyCommandFailure(replyOpcode, 4, bodyId));
            return;
        }
        Msg relay = new Msg(relayOpcode).WriteByte(body.ModuleId);
        if (!Relay(relay, body.Machine?.MachineManagerId ?? 0, new RelayContext(msg.SessionId, bodyId)))
            Send(msg.SessionId, BodyCommandFailure(replyOpcode, 3, bodyId));
    }

    /// <summary>0x7308 {WORD body}: the body stops itself (0x631D).</summary>
    private void OnStopBody(Msg msg)
    {
        ushort bodyId = msg.ReadUInt16();
        Audit(msg.SessionId, SmcLogType.ServerControl, $"Shutdown Server REQ : {bodyId}");
        if (ServerArch.FindBody(bodyId) is null)
        {
            Send(msg.SessionId, BodyCommandFailure(0xB308, 4, bodyId));
            return;
        }
        if (!Relay(new Msg(0x631D), bodyId, new RelayContext(msg.SessionId, bodyId)))
            Send(msg.SessionId, BodyCommandFailure(0xB308, 3, bodyId));
    }

    /// <summary>0xA301 / 0xA302 / 0xA31D {BYTE result, BYTE error when 2}: {1, body} or {2, error, body}.</summary>
    private void AnswerBodyCommand(Msg msg, uint context, ushort replyOpcode)
    {
        Msg reply = new(replyOpcode);
        if (msg.ReadByte() == 2)
            reply.WriteByte(2).WriteByte(msg.ReadByte());
        else
            reply.WriteByte(1);
        if (_relays.Take(context) is not { } relay)
            return;
        Send(relay.SmcSession, reply.WriteUInt16(relay.BodyId));
    }

    /// <summary>0x7008 {BYTE operation, WORD body}: the service mode of a body (0x6303 {operation}).</summary>
    private void OnServiceMode(Msg msg)
    {
        byte operation = msg.ReadByte();
        ushort bodyId = msg.ReadUInt16();
        Audit(msg.SessionId, SmcLogType.ServerControl, $"Operate Service REQ : operation[{operation}], server_id[{bodyId}]");
        if (ServerArch.FindBody(bodyId) is null)
        {
            Send(msg.SessionId, new Msg(0xB008).WriteByte(2).WriteByte(2).WriteByte(operation).WriteUInt16(bodyId));
            return;
        }
        if (!Relay(new Msg(0x6303).WriteByte(operation), bodyId, new RelayContext(msg.SessionId, bodyId, operation)))
            Send(msg.SessionId, new Msg(0xB008).WriteByte(2).WriteByte(1).WriteByte(operation).WriteUInt16(bodyId));
    }

    /// <summary>0xA303 {BYTE result, BYTE check, BYTE mode}: 0xB008 {result, check, operation, body}.</summary>
    private void OnServiceModeAnswer(Msg msg, uint context)
    {
        byte result = msg.ReadByte();
        byte check = msg.ReadByte();
        msg.ReadByte();     // the mode
        if (_relays.Take(context) is { } relay)
            Send(relay.SmcSession, new Msg(0xB008).WriteByte(result).WriteByte(check).WriteByte((byte)relay.Value).WriteUInt16(relay.BodyId));
    }

    /// <summary>0x7009 {WORD body}: the status of a body in service (0x6304).</summary>
    private void OnBodyStatus(Msg msg)
    {
        ushort bodyId = msg.ReadUInt16();
        if (ServerArch.FindBody(bodyId) is not { State: 5 })
        {
            Send(msg.SessionId, new Msg(0xB009).WriteByte(2).WriteByte(1).WriteUInt16(bodyId));
            return;
        }
        if (!Relay(new Msg(0x6304), bodyId, new RelayContext(msg.SessionId, bodyId)))
            Send(msg.SessionId, new Msg(0xB009).WriteByte(2).WriteByte(2).WriteUInt16(bodyId));
    }

    /// <summary>0xA304 {BYTE result, data}: 0xB009 {1, body, data} or {2, 3, body}.</summary>
    private void OnBodyStatusAnswer(Msg msg, uint context)
    {
        byte result = msg.ReadByte();
        if (_relays.Take(context) is { } relay)
        {
            Msg reply = new(0xB009);
            if (result == 2)
                reply.WriteByte(2).WriteByte(3).WriteUInt16(relay.BodyId);
            else
                reply.WriteByte(1).WriteUInt16(relay.BodyId).WriteBytes(msg.UnreadSpan);
            Send(relay.SmcSession, reply);
        }
        msg.SkipRemaining();
    }

    /// <summary>0x7202: every GatewayServer refreshes its data (0x6307); 0xB202 {body, 1 or 2} per GatewayServer.</summary>
    private void OnRefreshGateways(Msg msg)
    {
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway)
                continue;
            if (!Relay(new Msg(0x6307), body.Id, new RelayContext(msg.SessionId, body.Id)))
                Send(msg.SessionId, new Msg(0xB202).WriteUInt16(body.Id).WriteByte(2));
        }
    }

    private void OnRefreshGatewayAnswer(Msg msg, uint context)
    {
        if (_relays.Take(context) is { } relay)
            Send(relay.SmcSession, new Msg(0xB202).WriteUInt16(relay.BodyId).WriteByte(1));
    }

    /// <summary>
    /// 0x7203 {WORD body, WORD opcode, data}: relayed as &lt;opcode&gt; {DWORD account ID, account
    /// name, data}. The answer comes back through <see cref="PassOnAnswer(Msg, uint)"/>.
    /// </summary>
    private void OnPassOnRequest(Msg msg)
    {
        ushort bodyId = msg.ReadUInt16();
        ushort opcode = msg.ReadUInt16();
        // Requests come from logged-in consoles only (the original asserted).
        if (FindConsole(msg.SessionId) is { } console)
        {
            Msg relay = new Msg(opcode).WriteUInt32(console.AccountId).WriteString(console.Account);
            relay.WriteBytes(msg.UnreadSpan);
            if (!Relay(relay, bodyId, new RelayContext(msg.SessionId, bodyId, opcode)))
                Send(msg.SessionId, new Msg(0xB203).WriteByte(2).WriteUInt16(bodyId).WriteUInt16(opcode));
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// 0x4023 (massive) {WORD body, (BYTE 1, 2443-byte record)..., BYTE 0}: relayed to the body;
    /// its answer 0x8023 goes back to the SMC ({0} when the relay fails).
    /// </summary>
    private void OnPassOnGameServerRecords(MassiveMsg msg)
    {
        ushort bodyId = msg.ReadUInt16();
        MassiveMsg relay = SmcReply.NewMassive(0x4023);
        byte[] record = new byte[GameServerRecordSize];
        while (msg.ReadByte() == 1)
        {
            msg.Read(record);
            relay.WriteByte(1).Write(record);
        }
        relay.WriteByte(0);

        uint handle = _relays.Add(new RelayContext(msg.SessionId, bodyId, 0x4023));
        if (!_main.RelayMassiveMsgToBody(relay, bodyId, 0, 0, handle))
        {
            _relays.Remove(handle);
            Send(msg.SessionId, new Msg(0x8023).WriteByte(0));
        }
    }

    private void OnGameServerRecordsAnswer(Msg msg, uint context)
    {
        // Without a context the original called through a NULL object; there is no SMC to answer.
        if (_relays.Take(context) is { } relay)
            Send(relay.SmcSession, new Msg(0x8023).WriteByte(1));
    }
}
