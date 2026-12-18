using System.Runtime.InteropServices;

namespace OpenVSRO.AgentServer.Users;

/// <summary>
/// A client logged in to this AgentServer (sUser). Its packets go to <see cref="TargetBodyId"/>
/// (the shard's game server, until a move) with its JID appended.
/// </summary>
public sealed unsafe class AgentUser : IDisposable
{
    public required uint SessionId { get; init; }
    public required uint JID { get; init; }
    public string Account { get; init; } = string.Empty;
    public byte SecurityPrimary { get; init; }
    public byte SecurityContent { get; init; }
    public uint IP { get; init; }                   // network order
    public uint MacLow { get; init; }               // the 6 MAC bytes of 0x6103: DWORD low, WORD high
    public ushort MacHigh { get; init; }
    public ushort HomeBodyId { get; init; }         // the shard's manager (game server)
    public ushort TargetBodyId { get; set; }        // where the packets go (0xA208 moves it)
    public byte LoginResult { get; set; }           // second byte of a successful 0xA201

    // Traffic filter: packets since the count started.
    public uint PacketCount { get; set; }
    public long CountStartedAt { get; set; }

    /// <summary>The last XTrap challenge (or the login).</summary>
    public long XTrapChallengedAt { get; set; }

    /// <summary>The user's XTrap session buffer (unmanaged: XTrap may keep its address between calls).</summary>
    public byte* XTrapSession { get; private set; } = (byte*)NativeMemory.AllocZeroed(XTrap.XTrapModule.SessionSize);

    public void RestartTrafficCount(long now)
    {
        PacketCount = 0;
        CountStartedAt = now;
    }

    /// <summary>The 6 MAC bytes as sent.</summary>
    public void WriteMac(Span<byte> destination)
    {
        BitConverter.TryWriteBytes(destination, MacLow);
        BitConverter.TryWriteBytes(destination[4..], MacHigh);
    }

    public void Dispose()
    {
        if (XTrapSession != null)
        {
            NativeMemory.Free(XTrapSession);
            XTrapSession = null;
        }
        GC.SuppressFinalize(this);
    }

    ~AgentUser() => Dispose();
}
