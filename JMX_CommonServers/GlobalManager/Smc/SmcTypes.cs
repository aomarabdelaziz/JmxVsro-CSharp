using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

/// <summary>A logged-in service manager console (SMC) and its account.</summary>
public sealed class SmcConsole
{
    public required uint SessionId { get; init; }
    public required uint AccountId { get; init; }      // nID of _CertifyUser
    public required string Account { get; init; }
    public required string Password { get; init; }
    public required byte Security { get; init; }       // the byte after nID in the certification row
}

/// <summary>The kinds of lines of the SMC audit log (_SMCLog).</summary>
public enum SmcLogType : byte
{
    UserText = 1,
    LoginLogout = 9,
    Article = 11,
    Administration = 12,
    ServerControl = 13,
    Ban = 14,
    UserQuery = 15,
    LogQuery = 23,
    AccountQuery = 24,
    Query = 0xFF,
}

/// <summary>
/// Who asked for a relayed request and about what; the answer (or the relay failure) is sent to
/// that SMC. <see cref="Value"/> depends on the request: the tick of a ping, the operation of a
/// service mode change, the JID of a ban, or the opcode of a passed-on request.
/// </summary>
public sealed record RelayContext(uint SmcSession, ushort BodyId, uint Value = 0);

/// <summary>
/// The relay contexts in flight. The relay's DWORD context is a handle into this table
/// (0xC0000000 and up, so it cannot be mistaken for the raw contexts of 0x6308 (a body ID) and
/// 0x6310 (an SMC session)). The original passed a pointer to a pooled structure.
/// </summary>
public sealed class RelayContextTable
{
    private const uint HandleBase = 0xC0000000;

    private readonly Dictionary<uint, RelayContext> _contexts = [];
    private uint _next;

    public int Count => _contexts.Count;

    public uint Add(RelayContext context)
    {
        do
        {
            _next = (_next + 1) & ~HandleBase;
        } while (_contexts.ContainsKey(HandleBase | _next));
        uint handle = HandleBase | _next;
        _contexts[handle] = context;
        return handle;
    }

    /// <summary>Takes the context of the handle out of the table; null for any other value.</summary>
    public RelayContext? Take(uint handle) =>
        (handle & HandleBase) == HandleBase && _contexts.Remove(handle, out RelayContext? context) ? context : null;

    public void Remove(uint handle) => _contexts.Remove(handle);
}

/// <summary>Where an uploaded patch is.</summary>
public enum PatchStep
{
    None,
    /// <summary>The files come from the SMC.</summary>
    Receiving,
    /// <summary>The DownloadServers fetch the files.</summary>
    Delivering,
}

/// <summary>A DownloadServer that gets an uploaded patch.</summary>
public sealed class PatchTarget(ServerBody body, uint sessionId, ushort filesLeft)
{
    public ServerBody Body { get; } = body;
    public uint SessionId { get; } = sessionId;
    /// <summary>Files it has not confirmed yet.</summary>
    public ushort FilesLeft { get; set; } = filesLeft;
    /// <summary>0x6305 was sent.</summary>
    public bool Sent { get; set; }
}

/// <summary>The patch work for the module window.</summary>
public sealed record PatchStatus(
    PatchStep Step, string? Uploader, byte ModuleId, ushort FilesLeft, ushort FileCount, int Targets, int TargetsSent,
    bool Preparing, byte PreparingModule, int BodiesToAnswer);

/// <summary>
/// An SMC account as sent with 0x7401 / 0x7403 (SM_USER_RECORD, 0x206 bytes). The password and the
/// fields <see cref="A"/> and <see cref="B"/> are not terminated in the message.
/// </summary>
public sealed class SmcAccountRecord
{
    public const int Size = 0x206;

    public byte[] Raw { get; } = new byte[Size];

    public uint Id => BinaryPrimitives.ReadUInt32LittleEndian(Raw);
    public string Account => Field(0x04, 128);
    public string Password => Field(0x84, 32);
    public string Name => Field(0xA4, 16);
    public string A => Field(0xB4, 32);
    public string B => Field(0xD4, 32);
    public string C => Field(0xF4, 128);
    public string D => Field(0x174, 128);
    public byte Flag1 => Raw[0x1F4];
    public byte Flag2 => Raw[0x1F5];
    public string E => Field(0x1F6, 16);

    private string Field(int offset, int length) => Ansi.GetFixedString(Raw.AsSpan(offset, length));

    public static SmcAccountRecord Read(Msg msg)
    {
        SmcAccountRecord record = new();
        msg.ReadBytes(record.Raw);
        return record;
    }
}
