using System.Buffers.Binary;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// Address sets loaded from address ranges (rows of _PrivilegedIP). Privileged clients see hidden
// shards and may log in to shards in examination and as GM accounts.
public sealed class PrivilegedIPManager
{
    // _PrivilegedIP. The original has a second set with its own row trigger that no query uses;
    // it is not ported.
    public static readonly PrivilegedIPManager Instance = new();

    private readonly HashSet<uint> _ips = [];

    public int Count => _ips.Count;

    // IpRange_AddToSet: every address of the range {first, last} (both in network order) and the
    // log line "previleged ip : a.b.c.d - a.b.c.d". A range up to 255.255.255.255 ends there
    // (the original wrapped to 0 and never ended).
    public void AddRange(uint dwFirstNet, uint dwLastNet)
    {
        uint dwFirst = BinaryPrimitives.ReverseEndianness(dwFirstNet);
        uint dwLast = BinaryPrimitives.ReverseEndianness(dwLastNet);
        for (uint dw = dwFirst; dw <= dwLast; ++dw)
        {
            _ips.Add(BinaryPrimitives.ReverseEndianness(dw));
            if (dw == dwLast)
                break;
        }
        Log.Printf(0, $"previleged ip : {dwFirst >> 24}.{(byte)(dwFirst >> 16)}.{(byte)(dwFirst >> 8)}.{(byte)dwFirst} - " +
                      $"{dwLast >> 24}.{(byte)(dwLast >> 16)}.{(byte)(dwLast >> 8)}.{(byte)dwLast}");
    }

    // The address (network order) is in the set.
    public bool Contains(uint dwIP) => _ips.Contains(dwIP);

    public void Clear() => _ips.Clear();

    // IsPrivilegedIP
    public static bool IsPrivilegedIP(uint dwIP) => Instance.Contains(dwIP);
}
