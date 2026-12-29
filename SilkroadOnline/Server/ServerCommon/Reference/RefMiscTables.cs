using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The rows of the smaller mode-2 tables: _RefEventZone (0x14), _RefHWANLevel (0x53),
// _RefDefaultQuest (0x58), _RefOptionalTeleport (0x59), _RefGameWorldNPC (0x5C) and
// _RefAlchemyMerit (0x5F). Column names are not known where the members keep their offsets.

/// <summary>_RefEventZone (slot 0x14, RefTeleportLinkedEvent 224 bytes): a named event zone.</summary>
public sealed class RefEventZone
{
    private readonly uint[] _params = new uint[5];
    private readonly string[] _paramTexts = new string[5];

    public uint ID { get; internal set; }
    /// <summary>CodeName128, lower-cased (ASCII).</summary>
    public string CodeName128 { get; internal set; } = string.Empty;
    /// <summary>str20: the kind; "TELEPORT" names a teleport in the first text parameter.</summary>
    public string Kind { get; internal set; } = string.Empty;
    /// <summary>adwParam[5]: [4] is the ID of the teleport of a "TELEPORT" zone.</summary>
    public IReadOnlyList<uint> Params => _params;
    /// <summary>astrParam[5].</summary>
    public IReadOnlyList<string> ParamTexts => _paramTexts;

    /// <summary>
    /// RefTeleportLinkedEvent::Read (0x4932e0): Service (DWORD), ID (asserts on 0), the names, five
    /// numbers and five texts. A code name of 256 characters or more asserts and drops the row.
    /// The teleport of a "TELEPORT" zone is the first one by ID whose code name matches (case
    /// ignored); a parameter [4] already set asserts and is overwritten.
    /// </summary>
    internal int Read(ref RefRowReader row, ReferenceData data)
    {
        if (row.ReadUInt32() == 0)
            return 0;
        ID = row.ReadUInt32();
        if (ID == 0)
            ServerCommonDiagnostics.AssertFail("dwID != 0");
        CodeName128 = row.ReadString();
        Kind = row.ReadString();
        if (CodeName128.Length >= 256)
        {
            ServerCommonDiagnostics.AssertFail("event zone code name length");
            return 0;
        }
        CodeName128 = RefText.ToLowerAscii(CodeName128);
        for (int i = 0; i < 5; ++i)
            _params[i] = row.ReadUInt32();
        for (int i = 0; i < 5; ++i)
            _paramTexts[i] = row.ReadString();
        if (RefText.EqualsNoCase(Kind, "TELEPORT"))
        {
            string teleportName = _paramTexts[0];
            if (RefText.EqualsNoCase(teleportName, RefText.Unused))
                ServerCommonDiagnostics.AssertFail("event zone teleport xxx");
            uint? dwTeleport = data.FindFirstTeleportIdNoCase(teleportName);
            if (dwTeleport is uint dwID)
            {
                if (_params[4] != 0)
                    ServerCommonDiagnostics.AssertFail("event zone teleport param");
                _params[4] = dwID;
            }
        }
        return unchecked((int)ID);
    }
}

/// <summary>_RefHWANLevel (slot 0x53, RefIdBytePairs): the bonuses of one hwan level.</summary>
public sealed class RefHwanLevel
{
    private readonly List<(uint ID, byte Value)> _pairs = new(5);

    /// <summary>vecPair: the (ID, value) pairs whose ID is set, in column order (GOBJ_HWAN_BONUS).</summary>
    public IReadOnlyList<(uint ID, byte Value)> Bonuses => _pairs;

    /// <summary>RefData_ReadIdBytePairs5 (0x497620): Service (not checked), then 5 × (DWORD ID, BYTE value).</summary>
    internal void Read(ref RefRowReader row)
    {
        row.ReadByte();
        for (int i = 0; i < 5; ++i)
        {
            uint dwID = row.ReadUInt32();
            byte btValue = row.ReadByte();
            if (dwID != 0)
                _pairs.Add((dwID, btValue));
        }
    }
}

/// <summary>_RefDefaultQuest (slot 0x58, RefDefaultQuestRow 0x24 bytes).</summary>
public sealed class RefDefaultQuest
{
    public uint ID { get; internal set; }
    public byte B04 { get; internal set; }
    public string Name { get; internal set; } = string.Empty;
    /// <summary>b05: the column after the name.</summary>
    public byte B05 { get; internal set; }

    /// <summary>RefDefaultQuest::Read: Service (BYTE), ID, b04, Name, b05; a name of 256 characters or more asserts and drops the row.</summary>
    internal int Read(ref RefRowReader row)
    {
        if (row.ReadByte() == 0)
            return 0;
        ID = row.ReadUInt32();
        B04 = row.ReadByte();
        Name = row.ReadString();
        B05 = row.ReadByte();
        if (Name.Length >= 256)
        {
            ServerCommonDiagnostics.AssertFail("default quest name length");
            return 0;
        }
        return unchecked((int)ID);
    }
}

/// <summary>_RefOptionalTeleport (slot 0x59, 64 bytes, Read 0x4984e0): a teleport an item can use.</summary>
public sealed class RefOptionalTeleport
{
    private readonly uint[] _extra = new uint[3];

