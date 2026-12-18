using OpenVSRO.AgentServer.Protocol;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// The game server's packets to the clients: to one session (0x2209), to a list carried in the
// packet (0x220A), or to a list collected beforehand (0x220F, then 0x220E with the data).
public sealed partial class AgentMainProcess
{
    /// <summary>The targets 0x220F collected for the next 0x220E of a server session.</summary>
    private sealed class MultiRelay
    {
        public ushort Opcode;                       // 0 while nothing is collected
        public readonly List<uint> Targets = [];

        public void Reset()
        {
            Opcode = 0;
            Targets.Clear();
        }
    }

    private readonly Dictionary<uint, MultiRelay> _multiRelays = [];

    private void RegisterRelayHandlers()
    {
        HandlePacket(AgentOpcodes.RelayToClient, OnRelayToClient);
        HandlePacket(AgentOpcodes.RelayToSessions, OnRelayToSessions);
        HandlePacket(AgentOpcodes.RelayMultiData, OnRelayMultiData);
        HandlePacket(AgentOpcodes.RelayMultiList, OnRelayMultiList);
        HandlePacket(AgentOpcodes.XTrap, OnXTrapAnswer);
    }

    /// <summary>0x2209 {DWORD session, WORD opcode, data}: the data goes to the session with the opcode (a short packet is skipped).</summary>
    private void OnRelayToClient(Msg msg)
    {
        if (msg.UnreadSize < 6)
        {
            msg.SkipRemaining();
            return;
        }
        uint sessionId = msg.ReadUInt32();
        Msg relay = new(msg.ReadUInt16());
        relay.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        Engine.SendMsg(sessionId, relay);
        CountRelayed(relay, 1);
    }

    /// <summary>0x220A {data, n × DWORD session, WORD n, WORD opcode}: the data goes to each session (the list from its end).</summary>
    private void OnRelayToSessions(Msg msg)
    {
        bool valid = AgentProtocol.SplitSessionList(msg, out ushort opcode, out Msg? relay, out uint[] sessions);
        msg.SkipRemaining();
        if (!valid)
            return;
        for (int i = sessions.Length - 1; i >= 0; i--)
        {
            if (sessions[i] == 0)
            {
                Log.Fatal($"there is invalid session id at relay msg (multi list) : real_msg_id[0x{opcode:X}]");
                continue;
            }
            Engine.SendMsg(sessions[i], relay!);
            CountRelayed(relay!, 1);
        }
    }

    /// <summary>
    /// 0x220F {WORD opcode, WORD n, n × DWORD session}: targets for the next 0x220E of this server
    /// session; refused (logged) while targets of another opcode are collected.
    /// </summary>
    private void OnRelayMultiList(Msg msg)
    {
        ushort opcode = msg.ReadUInt16();
        if (!_multiRelays.TryGetValue(msg.SessionId, out MultiRelay? multi))
            _multiRelays.Add(msg.SessionId, multi = new MultiRelay());
        if (multi.Opcode != 0 && multi.Opcode != opcode)
        {
            Log.Fatal($"RELAY_MSG_TO_CLIENT_MULTI_LIST failed : realmsgid is different [0x{opcode:X}] - [0x{multi.Opcode:X}]");
            msg.SkipRemaining();
            return;
        }
        multi.Opcode = opcode;
        ushort count = msg.ReadUInt16();
        for (int i = 0; i < count; i++)
            multi.Targets.Add(msg.ReadUInt32());
    }

    /// <summary>
    /// 0x220E {data}: the data goes, with the collected opcode, to the collected sessions; then the
    /// collection starts again. The message itself is sent (its opcode replaced): no copy.
    /// </summary>
    private void OnRelayMultiData(Msg msg)
    {
        if (!_multiRelays.TryGetValue(msg.SessionId, out MultiRelay? multi))
        {
            Log.Fatal("RELAY_MSG_TO_CLIENT_MULTI_DATA : there is no broadcast object");
            msg.SkipRemaining();
            return;
        }
        if (multi.Opcode == 0 || multi.Targets.Count == 0)
        {
            Log.Fatal("RELAY_MSG_TO_CLIENT_MULTI_DATA : realmsgid is null or target is empty");
            msg.SkipRemaining();
            return;
        }
        msg.Opcode = multi.Opcode;
        foreach (uint target in multi.Targets)
            Engine.SendMsg(target, msg);
        CountRelayed(msg, multi.Targets.Count);
        msg.SkipRemaining();
        multi.Reset();
    }

    private void CountRelayed(Msg msg, int sessions)
    {
        Interlocked.Add(ref _relayedMessages, sessions);
        Interlocked.Add(ref _relayedBytes, (long)sessions * (ushort)(msg.PayloadSize + Msg.HeaderSize));
    }
}
