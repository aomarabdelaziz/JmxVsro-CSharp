using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The monster AI tables (slots 0x38..0x3B, RefDataQuest.cpp / ReferenceData.cpp): hives, the
// skills of the AI tactics, the tactics and the nests.

/// <summary>TAB_REFAISKILL (slot 0x39, RefAISkill): a skill a tactics uses (no Service column).</summary>
public sealed class RefAISkill
{
    public uint TacticsID { get; internal set; }
    public string SkillCodeName { get; internal set; } = string.Empty;
    public byte B20 { get; internal set; }
    public uint Dw24 { get; internal set; }
    public uint Dw28 { get; internal set; }

    /// <summary>CRefRow::Read(RefAISkill): the columns; TacticsID.</summary>
    internal int Read(ref RefRowReader row)
    {
        TacticsID = row.ReadUInt32();
        SkillCodeName = row.ReadString();
        B20 = row.ReadByte();
        Dw24 = row.ReadUInt32();
        Dw28 = row.ReadUInt32();
        return unchecked((int)TacticsID);
    }
}

/// <summary>TAB_REFHIVE (slot 0x38, RefHiveRow): a group of nests that share a monster count.</summary>
public sealed class RefHive
{
    private readonly List<uint> _nestIDs = [];

    public uint HiveID { get; internal set; }
    public byte KeepMonsterCountType { get; internal set; }
    public uint OverwriteMaxTotalCount { get; internal set; }
    public float MonsterCountPerPC { get; internal set; }
    public uint SpawnSpeed { get; internal set; }
    public uint MaxIncrease { get; internal set; }
    public byte Flag { get; internal set; }
    public ushort GameWorldID { get; internal set; } = 1;
    public ushort HatchObjType { get; internal set; }
    /// <summary>vecNest: the NestIDs of the hive's nests in NestID order (LoadNest).</summary>
    public IReadOnlyList<uint> NestIDs => _nestIDs;

    internal void AddNest(uint dwNestID) => _nestIDs.Add(dwNestID);

    /// <summary>CAIHive::SetRef (sub_55E770): the shared row's SpawnSpeed is cut to its MaxIncrease.</summary>
    public void ClampSpawnSpeed()
    {
        if (SpawnSpeed > MaxIncrease)
            SpawnSpeed = MaxIncrease;
    }

    /// <summary>CRefRow::Read(RefHiveRow): the columns; HiveID.</summary>
    internal uint Read(ref RefRowReader row)
    {
        HiveID = row.ReadUInt32();
        KeepMonsterCountType = row.ReadByte();
        OverwriteMaxTotalCount = row.ReadUInt32();
        MonsterCountPerPC = row.ReadSingle();
        SpawnSpeed = row.ReadUInt32();
        MaxIncrease = row.ReadUInt32();
        Flag = row.ReadByte();
        GameWorldID = row.ReadUInt16();
        HatchObjType = row.ReadUInt16();
        return HiveID;
    }
}

/// <summary>
/// TAB_REFTACTICS (slot 0x3A, RefTacticsRow): the AI parameters of a tactics and its skills
/// (column names unknown: the members are named by their offset in the original).
/// </summary>
public sealed class RefTactics
{
    private readonly byte[] _ab20 = new byte[4];
    private readonly uint[] _adw2C = new uint[8];
    private readonly uint[] _adw50 = new uint[8];
    private readonly SortedDictionary<uint, RefAISkill> _aiSkills = [];

    public uint TacticsID { get; internal set; }
    public uint Dw04 { get; internal set; }
    public byte B08 { get; internal set; }
    public uint Dw0C { get; internal set; }
    public byte B10 { get; internal set; }
    public uint Dw14 { get; internal set; }
    public byte B18 { get; internal set; }
    public uint Dw1C { get; internal set; }
    public IReadOnlyList<byte> Ab20 => _ab20;
    public uint Dw24 { get; internal set; }
    public byte B28 { get; internal set; }
    public IReadOnlyList<uint> Adw2C => _adw2C;
    public byte B4C { get; internal set; }
    public IReadOnlyList<uint> Adw50 => _adw50;
    public byte B70 { get; internal set; }
    public uint Dw74 { get; internal set; }
    public byte B78 { get; internal set; }
    public byte B79 { get; internal set; }
    public uint Dw7C { get; internal set; }
    public byte B80 { get; internal set; }
    public uint Dw84 { get; internal set; }
    public byte B88 { get; internal set; }
    public byte B89 { get; internal set; }
    public uint Dw8C { get; internal set; }
    public uint Dw90 { get; internal set; }
    public string Str94 { get; internal set; } = string.Empty;
    /// <summary>mapAISkill: the skill ID → its TAB_REFAISKILL row.</summary>
    public IReadOnlyDictionary<uint, RefAISkill> AISkills => _aiSkills;