    public int ID { get; internal set; }
    public string ObjName128 { get; internal set; } = string.Empty;
    /// <summary>dwRegion: the region of the RegionID column (null when unknown on the shard manager).</summary>
    public RefRegion? Region { get; internal set; }
    /// <summary>The RegionID column.</summary>
    public ushort RegionID { get; internal set; }
    public ushort PosX { get; internal set; }
    public ushort PosY { get; internal set; }
    public ushort PosZ { get; internal set; }
    public ushort WorldID { get; internal set; }
    public ushort LevelMin { get; internal set; }
    public ushort LevelMax { get; internal set; }
    /// <summary>adw34[3]: three later columns (each followed by one that is skipped).</summary>
    public IReadOnlyList<uint> Extra => _extra;

    /// <summary>
    /// sub_4A1ED0: the level lies within LevelMin / LevelMax when both are set; any level otherwise.
    /// </summary>
    public bool IsLevelInRange(byte btLevel)
    {
        if (LevelMin != 0 && LevelMax != 0 && (btLevel < LevelMin || btLevel > LevelMax))
            return false;
        return true;
    }

    /// <summary>
    /// RefOptionalTeleport::Read (0x4984e0): Service (DWORD), ID (asserts on 0), ObjName128, one
    /// column skipped, RegionID; an unknown region is logged and, on the game server (sub_6ac880),
    /// drops the row. Then the position, WorldID, two columns skipped, the level range and three
    /// (value, skipped) pairs.
    /// </summary>
    internal int Read(ref RefRowReader row, ReferenceData data)
    {
        if (row.ReadUInt32() == 0)
            return 0;
        ID = row.Id();
        ObjName128 = row.ReadString();
        row.Skip();
        RegionID = row.ReadUInt16();
        Region = data.FindRegion(RegionID);
        if (Region == null)
        {
            ServerCommonDiagnostics.LogPrintf(0x2000001, $"Invalid Region!![ID:{ID}][ObjName128:{ObjName128}]");
            if (data.GameServerRules)
                return 0;
        }
        PosX = row.ReadUInt16();
        PosY = row.ReadUInt16();
        PosZ = row.ReadUInt16();
        WorldID = row.ReadUInt16();
        row.Skip(2);
        LevelMin = row.ReadUInt16();
        LevelMax = row.ReadUInt16();
        for (int i = 0; i < 3; ++i)
        {
            _extra[i] = row.ReadUInt32();
            row.Skip();
        }
        return ID;
    }
}

/// <summary>One _RefGameWorldNPC row after its key (RefGameWorldNPCEntry, 76 bytes).</summary>
public sealed class RefGameWorldNpc
{
    private readonly ushort[] _words = new ushort[4];
    private readonly uint[] _values = new uint[10];

    public int ID { get; internal set; }
    /// <summary>strKey: the key of the map.</summary>
    public string Key { get; internal set; } = string.Empty;
    /// <summary>str00.</summary>
    public string Name { get; internal set; } = string.Empty;
    /// <summary>aw1C[4].</summary>
    public IReadOnlyList<ushort> Words => _words;
    /// <summary>adw24[10].</summary>
    public IReadOnlyList<uint> Values => _values;

    /// <summary>RefGameWorldNPC::Read (no Service column): ID, the key, the name, 4 WORDs, 10 DWORDs; ID.</summary>
    internal int Read(ref RefRowReader row)
    {
        ID = row.ReadInt32();
        Key = row.ReadString();
        Name = row.ReadString();
        for (int i = 0; i < 4; ++i)
            _words[i] = row.ReadUInt16();
        for (int i = 0; i < 10; ++i)
            _values[i] = row.ReadUInt32();
        return ID;
    }
}

/// <summary>_RefAlchemyMerit (slot 0x5F, RefGameWorldPositionRow 0xA0 bytes).</summary>
public sealed class RefAlchemyMerit
{
    private readonly float[] _floats = new float[4];
    private readonly long[] _numbers = new long[3];
    private readonly string[] _texts = new string[3];

    /// <summary>bIndex: the map of the row (0..6).</summary>
    public byte Index { get; internal set; }
    /// <summary>str04.</summary>
    public string Name { get; internal set; } = string.Empty;
    /// <summary>bKey: the key in that map.</summary>
    public byte Key { get; internal set; }
    /// <summary>af20[4].</summary>
    public IReadOnlyList<float> Floats => _floats;
    /// <summary>an30[3], each with its text.</summary>
    public IReadOnlyList<long> Numbers => _numbers;
    /// <summary>astr48[3].</summary>
    public IReadOnlyList<string> Texts => _texts;

    /// <summary>RefData_ReadPosRecord (0x498a70): the columns after Service.</summary>
    internal void Read(ref RefRowReader row)
    {
        Index = row.ReadByte();
        Name = row.ReadString();
        Key = row.ReadByte();
        for (int i = 0; i < 4; ++i)
            _floats[i] = row.ReadSingle();
        for (int i = 0; i < 3; ++i)
        {
            _numbers[i] = row.ReadInt64();
            _texts[i] = row.ReadString();
        }
    }
}
