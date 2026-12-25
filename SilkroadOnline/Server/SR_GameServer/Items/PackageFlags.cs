using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The flags of the package items the shard manager sets (CManager_D6A9B0, GPackageItem.cpp): a
/// value per key, set by 0x34BA. Every player gets the keys with a value in its character data.
/// </summary>
/// <remarks>
/// The handler of 0x34BA (which broadcasts the change to every world) comes with the package items
/// of Phase 4; <see cref="Set"/> keeps the value and says whether it changed.
/// </remarks>
public sealed class PackageFlags
{
    private readonly SortedDictionary<uint, uint> _values = [];

    /// <summary>The value of each key.</summary>
    public IReadOnlyDictionary<uint, uint> Values => _values;

    /// <summary>The value part of CManager_D6A9B0::OnMsg34BA (sub_614900): true when the value is new or changed.</summary>
    public bool Set(uint dwKey, byte byValue)
    {
        if (_values.TryGetValue(dwKey, out uint dwOld) && dwOld == byValue)
            return false;
        _values[dwKey] = byValue;
        return true;
    }

    /// <summary>
    /// CManager_D6A9B0::WriteToPCDataStream (sub_6149E0): the count of the keys with a value (more
    /// than 255 asserts), then those keys in order.
    /// </summary>
    public void Write(ByteStream stream)
    {
        int nCount = 0;
        foreach (uint dwValue in _values.Values)
        {
            if (dwValue != 0)
                ++nCount;
        }
        if (nCount > 0xFF)
            Util.Diagnostics.AssertFail("CManager_D6A9B0::WriteToPCDataStream: too many");
        stream.WriteByte(unchecked((byte)nCount));
        foreach ((uint dwKey, uint dwValue) in _values)
        {
            if (dwValue != 0)
                stream.WriteDword(dwKey);
        }
    }
}