    /// <summary>RefTacticsRow::FindAISkill: the AI row of a skill, null when the tactics has none.</summary>
    public RefAISkill? FindAISkill(uint dwSkillID) => _aiSkills.GetValueOrDefault(dwSkillID);

    /// <summary>
    /// CRefRow::Read(RefTacticsRow): the columns, then the AI skills of the TacticsID by skill ID.
    /// An AI skill whose skill code name is unknown asserts, logs and fails the row (0).
    /// </summary>
    internal uint Read(ref RefRowReader row, ReferenceData data)
    {
        TacticsID = row.ReadUInt32();
        Dw04 = row.ReadUInt32();
        B08 = row.ReadByte();
        Dw0C = row.ReadUInt32();
        B10 = row.ReadByte();
        Dw14 = row.ReadUInt32();
        B18 = row.ReadByte();
        Dw1C = row.ReadUInt32();
        for (int i = 0; i < _ab20.Length; i++)
            _ab20[i] = row.ReadByte();
        Dw24 = row.ReadUInt32();
        B28 = row.ReadByte();
        for (int i = 0; i < _adw2C.Length; i++)
            _adw2C[i] = row.ReadUInt32();
        B4C = row.ReadByte();
        for (int i = 0; i < _adw50.Length; i++)
            _adw50[i] = row.ReadUInt32();
        B70 = row.ReadByte();
        Dw74 = row.ReadUInt32();
        B78 = row.ReadByte();
        B79 = row.ReadByte();
        Dw7C = row.ReadUInt32();
        B80 = row.ReadByte();
        Dw84 = row.ReadUInt32();
        B88 = row.ReadByte();
        B89 = row.ReadByte();
        Dw8C = row.ReadUInt32();
        Dw90 = row.ReadUInt32();
        Str94 = row.ReadString();

        foreach (RefAISkill aiSkill in data.AISkills[TacticsID])
        {
            RefSkill? skill = data.FindSkillByCodeName(aiSkill.SkillCodeName);
            if (skill == null)
            {
                ServerCommonDiagnostics.AssertFail("RefTactics AI skill");
                ServerCommonDiagnostics.LogPrintf(0x2000001, $"Invalid AIRefSkill is bound!! TacticsID[{(int)TacticsID}] SKILL[{aiSkill.SkillCodeName}]");
                return 0;
            }
            _aiSkills.TryAdd(unchecked((uint)skill.ID), aiSkill);
        }
        return TacticsID;
    }
}

/// <summary>TAB_REFNEST (slot 0x3B, RefNestRow): a spawn point of a hive.</summary>
public sealed class RefNest
{
    public uint NestID { get; internal set; }
    public uint HiveID { get; internal set; }
    public uint TacticsID { get; internal set; }
    public ushort RegionDBID { get; internal set; }
    public float LocalPosX { get; internal set; }
    public float LocalPosY { get; internal set; }
    public float LocalPosZ { get; internal set; }
    public ushort InitialDir { get; internal set; }
    public uint Radius { get; internal set; }
    public uint GenerateRadius { get; internal set; }
    public uint ChampionGenPercentage { get; internal set; }
    public uint DelayTimeMin { get; internal set; }
    public uint DelayTimeMax { get; internal set; }
    public uint MaxTotalCount { get; internal set; }
    public byte Flag { get; internal set; }
    public byte Respawn { get; internal set; } = 1;
    public byte Type { get; internal set; }

    /// <summary>CRefRow::Read(RefNestRow): the columns; NestID.</summary>
    internal uint Read(ref RefRowReader row)
    {
        NestID = row.ReadUInt32();
        HiveID = row.ReadUInt32();
        TacticsID = row.ReadUInt32();
        RegionDBID = row.ReadUInt16();
        LocalPosX = row.ReadSingle();
        LocalPosY = row.ReadSingle();
        LocalPosZ = row.ReadSingle();
        InitialDir = row.ReadUInt16();
        Radius = row.ReadUInt32();
        GenerateRadius = row.ReadUInt32();
        ChampionGenPercentage = row.ReadUInt32();
        DelayTimeMin = row.ReadUInt32();
        DelayTimeMax = row.ReadUInt32();
        MaxTotalCount = row.ReadUInt32();
        Flag = row.ReadByte();
        Respawn = row.ReadByte();
        Type = row.ReadByte();
        return NestID;
    }
}
