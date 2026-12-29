using System.Buffers.Binary;
using System.Text;
using JmxVsro.BSNet;

namespace JmxVsro.AgentServer.Protocol;

/// <summary>Opcodes the AgentServer handles or sends.</summary>
public static class AgentOpcodes
{
    // Client
    public const ushort LoginReq = 0x6103;          // DWORD token, account, password, BYTE content, 6 bytes MAC
    public const ushort LoginAck = 0xA103;          // {1} or {2, error}
    public const ushort BillingNotice = 0x6902;     // to the client: BYTE, BYTE, DWORD
    public const ushort XTrap = 0x2113;             // challenge (to the client) and answer (from it)

    // GatewayServer (relayed)
    public const ushort TokenReq = 0x6203;
    public const ushort TokenAck = 0xA203;          // {1, DWORD token, WORD body} or {2}

    // GlobalManager
    public const ushort UserLoginReq = 0x6201;      // relayed, context = the client session
    public const ushort UserLoginAck = 0xA201;
    public const ushort UserLogout = 0x6202;        // massive: WORD n, n × DWORD JID
    public const ushort UserLogoutAck = 0xA202;     // massive: WORD
    public const ushort KickUsers = 0x2206;         // WORD n, n × DWORD session
    public const ushort MoveUserReq = 0x6207;       // relayed: DWORD session, DWORD JID, WORD body
    public const ushort MoveUserAck = 0xA207;
    public const ushort BanUserReq = 0x620D;        // relayed: DWORD JID
    public const ushort BanUserAck = 0xA20D;
    public const ushort BillingNoticeReq = 0x6902;  // relayed: DWORD JID, BYTE, BYTE, DWORD
    public const ushort BillingNoticeAck = 0xA902;
    public const ushort BillingBanReq = 0x6905;     // relayed: DWORD JID
    public const ushort BillingBanAck = 0xA905;

    // Game server
    public const ushort ShardLoginReq = 0x6204;     // relayed to the user's home body
    public const ushort ShardLoginAck = 0xA204;
    public const ushort ShardLogout = 0x6205;       // DWORD JID, relayed
    public const ushort ShardLogoutAck = 0xA205;
    public const ushort MoveTargetReq = 0x6208;     // relayed to the new body
    public const ushort MoveTargetAck = 0xA208;
    public const ushort RelayToClient = 0x2209;     // DWORD session, WORD opcode, data
    public const ushort RelayToSessions = 0x220A;   // data, n × DWORD session, WORD n, WORD opcode
    public const ushort RelayMultiData = 0x220E;    // data for the list of 0x220F
    public const ushort RelayMultiList = 0x220F;    // WORD opcode, WORD n, n × DWORD session
}

/// <summary>Why a client login is refused (0xA103 {2, error}).</summary>
public enum LoginError : byte
{
    TokenMismatch = 1,
    AlreadyUser = 2,
    Unavailable = 3,        // not in service, unknown token, no peer address, no route
    ShardRefused = 4,
    AccountBlocked = 5,
    BillingRefused = 6,
}

/// <summary>The rules and answers of the AgentServer's protocol (no state).</summary>
public static class AgentProtocol
{
    /// <summary>The opcodes a client may send before it is a user (for 0x600D the inner opcode counts).</summary>
    public static bool IsLoginOpcode(ushort opcode) =>
        opcode is 0x2001 or 0x2002 or 0x2110 or 0x2113 or 0x6103 or 0x6110 or 0x6314 or 0x6316;

    /// <summary>
    /// The packet must come over a server cord: without bit 0x1000 and not a login packet, or
    /// with 0x8800. While in service anything else from a client session closes it.
    /// </summary>
    public static bool NeedsServerCord(ushort opcode, bool loginPacket) =>
        (opcode & 0x1000) == 0 && !loginPacket || (opcode & 0x8800) != 0;

