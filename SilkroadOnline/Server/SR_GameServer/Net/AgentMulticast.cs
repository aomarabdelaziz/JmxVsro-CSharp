using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Net;

/// <summary>
/// The address of a player's client (the part of the client context CAgentMsg reads): the session
/// of the client's agent server (+0x0C, below 0x800) and the client on that agent (+0x10).
/// </summary>
public readonly record struct ClientAddress(uint AgentSession, uint ClientID);

/// <summary>The sessions the agent messages go out on (g_pBSNet->SendMsg); tests record them instead.</summary>
public interface IAgentLink
{
    /// <summary>Sends the message on the session of an agent server.</summary>
    void Send(uint dwAgentSession, Msg msg);
}

/// <summary>The agent link of the running server: the sessions of the net engine.</summary>
public sealed class NetEngineAgentLink : IAgentLink
{
    /// <inheritdoc/>
    public void Send(uint dwAgentSession, Msg msg) => NetEngine.Current?.SendMsg(dwAgentSession, msg);
}

/// <summary>
/// CAgentMsg (AgentMsg.cpp): one packet for many clients, sent once per agent server with the list
/// of its clients. <see cref="Reset"/>, <see cref="AddTarget"/> for every client, then
/// <see cref="Send"/>. One instance serves the game loop (the original's statics), so the client
/// lists are allocated once and reused.
/// </summary>
public sealed class AgentMulticast(IAgentLink link)
{
    /// <summary>The agent sessions are below this (MAX_AGENT_SESSION).</summary>
    public const int MaxAgentSession = 0x800;
    /// <summary>0x220A: payload, DWORD client[n], WORD n, WORD opcode.</summary>
    public const ushort MsgMultiClient = 0x220A;
    /// <summary>0x220E: the payload for the clients of the 0x220F lists before it.</summary>
    public const ushort MsgClientList = 0x220E;
    /// <summary>0x220F: WORD opcode, WORD n, DWORD client[n] (n up to 1019).</summary>
    public const ushort MsgClientListAdd = 0x220F;
    /// <summary>The clients of one 0x220F list.</summary>
    public const int MaxListChunk = 1019;
    /// <summary>A 0x220A message stays below this size; bigger ones go as lists.</summary>
    public const int MaxMultiSize = 4076;
    /// <summary>0x2209: DWORD client, WORD opcode, then the payload (one client).</summary>
    public const ushort MsgSingleClient = 0x2209;

    private readonly uint[] _usedSessions = new uint[MaxAgentSession];
    private readonly List<uint>?[] _clients = new List<uint>?[MaxAgentSession];
    private int _usedCount;

    /// <summary>The link the messages go out on.</summary>
    public IAgentLink Link { get; } = link;

    /// <summary>sub_405420: no targets.</summary>
    public void Reset() => _usedCount = 0;

    /// <summary>
    /// sub_405430: the client joins the list of its agent server (a session of 0x800 or more is
    /// asserted and dropped; session 0 is asserted and kept, as in the original).
    /// </summary>
    public void AddTarget(ClientAddress client)
    {
        uint dwSession = client.AgentSession;
        if (dwSession >= MaxAgentSession)
        {
            Diagnostics.AssertFail("CAgentMsg::AddTargetClient: session " + dwSession);
            return;
        }
        List<uint> list = _clients[dwSession] ??= new List<uint>(16);
        if (list.Count == 0)
        {
            if (dwSession == 0)
                Diagnostics.AssertFail("CAgentMsg::AddTargetClient: session 0");
            _usedSessions[_usedCount++] = dwSession;
        }
        list.Add(client.ClientID);
    }

    /// <summary>
    /// sub_4054D0: the unread payload of the message to every agent server with targets: one
    /// 0x220A when the payload and the client IDs stay below <see cref="MaxMultiSize"/>, else
    /// 0x220F lists then one 0x220E. The lists are emptied. The message itself is not consumed.
    /// </summary>
    public void Send(Msg msg)
    {
        if (_usedCount == 0)
            return;
        ushort wOpcode = msg.Opcode;
        ReadOnlySpan<byte> payload = msg.UnreadSpan;
        for (int i = 0; i < _usedCount; ++i)
        {
            uint dwSession = _usedSessions[i];
            _usedSessions[i] = 0;
            List<uint>? list = _clients[dwSession];
            if (list == null || list.Count == 0)
            {
                Diagnostics.AssertFail("CAgentMsg::Send: empty list");
                continue;
            }
            int nCount = list.Count;
            if (msg.PayloadSize + 4 * nCount < MaxMultiSize)
            {
                Msg multi = new(MsgMultiClient);
                multi.WriteBytes(payload);
                foreach (uint dwClient in list)
                    multi.WriteUInt32(dwClient);
                multi.WriteUInt16(unchecked((ushort)nCount));
                multi.WriteUInt16(wOpcode);
                Link.Send(dwSession, multi);
            }
            else
            {
                for (int nFirst = 0; nFirst < nCount; nFirst += MaxListChunk)
                {
                    int nChunk = Math.Min(MaxListChunk, nCount - nFirst);
                    Msg add = new(MsgClientListAdd);
                    add.WriteUInt16(wOpcode);
                    add.WriteUInt16((ushort)nChunk);
                    for (int k = 0; k < nChunk; ++k)
                        add.WriteUInt32(list[nFirst + k]);
                    Link.Send(dwSession, add);
                }
                Msg body = new(MsgClientList);
                body.WriteBytes(payload);
                Link.Send(dwSession, body);
            }
            list.Clear();
        }
        _usedCount = 0;
    }

    /// <summary>
    /// sub_937800 (CAgentMsg::AllocForClient): a message for one client, 0x2209 with the client ID
    /// and the opcode in front of the payload the caller writes.
    /// </summary>
    public static Msg AllocForClient(ushort wOpcode, uint dwClientID)
    {
        Msg msg = new(MsgSingleClient);
        msg.WriteUInt32(dwClientID);
        msg.WriteUInt16(wOpcode);
        return msg;
    }
}
