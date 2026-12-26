using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// Slot 0xB (_RefObjCommon with the rows of 0xC / 0xD / 0xE) and its post-processing:
// RefDataObj.cpp, RefDataMisc.cpp (monster lists), RefDataQuest.cpp (event items).
public sealed partial class ReferenceData
{
    private const int MaxMonsterLevel = 140;

    private static readonly string[] s_apszNoEventItem =
    [
        "ITEM_EVENT_SILSAMO_M",
        "ITEM_EVENT_SILSAMO_F",
        "ITEM_EVENT_E081126_SILKROAD_PLAG_M",
        "ITEM_EVENT_E081126_SILKROAD_PLAG_W",
    ];

    // m_hashRefObj / m_hashRefObjByCodeName (hash_map; the post-processing walks them in
    // insertion order here).
    private readonly Dictionary<int, RefObjCommon> _refObjById = [];
    private readonly Dictionary<string, RefObjCommon> _refObjByCodeName = new(StringComparer.Ordinal);
    // RefObjItem_GetSpecialItemIDSet (the function-static set of the original).
    private readonly HashSet<int> _specialItemIDs = [];
    private List<RefObjCommon>[][] _hunterMonsterList = [];
    private List<RefObjCommon>[][] _thiefMonsterList = [];
    private readonly Dictionary<string, RefObjCommon?[]> _mercenaries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RefObjCommon?[]> _siegeGuarders = new(StringComparer.Ordinal);
    private readonly List<RefObjCommon>[] _monstersByLevel = CreateLevelLists();
    private readonly SortedDictionary<string, List<RefObjCommon>> _trapMonsters = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, List<RefObjCommon>>[] _eventItems = [[], [], [], []];
    private readonly List<RefObjCommon> _specialItems = [];

    private static List<RefObjCommon>[] CreateLevelLists()
    {
        var a = new List<RefObjCommon>[MaxMonsterLevel];
        for (int i = 0; i < a.Length; ++i)
            a[i] = [];
        return a;
    }

    internal HashSet<int> SpecialItemIDSet => _specialItemIDs;

    /// <summary>m_hashRefObj (slot 0xB): the objects by ID, with DUMMY_OBJECT (-1) and EVENT_DAEMON (-2).</summary>
    public IReadOnlyDictionary<int, RefObjCommon> Objects => _refObjById;

    /// <summary>m_hashRefObjByCodeName: the objects by CodeName128 (case-sensitive).</summary>
    public IReadOnlyDictionary<string, RefObjCommon> ObjectsByCodeName => _refObjByCodeName;

    /// <summary>RefObjItem_GetSpecialItemIDSet: the IDs of the quest / event items (RefObjItem::RegisterSpecialItem).</summary>
    public IReadOnlySet<int> SpecialItemIDs => _specialItemIDs;

    /// <summary>m_vecHunterMonster: the hunter monsters (1/2/1/3) by kind (0 MOB_HUNTER, 1 MOB_EU_HUNTER, 2 other) and level - 1 (140).</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlyList<RefObjCommon>>> HunterMonsters => _hunterMonsterList;

    /// <summary>m_vecThiefMonster: the thief monsters (1/2/1/2) by kind (0 MOB_THIEF, 1 MOB_EU_THIEF, 2 other) and level - 1 (140).</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlyList<RefObjCommon>>> ThiefMonsters => _thiefMonsterList;

    /// <summary>m_hashMercenary: the code names (OrgObjCodeName128) of the guild mercenaries (1/2/3/5).</summary>
    public IEnumerable<string> MercenaryCodeNames => _mercenaries.Keys;

    /// <summary>m_hashMercenary: the 140 level slots (level - 1) of a mercenary code name, null for an unknown name.</summary>
    public IReadOnlyList<RefObjCommon?>? FindMercenaries(string strCodeName) => _mercenaries.GetValueOrDefault(strCodeName);

    /// <summary>m_hashSiegeGuarder: the code names (OrgObjCodeName128) of the siege guards (1/2/4/1, 3, 4).</summary>
    public IEnumerable<string> SiegeGuarderCodeNames => _siegeGuarders.Keys;

    /// <summary>m_hashSiegeGuarder: the 140 level slots (level - 1) of a siege guard code name, null for an unknown name.</summary>
    public IReadOnlyList<RefObjCommon?>? FindSiegeGuarders(string strCodeName) => _siegeGuarders.GetValueOrDefault(strCodeName);

