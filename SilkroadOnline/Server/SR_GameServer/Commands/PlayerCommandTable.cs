using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>The handler of a client packet of a player.</summary>
public delegate void PlayerCommandHandler(Game game, PlayerCharacter player, Msg msg);

/// <summary>
/// The handlers of the client packets of a player, by the low 11 bits of the opcode: the player's
/// table (g_apfnPCMsgHandler, 0xCD3D08; PC_MSG_TABLE_INIT, GObjPC_MsgHandler.cpp) in front of the
/// character's table (g_apfnCharMsgHandler; CHAR_MSG_TABLE_INIT, GObjChar_2.cpp).
/// </summary>
/// <remarks>
/// An opcode with bit 0x800, or without a handler in either table, is unhandled: the caller cuts
/// the player off (CGObjChar::OnUnhandledMsg). Every opcode of the original tables is registered;
/// those whose handlers later phases port go to <see cref="Pending"/>, which skips the packet and
/// notes the opcode once (a port-only log line), so a client that uses such a feature is not cut
/// off. Opcodes that share the low 11 bits share the slot, as in the original.
/// </remarks>
public sealed class PlayerCommandTable
{
    /// <summary>The slots of a table (0x800).</summary>
    public const int SlotCount = 0x800;

    private readonly PlayerCommandHandler?[] _player = new PlayerCommandHandler?[SlotCount];
    private readonly PlayerCommandHandler?[] _character = new PlayerCommandHandler?[SlotCount];
    private readonly HashSet<ushort> _pendingSeen = [];

    /// <summary>The slot of an opcode.</summary>
    public static int SlotOf(ushort wOpcode) => wOpcode & 0x7FF;

    /// <summary>
    /// RegisterPCMsgHandler: the player's handler of the opcode; a slot already taken asserts and
    /// is replaced.
    /// </summary>
    public void RegisterPlayer(ushort wOpcode, PlayerCommandHandler handler) => Register(_player, wOpcode, handler, "RegisterPCMsgHandler");

    /// <summary>RegisterCharMsgHandler: the character's handler of the opcode (a taken slot asserts and is replaced).</summary>
    public void RegisterCharacter(ushort wOpcode, PlayerCommandHandler handler) => Register(_character, wOpcode, handler, "RegisterCharMsgHandler");

    /// <summary>
    /// Replaces the handler of a registered opcode (a later step or phase taking over a
    /// <see cref="Pending"/> slot); the player's table first, then the character's. False when the
    /// opcode has no handler in either.
    /// </summary>
    public bool Replace(ushort wOpcode, PlayerCommandHandler handler)
    {
        int nSlot = SlotOf(wOpcode);
        if (_player[nSlot] != null)
        {
            _player[nSlot] = handler;
            return true;
        }
        if (_character[nSlot] != null)
        {
            _character[nSlot] = handler;
            return true;
        }
        return false;
    }

    /// <summary>
    /// CGObjPC::DispatchMsg (slot 376, 0x50EEE0) → CGObjPC::DefaultMsgHandler → CGObjChar::DispatchMsg
    /// (0x4B0D70): the handler of the opcode ran (true), or the opcode is unhandled (false: bit
    /// 0x800, or no handler in either table). (The suspected-user dump of the original's player
    /// dispatch comes with Phase 3.)
    /// </summary>
    public bool Dispatch(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wOpcode = msg.Opcode;
        int nSlot = SlotOf(wOpcode);
        if ((wOpcode & 0xFFF) != nSlot)
            return false;
        PlayerCommandHandler? handler = _player[nSlot] ?? _character[nSlot];
        if (handler == null)
            return false;
        handler(game, player, msg);
        return true;
    }

    /// <summary>The handler of an opcode, null without one (tests and diagnostics).</summary>
    public PlayerCommandHandler? Find(ushort wOpcode)
    {
        int nSlot = SlotOf(wOpcode);
        return _player[nSlot] ?? _character[nSlot];
    }

    /// <summary>
    /// The handler of a packet whose feature a later phase ports: the packet is skipped; the first
    /// time an opcode comes it is logged ("Not ported yet: ...", a port-only Notify line).
    /// </summary>
    public PlayerCommandHandler Pending(string feature) => (_, _, msg) =>
    {
        if (_pendingSeen.Add(msg.Opcode))
            Diagnostics.Log(LogFlags.Notify, $"Not ported yet: 0x{msg.Opcode:X4} ({feature})");
        msg.SkipRemaining();
    };

    private static void Register(PlayerCommandHandler?[] table, ushort wOpcode, PlayerCommandHandler handler, string name)
    {
        int nSlot = SlotOf(wOpcode);
        if (table[nSlot] != null)
            Diagnostics.AssertFail($"{name}: 0x{wOpcode:X4} twice");
        table[nSlot] = handler;
    }
}
