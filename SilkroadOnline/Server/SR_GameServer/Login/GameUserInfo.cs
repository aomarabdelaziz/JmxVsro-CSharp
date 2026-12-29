using System.Buffers.Binary;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Login;

/// <summary>
/// The login data of a player (GAME_USER_INFO, CmdSrcNet.h; 0x12C bytes): what the shard manager
/// sends with 0x7802 and the lobby entry and the command source of the player keep.
/// </summary>
/// <remarks>
/// The original copies the struct by value from the entry into the command source; the port shares
/// one instance (nothing changes it after the lobby filled it but the extra values, which belong to
/// the command source and are only set once the player is in the world).
/// </remarks>
public sealed class GameUserInfo
{
    /// <summary>The bytes of the tail read as one block (+1C .. +12C less the trailing DWORD).</summary>
    public const int ExtraSize = 0x110;
    /// <summary>The extra kinds the tail starts with (GAME_USER_EXTRA aExtra[2], kinds 3 and 4).</summary>
    public const byte FirstExtraKind = 3;
    /// <summary>The last extra kind.</summary>
    public const byte LastExtraKind = 4;
    private const int ExtraEntrySize = 17;   // BYTE bSet, DWORD adwValue[4]

    /// <summary>+00 the account.</summary>
    public uint JID { get; set; }
    /// <summary>+04 the character the player chose (the loader's CharID).</summary>
    public uint CharID { get; set; }
    /// <summary>+08 the body ID of the client's agent server.</summary>
    public ushort AgentServerID { get; set; }
    /// <summary>+0C the session of the cord to that agent server (set by the lobby, not read).</summary>
    public uint AgentSession { get; set; }
    /// <summary>+10 the client's session on that agent server (compared by the session switch 0x6208).</summary>
    public uint ClientID { get; set; }
    /// <summary>+14 (not used by the code ported so far).</summary>
    public byte Byte14 { get; set; }
    /// <summary>+15 the security level (looked up by CGMLevelManager).</summary>
    public byte SecLevel { get; set; }
    /// <summary>+16 (not used by the code ported so far).</summary>
    public byte Byte16 { get; set; }
    /// <summary>+18 (not used by the code ported so far).</summary>
    public uint Dword18 { get; set; }
    /// <summary>+1C the 0x110 bytes of the tail: the extra values of kinds 3 and 4 first.</summary>
    public byte[] Extra { get; } = new byte[ExtraSize];

    /// <summary>
    /// GAME_USER_INFO::Read (sub_439190): JID, CharID, agent server ID, client ID, three bytes, the
    /// 0x110 byte tail, a DWORD. The agent session is not part of the packet.
    /// </summary>
    public void Read(Msg msg)
    {
        JID = msg.ReadUInt32();
        CharID = msg.ReadUInt32();
        AgentServerID = msg.ReadUInt16();
        ClientID = msg.ReadUInt32();
        Byte14 = msg.ReadByte();
        SecLevel = msg.ReadByte();
        Byte16 = msg.ReadByte();
        msg.ReadBytes(Extra);
        Dword18 = msg.ReadUInt32();
    }

    /// <summary>The packet form of <see cref="Read"/> (tests, and the GUI's dumps).</summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(JID).WriteUInt32(CharID).WriteUInt16(AgentServerID).WriteUInt32(ClientID)
           .WriteByte(Byte14).WriteByte(SecLevel).WriteByte(Byte16);
        msg.WriteBytes(Extra);
        msg.WriteUInt32(Dword18);
    }

    /// <summary>
    /// CCmdSrcNet::GetExtra (sub_40B870): the four values of kind 3 or 4, false when they are not
    /// set. A kind outside 3 .. 4 is refused (the original asserts only above 4).
    /// </summary>
    public bool TryGetExtra(byte byKind, Span<uint> values)
    {
        if (!TryGetExtraEntry(byKind, out Span<byte> entry) || entry[0] == 0)
            return false;
        for (int i = 0; i < 4; ++i)
            values[i] = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(1 + i * 4));
        return true;
    }

    /// <summary>CCmdSrcNet::SetExtra (sub_40B7F0): the four values of kind 3 or 4, marked set.</summary>
    public void SetExtra(byte byKind, ReadOnlySpan<uint> values)
    {
        if (!TryGetExtraEntry(byKind, out Span<byte> entry))
            return;
        for (int i = 0; i < 4; ++i)
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(1 + i * 4), values[i]);
        entry[0] = 1;
    }

    /// <summary>CCmdSrcNet::ClearExtra (sub_40B840): kind 3 or 4 is no longer set.</summary>
    public void ClearExtra(byte byKind)
    {
        if (TryGetExtraEntry(byKind, out Span<byte> entry))
            entry[0] = 0;
    }

    private bool TryGetExtraEntry(byte byKind, out Span<byte> entry)
    {
        if (byKind is < FirstExtraKind or > LastExtraKind)
        {
            Diagnostics.AssertFail("GAME_USER_INFO extra kind " + byKind);
            entry = default;
            return false;
        }
        entry = Extra.AsSpan((byKind - FirstExtraKind) * ExtraEntrySize, ExtraEntrySize);
        return true;
    }
}