    /// <summary>m_vecMonsterByLevel: the monsters (1/2/1, not hunters or thieves) by level - 1 (140).</summary>
    public IReadOnlyList<IReadOnlyList<RefObjCommon>> MonstersByLevel => _monstersByLevel;

    /// <summary>m_mapTrapMonster: the trap monsters of a kind ("TQ"), empty for an unknown kind.</summary>
    public IReadOnlyList<RefObjCommon> GetTrapMonsters(string strKind) =>
        _trapMonsters.TryGetValue(strKind, out List<RefObjCommon>? list) ? list : [];

    /// <summary>
    /// m_map9CC / m_map9D8 / m_map9E4 / m_map9F0 (BuildEventItemList): the keys ((ItemClass - 1) / 3)
    /// of list <paramref name="nMap"/> (0: Rarity 0; 1..3: Rarity 2 by (ItemClass - 1) % 3), in key order.
    /// </summary>
    public IEnumerable<uint> GetEventItemKeys(int nMap) => _eventItems[nMap].Keys;

    /// <summary>The event items of list <paramref name="nMap"/> and a key, empty without any.</summary>
    public IReadOnlyList<RefObjCommon> GetEventItems(int nMap, uint dwKey) =>
        _eventItems[nMap].TryGetValue(dwKey, out List<RefObjCommon>? list) ? list : [];

    /// <summary>m_vecSpecialItem (CountSpecialItems): the 3/3/10/4 items.</summary>
    public IReadOnlyList<RefObjCommon> SpecialItems => _specialItems;

    /// <summary>CReferenceData::FindRefObj (RefData_HashFindAt108 0x42e280): the object of an ID, null when unknown.</summary>
    public RefObjCommon? FindRefObj(int nRefObjID) => _refObjById.GetValueOrDefault(nRefObjID);

    /// <summary>CReferenceData::FindRefObjByCodeName (RefData_HashFindObjAt144 0x42de30): null when unknown.</summary>
    public RefObjCommon? FindRefObjByCodeName(string strCodeName) => _refObjByCodeName.GetValueOrDefault(strCodeName);

    /// <summary>Adds an object by ID and CodeName128 without its tables (tests; the first of an ID or name stays).</summary>
    internal void AddRefObj(RefObjCommon obj)
    {
        _refObjById.TryAdd(obj.ID, obj);
        _refObjByCodeName.TryAdd(obj.CodeName128, obj);
    }

    /// <summary>RefData_GetObjectCodeName (0x486550): CodeName128 of an object, "Unknown Object" for an unknown ID.</summary>
    public string GetObjectCodeName(int nRefObjID) => FindRefObj(nRefObjID)?.CodeName128 ?? "Unknown Object";

    // -- slot 0xB -------------------------------------------------------------------------------

