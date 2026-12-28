namespace JmxVsro.GameServer.Items.Drops;

/// <summary>
/// ITEM_OPTION_BLOCK (0x78 bytes, ServerCommon\RefDataDrop.h): the given options of an item that is
/// made (the values of a gacha capsule that becomes its ticket again, CGObjPC::Sub4ED910). The
/// mask <see cref="Flags"/> says which fields are set: <see cref="FlagVariance"/> the variance,
/// <see cref="FlagMagicOptions"/> the magic parameters, <see cref="FlagOptLevel"/> the plus,
/// <see cref="FlagData"/> the data (the durability).
/// </summary>
public sealed class ItemOptionBlock
{
    /// <summary>ITEM_MUTATION_VARIANCE: <see cref="Variance"/> is set.</summary>
    public const uint FlagVariance = 0x01;
    /// <summary>ITEM_MUTATION_MAGIC_OPT: <see cref="MagParams"/> / <see cref="MagParamNum"/> are set.</summary>
    public const uint FlagMagicOptions = 0x02;
    /// <summary>ITEM_MUTATION_OPT_LEVEL: <see cref="OptLevel"/> is set.</summary>
    public const uint FlagOptLevel = 0x04;
    /// <summary>ITEM_MUTATION_DATA: <see cref="Data"/> is set.</summary>
    public const uint FlagData = 0x08;
    /// <summary>The number of magic parameters (anMagParam[12]).</summary>
    public const int MagParamCapacity = 12;

    /// <summary>+00 dwFlags: the set fields.</summary>
    public uint Flags { get; set; }
    /// <summary>+04 byOptLevel.</summary>
    public byte OptLevel { get; set; }
    /// <summary>+08 nVariance.</summary>
    public long Variance { get; set; }
    /// <summary>+10 dwData.</summary>
    public uint Data { get; set; }
    /// <summary>+14 byMagParamNum.</summary>
    public byte MagParamNum { get; set; }
    /// <summary>+18 anMagParam: the level ID in the low, the value in the high DWORD.</summary>
    public long[] MagParams { get; } = new long[MagParamCapacity];

    /// <summary>ITEM_OPTION_BLOCK::Reset (sub_4F8E90): every field 0.</summary>
    public void Reset()
    {
        Flags = 0;
        OptLevel = 0;
        Variance = 0;
        Data = 0;
        MagParamNum = 0;
        Array.Clear(MagParams);
    }
}
