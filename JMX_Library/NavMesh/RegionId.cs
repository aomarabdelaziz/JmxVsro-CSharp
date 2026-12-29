using System.Numerics;
using System.Runtime.CompilerServices;

namespace JmxVsro.NavMesh;

/// <summary>
/// A region of the world map (C++ <c>RegionID</c>, 2 bytes). The low byte is the X index and the
/// high byte the Z index of a 1920 x 1920 field region; bit 15 marks a dungeon region, whose
/// positions are not split into region cells.
/// </summary>
/// <remarks>
/// The arithmetic is the region code of SR_GameServer (0x430900 .. 0x430E10). It is a value type
/// with the same 16 bits as the wire format, so it converts to and from <see cref="ushort"/>
/// without cost.
/// </remarks>
public readonly record struct RegionId(ushort Value)
{
    /// <summary>The edge of a field region in world units (1920.0, 0xB45AD0).</summary>
    public const float Size = 1920f;

    /// <summary>The offset reported between a field and a dungeon region (1e38, 0xB45C44).</summary>
    public const float FarDistance = 9.9999997e37f;

    /// <summary>No region (0xFFFF), as the C++ uses for "no position".</summary>
    public static readonly RegionId None = new(0xFFFF);

    /// <summary>A field region from its X and Z index.</summary>
    public static RegionId Field(byte x, byte z) => new((ushort)(x | (z << 8)));

    /// <summary>The X index (low byte).</summary>
    public byte X => (byte)Value;

    /// <summary>The Z index (high byte; includes bit 15 for a dungeon).</summary>
    public byte Z => (byte)(Value >> 8);

    /// <summary>Bit 15: a dungeon region.</summary>
    public bool IsDungeon => (Value & 0x8000) != 0;

    public static implicit operator ushort(RegionId id) => id.Value;
    public static explicit operator RegionId(ushort value) => new(value);

    public override string ToString() => IsDungeon ? $"D{Value & 0x7FFF}" : $"{X}x{Z}";

    /// <summary>
    /// The neighbour index 0 .. 7 of a step of -1 .. 1 on each axis (row by row from -1 / -1, the
    /// centre left out), 8 for no step (<c>RegionID::GetNeighborIndex</c>, 0x430900).
    /// </summary>
    public static int GetNeighborIndex(int dx, int dz)
    {
        if ((uint)(dx + 1) > 2 || (uint)(dz + 1) > 2)
            throw new ArgumentOutOfRangeException(nameof(dx), "a neighbour step is -1 .. 1");
        if (dx == 0 && dz == 0)
            return 8;
        int index = (dz + 1) * 3 + (dx + 1);
        return index > 4 ? index - 1 : index;
    }

    /// <summary>
    /// The X / Z offset from <paramref name="from"/> in <paramref name="fromRegion"/> to
    /// <paramref name="to"/> in <paramref name="toRegion"/> (Y is 0); <see cref="FarDistance"/> on
    /// every axis when only one of them is a dungeon (<c>RegionID::GetOffsetXZ</c>, 0x430AD0).
    /// </summary>
    public static Vector3 OffsetXZ(Vector3 from, RegionId fromRegion, Vector3 to, RegionId toRegion)
    {
        Vector3 offset = Offset(from, fromRegion, to, toRegion);
        if (offset.Y != FarDistance)
            offset.Y = 0f;
        return offset;
    }

    /// <summary>
    /// The offset from <paramref name="from"/> in <paramref name="fromRegion"/> to
    /// <paramref name="to"/> in <paramref name="toRegion"/>; <see cref="FarDistance"/> on every
    /// axis when only one of them is a dungeon (<c>RegionID::GetOffset</c>, 0x430BA0).
    /// </summary>
    public static Vector3 Offset(Vector3 from, RegionId fromRegion, Vector3 to, RegionId toRegion)
    {
        if (fromRegion.IsDungeon != toRegion.IsDungeon)
            return new Vector3(FarDistance);
        if (fromRegion.IsDungeon)
            return to - from;
        int dx = toRegion.X - fromRegion.X;
        int dz = toRegion.Z - fromRegion.Z;
        return new Vector3(
            (float)(dx * (double)Size + to.X - from.X),
            to.Y - from.Y,
            (float)(dz * (double)Size + to.Z - from.Z));
    }

    /// <summary>
    /// <see cref="Offset"/> for two regions of the same kind; a field / dungeon mix is a caller
    /// bug (the original asserts and leaves the output as it is; <c>RegionID::GetOffsetChecked</c>,
    /// 0x430D40). Returns false for the mix.
    /// </summary>
    public static bool TryOffset(Vector3 from, RegionId fromRegion, Vector3 to, RegionId toRegion, out Vector3 offset)
    {
        if (fromRegion.IsDungeon != toRegion.IsDungeon)
        {
            offset = default;
            return false;
        }
        offset = Offset(from, fromRegion, to, toRegion);
        return true;
    }

    /// <summary>
    /// The X / Z index difference of two field regions; <see cref="FarDistance"/> on both when
    /// either is a dungeon (<c>RegionID::GetIndexOffset</c>, 0x430C70).
    /// </summary>
    public static (float X, float Z) IndexOffset(RegionId from, RegionId to)
    {
        if (from.IsDungeon || to.IsDungeon)
            return (FarDistance, FarDistance);
        return (to.X - from.X, to.Z - from.Z);
    }

    /// <summary>
    /// True for two dungeon regions and for two field regions at most one index apart on both
    /// axes; false when only one is a dungeon (<c>RegionID::IsNear</c>, 0x430CE0).
    /// </summary>
    public static bool IsNear(RegionId a, RegionId b)
    {
        if (a.IsDungeon != b.IsDungeon)
            return false;
        if (a.IsDungeon)
            return true;
        return Math.Abs(b.X - a.X) <= 1 && Math.Abs(b.Z - a.Z) <= 1;
    }

    /// <summary>
    /// Moves a field position that left its region back into 0 .. 1920 on X and Z, stepping the
    /// region indexes (<c>RegionID::Normalize</c>, 0x430E10). Dungeon positions are not changed.
    /// The indexes wrap at a byte, as in the original.
    /// </summary>
    public static void Normalize(ref Vector3 position, ref RegionId region)
    {
        if (region.IsDungeon)
            return;
        byte x = region.X, z = region.Z;
        while (position.X < 0f) { x--; position.X = (float)(position.X + (double)Size); }
        while (position.Z < 0f) { z--; position.Z = (float)(position.Z + (double)Size); }
        while (position.X >= Size) { x++; position.X = (float)(position.X - (double)Size); }
        while (position.Z >= Size) { z++; position.Z = (float)(position.Z - (double)Size); }
        region = Field(x, z);
    }

    /// <summary>
    /// One step of the region per axis when X or Z left 0 .. 1920 (<c>NavPlace::StepRegion</c>,
    /// 0x99FFB0). True when it stepped.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool StepOnce(ref Vector3 position, ref RegionId region)
    {
        byte x = region.X, z = region.Z;
        bool stepped = false;
        if (position.X < 0f) { x--; position.X += Size; stepped = true; }
        else if (position.X >= Size) { x++; position.X -= Size; stepped = true; }
        if (position.Z < 0f) { z--; position.Z += Size; stepped = true; }
        else if (position.Z >= Size) { z++; position.Z -= Size; stepped = true; }
        if (stepped)
            region = Field(x, z);
        return stepped;
    }
}