    /// <summary>
    /// CRefInstanceGenerator::BuildRefObjCommon (0x4cf170, slot 0xB): every row through
    /// ReadAndCreate (a failure asserts and stops the build), then PostProcessObjCommon.
    /// </summary>
    private bool BuildRefObjCommon(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            if (!ReadAndCreate(record))
            {
                ServerCommonDiagnostics.AssertFail("BuildRefObjCommon " + table.TableName);
                return false;
            }
        }
        PostProcessObjCommon();
        return true;
    }

    /// <summary>
    /// RefObjCommon::ReadAndCreate (0x4a2cf0): the object class of the row's TypeID (bionic 1/x:
    /// RefObjChar; 3/x: RefObjItem; 4/1, 4/2: RefObjStruct; anything else asserts and is skipped),
    /// then the row from its start. A row out of service or with ID 0 is skipped; a reader that
    /// fails (0) fails the build; a duplicate ID keeps the first object.
    /// </summary>
    private bool ReadAndCreate(DBRecord record)
    {
        RefRowReader row = new(record);
        if (!row.Service())
            return true;
        int nID = row.ReadInt32();
        if (nID == 0)
            return true;
        row.Skip(5);
        byte btCash = row.ReadByte();
        byte btBionic = row.ReadByte();
        byte btTID1 = row.ReadByte();
        byte btTID2 = row.ReadByte();
        byte btTID3 = row.ReadByte();
        byte btTID4 = row.ReadByte();
        ushort w = RefTypeID.Pack(btCash, btBionic, btTID1, btTID2, btTID3, btTID4);
        bool bBionic = (w & 2) != 0;

        RefObjCommon? obj = null;
        if ((bBionic && (w & 0x1C) == 4) || RefTypeID.Is(w, 1, 1, 2, 5) || RefTypeID.Is(w, 1, 1, 2, 4))
            obj = new RefObjChar();
        else if (RefTypeID.IsClass0C(w))
            obj = new RefObjItem();
        else if (bBionic || (!RefTypeID.Is(w, 0, 4, 1) && !RefTypeID.Is(w, 0, 4, 2)))
            ServerCommonDiagnostics.AssertFail("RefObjCommon::ReadAndCreate unknown TypeID " + nID);
        else
            obj = new RefObjStruct();
        if (obj == null)
            return true;

        RefRowReader full = new(record);
        int nObjID = obj.Read(ref full, this);
        if (nObjID == 0)
            return false;
        _refObjById.TryAdd(nObjID, obj);
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::PostProcessObjCommon (0x4aa0a0): the code name and link name indexes,
    /// the monster lists, the mercenaries, the event items, the siege guards, the special items and
    /// the two objects built in code (DUMMY_OBJECT, EVENT_DAEMON).
    /// </summary>
    private void PostProcessObjCommon()
    {
        // IndexObjByCodeName (0x4aa640): a code name that is already there asserts and keeps the first.
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            if (!_refObjByCodeName.TryAdd(obj.CodeName128, obj))
                ServerCommonDiagnostics.AssertFail("IndexObjByCodeName duplicate " + obj.CodeName128);
        }
        // IndexObjByLinkName (0x4aa780): the ID of the original object of the same TID1 / TID2.
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            if (obj.OrgObjCodeName128.Length == 0)
                continue;
            RefObjCommon? org = _refObjByCodeName.GetValueOrDefault(obj.OrgObjCodeName128);
            ushort w = obj.TypeID;
            if (((w & 0x1C) == 4 && (w & 0x60) == 0x40 && (w & 0x780) == 0x280)
                || ((w & 0x1C) == 4 && (w & 0x60) == 0x40 && (w & 0x780) == 0x100 && (w & 0xF800) == 0x800))
                continue;
            int nDiff = (byte)w ^ (byte)(org?.TypeID ?? 0);
            if (org == null || (nDiff & 0x1C) != 0 || (nDiff & 0x60) != 0)
                obj.OrgObjID = 0;
            else
                obj.OrgObjID = org.ID;
        }
        _hunterMonsterList = BuildMonsterKindList(0x1800, "MOB_HUNTER", "MOB_EU_HUNTER");
        _thiefMonsterList = BuildMonsterKindList(0x1000, "MOB_THIEF", "MOB_EU_THIEF");
        // BuildMercenaryList (0x4aaaa0): the first failure stops the list.
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            if (RefTypeID.Is(obj.TypeID, 1, 1, 2, 3, 5) && !RegisterMercenaryRef(obj.OrgObjCodeName128, obj))
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000, $"Initialize Build Mercenary Failed!! RefObjCodeName[{obj.CodeName128}]");
                break;
            }
        }
        // BuildMonsterTypeTable (0x4aacb0): the monsters except hunters and thieves, by level.
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            ushort w = obj.TypeID;
            if (!RefTypeID.Is(w, 1, 1, 2, 1) || RefTypeID.Is(w, 1, 1, 2, 1, 2) || RefTypeID.Is(w, 1, 1, 2, 1, 3))
                continue;
            uint nLevel = unchecked((uint)(((obj as RefObjChar)?.Lvl ?? 0) - 1));
            if (nLevel >= 0x8C)
            {
                // The original asserts, then at() throws.
                ServerCommonDiagnostics.AssertFail("BuildMonsterTypeTable level " + obj.ID);
                continue;
            }
            _monstersByLevel[nLevel].Add(obj);
        }
        BuildTrapMonsterList("TQ");
        BuildEventItemList();
        // BuildSiegeGuarderList (0x4aab70): the first failure stops the list.
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            ushort w = obj.TypeID;
            if (RefTypeID.IsSiegeGuardTID4_1(w) || RefTypeID.IsSiegeGuardTID4_4(w) || RefTypeID.IsSiegeGuardTID4_3(w))
            {
                if (!RegisterSiegeGuarderRef(obj.OrgObjCodeName128, obj))
                {
                    ServerCommonDiagnostics.LogPrintf(0x2000000, $"Initialize Build SiegeGuarder Failed!! RefObjCodeName[{obj.CodeName128}]");
                    break;
                }
            }
        }
        // CountSpecialItems (0x4adce0).
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            if (RefTypeID.Is(obj.TypeID, 0, 3, 3, 10, 4))
                _specialItems.Add(obj);
        }

        RefObjCommon? template = FindRefObjByCodeName("STORE_CH_GATE");
        if (template == null)
        {
            // The original copies through the NULL template; the port copies an empty object.
            ServerCommonDiagnostics.AssertFail("PostProcessObjCommon STORE_CH_GATE");
            template = new RefObjCommon();
        }
        AddTemplateObj(new RefObjDummy(), template, -1, "DUMMY_OBJECT", 84);
        AddTemplateObj(new RefObjEventDaemon(), template, -2, "EVENT_DAEMON", 116);
    }

    /// <summary>
    /// CReferenceData::CreateDummyObj (0x4ec330) / CreateEventDaemonObj (0x4ebef0): a copy of the
    /// template with the ID, code name and TypeID, Country 3; an ID or code name already there asserts.
    /// </summary>
    private void AddTemplateObj(RefObjCommon obj, RefObjCommon template, int nID, string strCodeName, ushort wTypeID)
    {
        obj.CopyFrom(template);
        obj.ID = nID;
        obj.OrgObjID = 0;
        obj.CodeName128 = strCodeName;
        obj.ObjName128 = string.Empty;
        obj.OrgObjCodeName128 = string.Empty;
        obj.Flags = RefObjFlags.None;
        obj.MaxContain = 0;
        obj.Link = 0;
        obj.TypeID = wTypeID;
        obj.Country = 3;
        if (FindRefObj(nID) != null)
            ServerCommonDiagnostics.AssertFail("PostProcessObjCommon ID " + nID);
        if (_refObjByCodeName.ContainsKey(strCodeName))
            ServerCommonDiagnostics.AssertFail("PostProcessObjCommon " + strCodeName);
        _refObjById.TryAdd(nID, obj);
        _refObjByCodeName.TryAdd(strCodeName, obj);
    }

    /// <summary>
    /// BuildHunterMonsterList (0x4ab320) / BuildThiefMonsterList (0x4aa8e0): the monsters (1/2/1) of
    /// TID4 <paramref name="wTID4"/> into 3 kinds x 140 levels (kind 0 / 1: the code name starts with
    /// <paramref name="psz1"/> / <paramref name="psz2"/>, case ignored; 2 other). A level above 140
    /// asserts and is skipped.
    /// </summary>
    private List<RefObjCommon>[][] BuildMonsterKindList(int wTID4, string psz1, string psz2)
    {
        var kinds = new List<RefObjCommon>[3][];
        for (int i = 0; i < 3; ++i)
            kinds[i] = CreateLevelLists();
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            ushort wTypeID = obj.TypeID;
            if (!RefTypeID.IsMonster(wTypeID) || (wTypeID & 0xF800) != wTID4)
                continue;
            int nKind = RefText.StartsWithNoCase(obj.CodeName128, psz1) ? 0
                : RefText.StartsWithNoCase(obj.CodeName128, psz2) ? 1 : 2;
            uint nLevel = unchecked((uint)(((obj as RefObjChar)?.Lvl ?? 0) - 1));
            if (nLevel > 0x8B)
            {
                ServerCommonDiagnostics.AssertFail("BuildMonsterKindList level " + obj.ID);
                continue;
            }
            kinds[nKind][nLevel].Add(obj);
        }
        return kinds;
    }

    /// <summary>
    /// BuildTrapMonsterList (0x4aae20): the monsters (1/2/1, not thieves or hunters, Rarity not 3 or
    /// 8) whose code name starts with "MOB_" + kind, except MOB_TQ_QINSHITRAP* and MOB_TQ_SNAKETRAP*.
    /// </summary>
    private void BuildTrapMonsterList(string strKind)
    {
        string strPrefix = "MOB_" + strKind;
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            ushort wTypeID = obj.TypeID;
            if (!RefTypeID.IsMonster(wTypeID) || (wTypeID & 0xF800) == 0x1000 || (wTypeID & 0xF800) == 0x1800)
                continue;
            if (obj.Rarity == 3 || obj.Rarity == 8)
                continue;
            string strCode = obj.CodeName128;
            if (RefText.StartsWithCase(strCode, strPrefix)
                && !RefText.StartsWithCase(strCode, "MOB_TQ_QINSHITRAP")
                && !RefText.StartsWithCase(strCode, "MOB_TQ_SNAKETRAP"))
            {
                if (!_trapMonsters.TryGetValue(strKind, out List<RefObjCommon>? list))
                {
                    list = [];
                    _trapMonsters.Add(strKind, list);
                }
                list.Add(obj);
            }
        }
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildEventItemList (0x4ab0a0): the tradable equipment (not
    /// accessories, not 3/1/6/16, not the four excluded code names) by item class band; Rarity 0
    /// into [0], Rarity 2 into [1..3] by the class within its band (class 0 asserts).
    /// </summary>
    private void BuildEventItemList()
    {
        foreach (RefObjCommon obj in _refObjById.Values)
        {
            ushort wTypeID = obj.TypeID;
            if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0xC || (wTypeID & 0x60) != 0x20)
                continue;
            int wTID3 = (wTypeID >> 7) & 0xF;
            if (wTID3 == 5 || wTID3 == 12)
                continue;
            if ((wTypeID & 0x780) == 0x300 && (wTypeID & 0xF800) == 0x8000)
                continue;
            if ((obj.Flags & RefObjFlags.CanTrade) == 0)
                continue;
            bool bExcluded = false;
            for (int i = 0; i < 4 && !bExcluded; ++i)
                bExcluded = RefText.EqualsNoCase(s_apszNoEventItem[i], obj.CodeName128);
            if (bExcluded)
                continue;
            int nClass = ((obj as RefObjItem)?.ItemClass ?? 0) - 1;
            int nMap;
            if (obj.IsEquipOfCountry(0))
            {
                nMap = 0;
            }
            else if (obj.IsEquipOfCountry(2))
            {
                switch (nClass % 3)
                {
                    case 0: nMap = 1; break;
                    case 1: nMap = 2; break;
                    case 2: nMap = 3; break;
                    default:
                        // item class 0
                        ServerCommonDiagnostics.AssertFail("BuildEventItemList ItemClass 0 " + obj.ID);
                        continue;
                }
            }
            else
            {
                continue;
            }
            uint dwKey = unchecked((uint)(nClass / 3));
            if (!_eventItems[nMap].TryGetValue(dwKey, out List<RefObjCommon>? list))
            {
                list = [];
                _eventItems[nMap].Add(dwKey, list);
            }
            list.Add(obj);
        }
    }

    /// <summary>
    /// RefData_RegisterByLevel: the object into the 140 level slots of its code name; false (assert)
    /// when the slot is taken. A level outside 1..140 asserts and fails (the original's at() throws).
    /// </summary>
    private static bool RegisterByLevel(Dictionary<string, RefObjCommon?[]> map, string strCodeName, RefObjCommon obj)
    {
        if (!map.TryGetValue(strCodeName, out RefObjCommon?[]? slots))
        {
            slots = new RefObjCommon?[MaxMonsterLevel];
            map.Add(strCodeName, slots);
        }
        uint nSlot = unchecked((uint)(((obj as RefObjChar)?.Lvl ?? 0) - 1));
        if (nSlot >= MaxMonsterLevel || slots[nSlot] != null)
        {
            ServerCommonDiagnostics.AssertFail("RefData_RegisterByLevel " + obj.CodeName128);
            return false;
        }
        slots[nSlot] = obj;
        return true;
    }

    /// <summary>CReferenceData::RegisterSiegeGuarderRef (0x4eab10).</summary>
    private bool RegisterSiegeGuarderRef(string strCodeName, RefObjCommon obj)
    {
        ushort w = obj.TypeID;
        if ((w & 2) == 0 || (w & 0x1C) != 4
            || (!RefTypeID.IsSiegeGuardTID4_1(w) && !RefTypeID.IsSiegeGuardTID4_4(w) && !RefTypeID.IsSiegeGuardTID4_3(w)))
            ServerCommonDiagnostics.AssertFail("RegisterSiegeGuarderRef TypeID");
        return RegisterByLevel(_siegeGuarders, strCodeName, obj);
    }

    /// <summary>CReferenceData::RegisterMercenaryRef (0x4ebc50).</summary>
    private bool RegisterMercenaryRef(string strCodeName, RefObjCommon obj)
    {
        ushort w = obj.TypeID;
        if ((w & 2) == 0 || (w & 0x1C) != 4 || !RefTypeID.IsGuildMercenary(w))
            ServerCommonDiagnostics.AssertFail("RegisterMercenaryRef TypeID");
        return RegisterByLevel(_mercenaries, strCodeName, obj);
    }
}
