using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// PC_TRANSFORM (GObjPC.h, CGObjPC +0x21A0): the look a player takes from an 'msch' buff: the
/// reference object, the fixed speeds of a reference look, and the scale and items of a player
/// look. Also GOBJNPC_INFO333, the look one character gives another (slot 333).
/// </summary>
public sealed class PcTransform
{
    // The inventory slots 0 .. 8 of a player look.
    public const int ItemCount = 9;

    private readonly uint[] _items = new uint[ItemCount];

    /// <summary>+00 pRefObj: the look; null without one.</summary>
    public RefObjCommon? RefObj { get; set; }
    /// <summary>+04 bFixedSpeed: 1 a reference look with its own speeds, 2 a player's look.</summary>
    public byte FixedSpeed { get; set; }
    /// <summary>+05: the scale of a player look.</summary>
    public byte Scale { get; set; }
    /// <summary>+08: the fixed walk speed.</summary>
    public float WalkSpeed { get; set; }
    /// <summary>+0C: the fixed run speed.</summary>
    public float RunSpeed { get; set; }
    /// <summary>+10 adwItem[9]: the RefObjIDs of a player look's inventory slots 0 .. 8 (0: none).</summary>
    public uint[] Items => _items;

    /// <summary>PCTransform_Clear: every field back to 0.</summary>
    public void Clear()
    {
        WalkSpeed = 0f;
        RefObj = null;
        RunSpeed = 0f;
        FixedSpeed = 0;
        Scale = 0;
        Array.Clear(_items);
    }

    /// <summary>
    /// PC_TRANSFORM::Write: the RefObjID; a player look (TypeID 1-1-1) adds the scale, the item
    /// count, then the RefObjIDs of the slots that have an item.
    /// </summary>
    public void Write(Msg msg)
    {
        RefObjCommon refObj = RefObj!;
        msg.WriteUInt32(unchecked((uint)refObj.ID));
        if (!IsPlayerLook(refObj))
            return;
        msg.WriteByte(Scale);
        msg.WriteByte(ItemsSet());
        foreach (uint dwItem in _items)
        {
            if (dwItem != 0)
                msg.WriteUInt32(dwItem);
        }
    }

    /// <summary>PC_TRANSFORM::Write into the spawn data of CGObjPC::WriteToStream (mode 2).</summary>
    public void Write(ByteStream stream)
    {
        RefObjCommon refObj = RefObj!;
        stream.WriteDword(unchecked((uint)refObj.ID));
        if (!IsPlayerLook(refObj))
            return;
        stream.WriteByte(Scale);
        stream.WriteByte(ItemsSet());
        foreach (uint dwItem in _items)
        {
            if (dwItem != 0)
                stream.WriteDword(dwItem);
        }
    }

    // TypeID 1-1-1 (bionic, character, player).
    private static bool IsPlayerLook(RefObjCommon refObj)
    {
        ushort wTypeID = refObj.TypeID;
        return (wTypeID & 2) != 0 && (wTypeID & 0x1C) == 4 && (wTypeID & 0x60) == 0x20;
    }

    private byte ItemsSet()
    {
        byte byCount = 0;
        foreach (uint dwItem in _items)
        {
            if (dwItem != 0)
                ++byCount;
        }
        return byCount;
    }
}
