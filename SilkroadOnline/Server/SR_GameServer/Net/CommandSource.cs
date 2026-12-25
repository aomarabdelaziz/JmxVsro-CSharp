using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Net;

/// <summary>
/// The command source of a player (CCmdSrcNet, CmdSrcNet.cpp; 0x154 bytes): the client packets
/// queued for the player between two game frames, and the player's login data. The lobby makes it
/// once the character is loaded; it is registered with the <see cref="CommandDispatcher"/> when
/// the player enters the world.
/// </summary>
/// <remarks>
/// The original splits it into the base CCmdSource (owner, queue) and CCmdSrcNet (login data);
/// the AI tactics are the other kind of source and come with the AI. Messages are not reference
/// counted here: a queued message is marked <see cref="Msg.Retained"/> instead, so the main loop
/// does not report it as unread.
/// </remarks>
public sealed class CommandSource
{
    private readonly Queue<Msg> _queue = new();

    /// <summary>CCmdSrcNet::Init (sub_40B680): the owner and the login data.</summary>
    public CommandSource(PlayerCharacter owner, GameUserInfo info, uint dwCreateTick)
    {
        Owner = owner;
        Info = info;
        CreateTick = dwCreateTick;
    }

    /// <summary>+04 m_pOwner: the player, null once the source is destroyed.</summary>
    public PlayerCharacter? Owner { get; private set; }
    /// <summary>+28 m_Info: the login data.</summary>
    public GameUserInfo Info { get; }
    /// <summary>+24 m_dwCreateTick.</summary>
    public uint CreateTick { get; }
    /// <summary>The longest queue (CQue m_nMaxSize); -1 has no limit, as the sources of the players.</summary>
    public int MaxQueue { get; init; } = -1;
    /// <summary>The packets queued.</summary>
    public int Count => _queue.Count;

    /// <summary>CCmdSource::PushCmd (vf01): false when the queue is full.</summary>
    public bool Push(Msg msg)
    {
        if (MaxQueue != -1 && _queue.Count >= MaxQueue)
            return false;
        _queue.Enqueue(msg);
        return true;
    }

    /// <summary>The first packet of the queue (CQue::Pop).</summary>
    public bool TryPop([MaybeNullWhen(false)] out Msg msg) => _queue.TryDequeue(out msg);

    /// <summary>
    /// CCmdSource::ProcessCmds (vf04): every queued packet goes to the owner (when there is one),
    /// then its rest is skipped.
    /// </summary>
    public void ProcessCmds()
    {
        while (_queue.TryDequeue(out Msg? msg))
        {
            Owner?.OnCmd(msg);
            msg.SkipRemaining();
        }
    }

    /// <summary>
    /// ~CCmdSrcNet (sub_40B470): the owner is dropped, what is queued is handled (without an owner:
    /// skipped) and the JID leaves the dispatcher.
    /// </summary>
    public void Destroy(CommandDispatcher dispatcher)
    {
        Owner = null;
        ProcessCmds();
        if (Info.JID != 0)
            dispatcher.Remove(Info.JID);
    }
}

/// <summary>
/// The command sources of the players by JID (CCmdDispatcher, CmdDispatcher.cpp; a member of
/// CGame). Client packets carry the JID of their player as their last DWORD.
/// </summary>
public sealed class CommandDispatcher
{
    private readonly Dictionary<uint, CommandSource> _sources = [];

    /// <summary>The sources registered.</summary>
    public int Count => _sources.Count;

    /// <summary>
    /// sub_409CD0: the trailing JID is taken off the packet, which goes to the queue of the JID's
    /// source; without a source, or when its queue is full, the packet is skipped. A packet shorter
    /// than 4 unread bytes is skipped.
    /// </summary>
    public void Dispatch(Msg msg)
    {
        if (msg.ReadPos + 4 > msg.WritePos)
        {
            msg.SkipRemaining();
            return;
        }
        uint dwJID = BinaryPrimitives.ReadUInt32LittleEndian(msg.Data.AsSpan(msg.WritePos - 4, 4));
        msg.WritePos -= 4;
        if (_sources.TryGetValue(dwJID, out CommandSource? source) && source.Push(msg))
        {
            msg.Retained = true;
            return;
        }
        msg.SkipRemaining();
    }

    /// <summary>sub_409E20: the source of the JID, null without one.</summary>
    public CommandSource? Find(uint dwJID) => _sources.GetValueOrDefault(dwJID);

    /// <summary>sub_40B360 (CCmdSrcNet::Register): false when the JID has a source already.</summary>
    public bool Add(CommandSource source) => _sources.TryAdd(source.Info.JID, source);

    /// <summary>sub_40BAF0 (CCmdSrcNet::Unregister): the source taken out, null without one.</summary>
    public CommandSource? Remove(uint dwJID) => _sources.Remove(dwJID, out CommandSource? source) ? source : null;
}
