using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The smaller mode-2 tables: event zones (0x14), hwan levels (0x53), default quests (0x58),
// optional teleports (0x59), game world NPCs (0x5C) and the alchemy merit maps (0x5F).
public sealed partial class ReferenceData
{
    /// <summary>The number of alchemy merit maps (m_vecGameWorldPosition.resize(7)).</summary>
    public const int AlchemyMeritMapCount = 7;

    private readonly SortedDictionary<uint, RefEventZone> _eventZones = [];
    private readonly List<RefHwanLevel> _hwanLevels = [];
    private readonly SortedDictionary<uint, RefDefaultQuest> _defaultQuests = [];
    private readonly SortedDictionary<uint, RefOptionalTeleport> _optionalTeleports = [];
    private readonly SortedDictionary<string, List<RefGameWorldNpc>> _gameWorldNpcs = new(StringComparer.Ordinal);
    private readonly SortedDictionary<byte, RefAlchemyMerit>[] _alchemyMerits = NewAlchemyMeritMaps();

    /// <summary>m_mapEventZone (slot 0x14): by ID.</summary>
    public IReadOnlyDictionary<uint, RefEventZone> EventZones => _eventZones;

    /// <summary>m_vecHWANLevel (slot 0x53): one entry per row, in table order.</summary>
    public IReadOnlyList<RefHwanLevel> HwanLevels => _hwanLevels;

    /// <summary>m_mapDefaultQuest (slot 0x58): by ID.</summary>
    public IReadOnlyDictionary<uint, RefDefaultQuest> DefaultQuests => _defaultQuests;

    /// <summary>m_mapOptionalTeleport (slot 0x59): by ID.</summary>
    public IReadOnlyDictionary<uint, RefOptionalTeleport> OptionalTeleports => _optionalTeleports;

    /// <summary>m_mapGameWorldNPC (slot 0x5C): the rows of each key in table order.</summary>
    public IReadOnlyDictionary<string, List<RefGameWorldNpc>> GameWorldNpcs => _gameWorldNpcs;

    /// <summary>m_vecGameWorldPosition (slot 0x5F): the seven alchemy merit maps by key.</summary>
    public IReadOnlyList<IReadOnlyDictionary<byte, RefAlchemyMerit>> AlchemyMerits => _alchemyMerits;

    /// <summary>
    /// CReferenceData::FindEventZoneByName (0x4cc460): the first zone by ID whose code name equals
    /// the name (case ignored); null for none.
    /// </summary>
    public RefEventZone? FindEventZoneByName(string name)
    {
        foreach (RefEventZone zone in _eventZones.Values)
        {
            if (RefText.EqualsNoCase(zone.CodeName128, name))
                return zone;
        }
        return null;
    }

    /// <summary>CReferenceData::GetHwanBonus (0x4ac7d0): the bonuses of a level; a level out of range asserts (null).</summary>
    public IReadOnlyList<(uint ID, byte Value)>? GetHwanBonus(byte btLevel)
    {
        if (btLevel >= _hwanLevels.Count)
        {
            ServerCommonDiagnostics.AssertFail("GetHwanBonus " + btLevel);
            return null;
        }
        return _hwanLevels[btLevel].Bonuses;
    }

    /// <summary>The optional teleport of an ID; null when unknown.</summary>
    public RefOptionalTeleport? FindOptionalTeleport(uint dwID) => _optionalTeleports.GetValueOrDefault(dwID);

    /// <summary>The default quest of an ID; null when unknown.</summary>
    public RefDefaultQuest? FindDefaultQuest(uint dwID) => _defaultQuests.GetValueOrDefault(dwID);

    // The _RefEventZone teleport lookup: the first teleport in ID order (the std::map order)
    // whose code name matches, case ignored.
    internal uint? FindFirstTeleportIdNoCase(string codeName)
    {
        uint? dwFound = null;
        foreach ((uint dwID, RefTeleport teleport) in _teleports)
        {
            if ((dwFound == null || dwID < dwFound) && RefText.EqualsNoCase(teleport.CodeName128, codeName))
                dwFound = dwID;
        }
        return dwFound;
    }

