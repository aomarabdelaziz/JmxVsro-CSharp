using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>The kinds of move of <see cref="MoveInfo"/> (GOBJ_MOVE_*, GObjMoverByCmd.h).</summary>
public static class MoveType
{
    /// <summary>A direction; the flags say moving / turning.</summary>
    public const byte ByCommand = 0;
    /// <summary>A destination in a region.</summary>
    public const byte ByDestination = 1;
    /// <summary>No mover (asserted where one is needed).</summary>
    public const byte None = 0xFF;
}

/// <summary>
/// How a moving object moves (GOBJ_MOVE_INFO, GObjMoverByCmd.cpp): the kind of move, the speed
/// mode, and either the flags and angle of a move by command or the destination of a move to a
/// place. A mobile object starts with a move by command, speed mode 1 (running) and no flags.
/// </summary>
/// <remarks>The movers of <see cref="Movement"/> change it.</remarks>
public struct MoveInfo
{
    /// <summary>The kind of move (<see cref="MoveType"/>).</summary>
    public byte Type;
    /// <summary>0 walking, 1 running.</summary>
    public byte SpeedMode;
    /// <summary>The flags of a move by command.</summary>
    public byte Flags;
    /// <summary>The angle of a move by command (radians).</summary>
    public float Angle;
    /// <summary>The region of the destination.</summary>
    public ushort RegionID;
    /// <summary>The destination: DWORDs in a dungeon region (bit 15), WORDs otherwise.</summary>
    public int X, Y, Z;

    /// <summary>The state CGObjMobile's constructor sets (0x48B9F0).</summary>
    public static MoveInfo Initial => new() { Type = MoveType.ByCommand, SpeedMode = 1 };

    /// <summary>MoveInfo_PackAngle: the angle as a WORD (degrees / 360 * 65535, truncated).</summary>
    public static ushort PackAngle(float fAngle)
    {
        float fDegree = (float)(fAngle * (180.0 / Math.PI));
        return unchecked((ushort)(int)(fDegree / 360.0 * 65535.0));
    }

    /// <summary>The angle of a WORD (0 .. 65535 as 0 .. 360 degrees; WordToAngle, GOBJ_MOVE_INFO::Read).</summary>
    public static float UnpackAngle(ushort wAngle) => (float)(wAngle / 65535.0 * 360.0 * (Math.PI / 180.0));

    /// <summary>
    /// GOBJ_MOVE_INFO::Read (sub_48BC20): the mirror of <see cref="Write(Msg, bool)"/>; the WORD
    /// destination of a field region sign extended. The type <see cref="MoveType.None"/> asserts
    /// and is read as a destination.
    /// </summary>
    public void Read(Msg msg, bool bSpeedMode)
    {
        Type = msg.ReadByte();
        if (bSpeedMode)
            SpeedMode = msg.ReadByte();
        if (Type == MoveType.None)
            Util.Diagnostics.AssertFail("GOBJ_MOVE_INFO::Read: no move");
        if (Type == MoveType.ByCommand)
        {
            Flags = msg.ReadByte();
            Angle = UnpackAngle(msg.ReadUInt16());
            return;
        }
        RegionID = msg.ReadUInt16();
        if ((RegionID & 0x8000) != 0)
        {
            X = msg.ReadInt32();
            Y = msg.ReadInt32();
            Z = msg.ReadInt32();
        }
        else
        {
            X = unchecked((short)msg.ReadUInt16());
            Y = unchecked((short)msg.ReadUInt16());
            Z = unchecked((short)msg.ReadUInt16());
        }
    }

    /// <summary>
    /// GOBJ_MOVE_INFO::WriteToStream (sub_48BE00): the type and speed mode, then the flags and the
    /// packed angle of a move by command or the region and destination of a move to a place.
    /// </summary>
    public readonly void Write(ByteStream stream)
    {
        stream.WriteByte(Type).WriteByte(SpeedMode);
        if (Type == MoveType.None)
            Util.Diagnostics.AssertFail("GOBJ_MOVE_INFO::WriteToStream: no move");
        if (Type == MoveType.ByCommand)
        {
            stream.WriteByte(Flags).WriteWord(PackAngle(Angle));
            return;
        }
        stream.WriteWord(RegionID);
        if ((RegionID & 0x8000) != 0)
            stream.WriteDword(unchecked((uint)X)).WriteDword(unchecked((uint)Y)).WriteDword(unchecked((uint)Z));
        else
            stream.WriteWord(unchecked((ushort)X)).WriteWord(unchecked((ushort)Y)).WriteWord(unchecked((ushort)Z));
    }

    /// <summary>
    /// GOBJ_MOVE_INFO::Write (sub_48BAD0): as <see cref="Write(ByteStream)"/> into a message, the
    /// speed mode only with <paramref name="bSpeedMode"/>; the destination of a dungeon region as
    /// ints.
    /// </summary>
    public readonly void Write(Msg msg, bool bSpeedMode)
    {
        msg.WriteByte(Type);
        if (bSpeedMode)
            msg.WriteByte(SpeedMode);
        if (Type == MoveType.None)
            Util.Diagnostics.AssertFail("GOBJ_MOVE_INFO::Write: no move");
        if (Type == MoveType.ByCommand)
        {
            msg.WriteByte(Flags).WriteUInt16(PackAngle(Angle));
            return;
        }
        msg.WriteUInt16(RegionID);
        if ((RegionID & 0x8000) != 0)
            msg.WriteInt32(X).WriteInt32(Y).WriteInt32(Z);
        else
            msg.WriteUInt16(unchecked((ushort)X)).WriteUInt16(unchecked((ushort)Y)).WriteUInt16(unchecked((ushort)Z));
    }
}
