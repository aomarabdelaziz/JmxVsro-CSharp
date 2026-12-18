using System.Buffers.Binary;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

/// <summary>
/// The privileged client addresses (rows of _PrivilegedIP). Privileged clients see hidden shards,
/// may log in while a shard is not in service, and may log in with GM accounts.
/// </summary>
/// <remarks>
/// The ranges are kept as ranges (sorted, merged) and searched; the original put every single
/// address of every range into a set: a /16 range was 65,536 entries, a /8 range 16.7 million.
/// Loaded at start, then read by the main and certifier threads only.
/// </remarks>
public sealed class PrivilegedIPManager
{
    // _PrivilegedIP. The original has a second set with its own row trigger that no query uses;
    // it is not ported.
    public static readonly PrivilegedIPManager Instance = new();

    // Host byte order, sorted by First, not overlapping.
    private readonly List<(uint First, uint Last)> _ranges = [];

    /// <summary>The number of privileged addresses.</summary>
    public long Count => _ranges.Sum(r => (long)r.Last - r.First + 1);

    /// <summary>The number of (merged) ranges.</summary>
    public int RangeCount => _ranges.Count;

    /// <summary>
    /// Adds the range {first, last} (both in network order) and logs "previleged ip : a.b.c.d - a.b.c.d".
    /// </summary>
    public void AddRange(uint firstNetworkOrder, uint lastNetworkOrder)
    {
        uint first = BinaryPrimitives.ReverseEndianness(firstNetworkOrder);
        uint last = BinaryPrimitives.ReverseEndianness(lastNetworkOrder);
        if (first <= last)
            Merge(first, last);
        Log.Notify($"previleged ip : {first >> 24}.{(byte)(first >> 16)}.{(byte)(first >> 8)}.{(byte)first} - " +
                   $"{last >> 24}.{(byte)(last >> 16)}.{(byte)(last >> 8)}.{(byte)last}");
    }

    /// <summary>The address (network order) is in a range.</summary>
    public bool Contains(uint ipNetworkOrder)
    {
        uint ip = BinaryPrimitives.ReverseEndianness(ipNetworkOrder);
        int low = 0;
        int high = _ranges.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            (uint first, uint last) = _ranges[middle];
            if (ip < first)
                high = middle - 1;
            else if (ip > last)
                low = middle + 1;
            else
                return true;
        }
        return false;
    }

    public void Clear() => _ranges.Clear();

    public static bool IsPrivilegedIP(uint ipNetworkOrder) => Instance.Contains(ipNetworkOrder);

    // Inserts the range and joins it with the ranges it overlaps or touches.
    private void Merge(uint first, uint last)
    {
        List<(uint First, uint Last)> merged = new(_ranges.Count + 1);
        bool placed = false;
        foreach ((uint f, uint l) in _ranges)
        {
            if ((ulong)l + 1 < first)
            {
                merged.Add((f, l));
            }
            else if ((ulong)last + 1 < f)
            {
                if (!placed)
                {
                    merged.Add((first, last));
                    placed = true;
                }
                merged.Add((f, l));
            }
            else
            {
                first = Math.Min(first, f);
                last = Math.Max(last, l);
            }
        }
        if (!placed)
            merged.Add((first, last));
        _ranges.Clear();
        _ranges.AddRange(merged);
    }
}