    /// <summary>AddRowUniqueStream&lt;RefEventZoneRow&gt; (slot 0x14): by ID.</summary>
    private bool LoadEventZone(DBRecord record)
    {
        RefEventZone zone = new();
        RefRowReader row = new(record);
        return InsertUnique(_eventZones, zone, unchecked((uint)zone.Read(ref row, this)));
    }

    /// <summary>CRefInstanceGenerator::LoadIdBytePairsTable (0x4a5600, slot 0x53): every row is appended.</summary>
    private bool LoadHwanLevel(DBRecord record)
    {
        RefHwanLevel level = new();
        RefRowReader row = new(record);
        level.Read(ref row);
        _hwanLevels.Add(level);
        return true;
    }

    /// <summary>AddRowUniqueStream&lt;RefDefaultQuestRow&gt; (slot 0x58): by ID.</summary>
    private bool LoadDefaultQuest(DBRecord record)
    {
        RefDefaultQuest quest = new();
        RefRowReader row = new(record);
        return InsertUnique(_defaultQuests, quest, unchecked((uint)quest.Read(ref row)));
    }

    /// <summary>AddRowUniqueStream&lt;RefOptionalTeleport&gt; (slot 0x59): by ID.</summary>
    private bool LoadOptionalTeleport(DBRecord record)
    {
        RefOptionalTeleport teleport = new();
        RefRowReader row = new(record);
        return InsertUnique(_optionalTeleports, teleport, unchecked((uint)teleport.Read(ref row, this)));
    }

    /// <summary>
    /// CRefInstanceGenerator::LoadGameWorldNPC (0x4a63f0, slot 0x5C): the rows of one key in table
    /// order; a row with ID 0 is dropped.
    /// </summary>
    private bool LoadGameWorldNpc(DBRecord record)
    {
        RefGameWorldNpc npc = new();
        RefRowReader row = new(record);
        if (npc.Read(ref row) == 0)
            return true;
        if (!_gameWorldNpcs.TryGetValue(npc.Key, out List<RefGameWorldNpc>? rows))
        {
            rows = [];
            _gameWorldNpcs.Add(npc.Key, rows);
        }
        rows.Add(npc);
        return true;
    }

    /// <summary>
    /// BuildAlchemyMerit (slot 0x5F): an empty table shows "!!warning!! _RefAlchemyMerit Empty!!
    /// 'EquipReslove' will be fail!!", then LoadGameWorldPositions (0x4adb60): the rows in service
    /// by their map and key (an index of 7 or more asserts and drops the row, a second row of a
    /// key is dropped). Always true.
    /// </summary>
    private bool BuildAlchemyMerit(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            ServerCommonDiagnostics.MessageBox("!!warning!! _RefAlchemyMerit Empty!! 'EquipReslove' will be fail!!");
        foreach (SortedDictionary<byte, RefAlchemyMerit> map in _alchemyMerits)
            map.Clear();
        foreach (DBRecord record in table.Rows)
        {
            RefRowReader row = new(record);
            if (row.ReadUInt32() == 0)
                continue;
            RefAlchemyMerit merit = new();
            merit.Read(ref row);
            if (merit.Index >= AlchemyMeritMapCount)
            {
                ServerCommonDiagnostics.AssertFail("alchemy merit index " + merit.Index);
                continue;
            }
            _alchemyMerits[merit.Index].TryAdd(merit.Key, merit);
        }
        return true;
    }

    private static SortedDictionary<byte, RefAlchemyMerit>[] NewAlchemyMeritMaps()
    {
        var maps = new SortedDictionary<byte, RefAlchemyMerit>[AlchemyMeritMapCount];
        for (int i = 0; i < maps.Length; ++i)
            maps[i] = [];
        return maps;
    }
}
