using JmxVsro.GameServer.Net;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The part of a player (CGObjPC) the world needs: the address of its client and the messages to
/// it. The character itself (its data, inventory, state) is <see cref="PlayerCharacter"/>.
/// </summary>
public abstract class PlayerObject : CharacterObject
{
    /// <summary>A player with a state block of <paramref name="nStateBytes"/> bytes.</summary>
    protected PlayerObject(int nStateBytes) : base(nStateBytes)
    {
    }

    /// <summary>
    /// The client of the player (its client context), null without a command source
    /// (CGObjChar +m_pCmdSource): such a player gets no messages of its own.
    /// </summary>
    public ClientAddress? Client { get; set; }

    /// <summary>The agent link the player's own messages go out on.</summary>
    public IAgentLink? Link { get; set; }

    /// <summary>The JID of the player's account (slot 2; the key of the world layer's users).</summary>
    public abstract uint JID { get; }

    /// <summary>CGObjChar::IsGM: the player is a game master (full layers still let it in).</summary>
    public virtual bool IsGM => false;

    /// <summary>
    /// sub_4E5940 (IsStateByte11Set): the player is in the world for its client, so the game IDs of
    /// the objects it stops seeing are sent to it (0x3017 mode 2).
    /// </summary>
    public abstract bool IsSpawnedForClient { get; }

    /// <summary>
    /// CGObjPC::vf158 (0x4E0830): a message for the client (0x2209 with the client ID and the
    /// opcode), null without a command source.
    /// </summary>
    public Msg? AllocClientMsg(ushort wOpcode) =>
        Client is { } client ? AgentMulticast.AllocForClient(wOpcode, client.ClientID) : null;

    /// <summary>CGObjPC::vf159 (0x4E0860): the message to the agent session of the client.</summary>
    public void SendClientMsg(Msg msg)
    {
        if (Client is { } client)
            Link?.Send(client.AgentSession, msg);
    }

    /// <summary>
    /// CGObjPC::SendBufferSplit (GObjRelationMgr.cpp): the data in client messages of the opcode,
    /// each filled up to the message capacity less its header and 0x20 bytes.
    /// </summary>
    public void SendSplit(ReadOnlySpan<byte> data, ushort wOpcode)
    {
        int nOffset = 0;
        while (nOffset < data.Length)
        {
            Msg? msg = AllocClientMsg(wOpcode);
            if (msg == null)
                return;
            int nRoom = msg.Capacity - msg.WritePos - 0x20;
            int nChunk = Math.Min(nRoom, data.Length - nOffset);
            msg.WriteBytes(data.Slice(nOffset, nChunk));
            SendClientMsg(msg);
            nOffset += nChunk;
        }
    }
}