    /// <summary>
    /// Not in the original (fix of the C++ OpenVSRO): a client session without a user may send only the
    /// login packets; the local session events 0x1001 .. 0x1006 pass too.
    /// </summary>
    public static bool NeedsUser(ushort opcode, bool loginPacket) =>
        !loginPacket && opcode is < SessionEvent.Connected or > SessionEvent.FileFailed;

    /// <summary>
    /// What the character selection of the client asks the shard manager: 0x7001 enters the game,
    /// 0x7007 is the lobby (list, create, delete, check a name, restore), 0x7450 a new name.
    /// </summary>
    public static bool IsLobbyOpcode(ushort opcode) => opcode is 0x7001 or 0x7007 or 0x7450;

    /// <summary>The client's error for the GlobalManager's (0xA201 {2, error}).</summary>
    public static LoginError FromGlobalManagerError(byte error) => error switch
    {
        6 => LoginError.BillingRefused,
        2 => LoginError.AccountBlocked,
        _ => LoginError.Unavailable,
    };

    /// <summary>The client's error for the game server's (0xA204 {2, error}).</summary>
    public static LoginError FromShardError(byte error) => error switch
    {
        2 => LoginError.AlreadyUser,
        3 => LoginError.ShardRefused,
        _ => LoginError.Unavailable,
    };

    public static Msg LoginFailure(LoginError error) => new Msg(AgentOpcodes.LoginAck, true).WriteByte(2).WriteByte((byte)error);

    /// <summary>0xA207 {DWORD JID, 2, error}: 1 no user, 2 no route, 3 same body, 4 refused, 5 other JID.</summary>
    public static Msg MoveFailure(uint jid, byte error) => new Msg(AgentOpcodes.MoveUserAck).WriteUInt32(jid).WriteByte(2).WriteByte(error);

    /// <summary>
    /// The parts of a 0x220A payload {data, n × DWORD session, WORD n, WORD opcode}: the message to
    /// send (the data with the opcode) and the sessions. False when the payload is too short for
    /// its list (the original read outside the packet then).
    /// </summary>
    public static bool SplitSessionList(Msg msg, out ushort opcode, out Msg? relay, out uint[] sessions)
    {
        relay = null;
        sessions = [];
        opcode = 0;
        ReadOnlySpan<byte> payload = msg.PayloadSpan;
        if (payload.Length < 4)
            return false;
        opcode = BinaryPrimitives.ReadUInt16LittleEndian(payload[^2..]);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(payload[^4..]);
        int dataSize = payload.Length - 4 * count - 4;
        if (dataSize < 0)
            return false;
        sessions = new uint[count];
        for (int i = 0; i < count; i++)
            sessions[i] = BinaryPrimitives.ReadUInt32LittleEndian(payload[(dataSize + 4 * i)..]);
        relay = new Msg(opcode);
        if (msg.IsEncrypted)
            relay.SetEncryptFlag();
        relay.WriteBytes(payload[..dataSize]);
        return true;
    }
}

/// <summary>The original's Korean log texts (code page 949), decoded once.</summary>
internal static class KoreanTexts
{
    static KoreanTexts() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static string Decode(params byte[] bytes) => Encoding.GetEncoding(949).GetString(bytes);

    /// <summary>"Big trouble.."</summary>
    public static readonly string BigTrouble = Decode(0xC5, 0xAB, 0xC0, 0xCF, 0xB3, 0xB5, 0xB3, 0xD7) + "..";

    /// <summary>"[For Xtrap] SessionInit failed user : "</summary>
    public static readonly string XTrapSessionInitFailed =
        $"[For Xtrap] SessionInit {Decode(0xBD, 0xC7, 0xC6, 0xD0)} {Decode(0xC0, 0xAF, 0xC0, 0xFA)} : ";

    /// <summary>"[For Xtrap] wrong packet sent!!"</summary>
    public static readonly string XTrapWrongPacket =
        $"[For Xtrap] {Decode(0xC0, 0xDF, 0xB8, 0xF8, 0xB5, 0xC8)} {Decode(0xC6, 0xD0, 0xC5, 0xB6)} {Decode(0xC0, 0xFC, 0xBC, 0xDB)}!!";
}
