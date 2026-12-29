using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Drops;

/// <summary>
/// The monster drops of a new monster (CRefDropData::GenerateMonsterDrops, sub_7245C0, and its
/// steps, ServerCommon\RefItemDrop.cpp): the customizing / unique drops, the random drop groups,
/// the assigned drops, then the rounds of eight draws (gold and the drop classes). The item
/// records go to the list; <see cref="Objects.Npc.MonsterObject.CreateInventory"/> puts them in
/// the monster's inventory.
/// </summary>
/// <remarks>
/// Every draw of the original's rand() comes from <see cref="Rand"/> (0 .. 0x7FFF) in the order of
/// the original. Deviations: the values of the magic option descriptors (mfunc Random) come from
/// the reference data's own source (<see cref="RefMagicOptFunc.Random"/>, not this one). The drop
/// paths pass no option block; <see cref="InitItemOptions"/> with an <see cref="ItemOptionBlock"/>
/// (the gacha capsule that becomes its ticket again) and <see cref="InitVariance"/>
/// (CInstanceItem::InitVariance of AddItem_EXT) are the other callers. The record table's
/// CreateRecord is <see cref="RecordFactory"/>.
/// </remarks>
public sealed class MonsterDropGenerator(ReferenceData refData, Func<int> rand)
{
    // REF_CUSTOMIZING_DROP_GROUP_COUNT.
    private const int CustomizingGroupCount = RefObjChar.CustomizingDropGroupCount;
    // 'nrep' (MATTR_NOT_REPARABLE's code): a random slot drawing it is drawn again.
    private const uint CodeNotRepairable = 0x6E726570;
    // MAGOPT_EACH_LEVEL_TABLE_COUNT.
    private const int EachLevelTableCount = 4;

    private const string RefItemDropFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\ServerCommon\\RefItemDrop.cpp";
    private const string RefItemDropLine713 = RefItemDropFile + "(713) : ";
    private const string RefItemDropLine813 = RefItemDropFile + "(813) : ";

    // The four reinforce recipes of the unique and customizing drops.
    private static readonly string[] s_reinforceRecipes =
    [
        "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_WEAPON_B",
        "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_SHIELD_B",
        "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ARMOR_B",
        "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ACCESSARY_B",
    ];

    private readonly ReferenceData _refData = refData;
    private readonly RefMagicOptTables _tables = refData.MagicOpt;

    /// <summary>rand() of the original (0 .. 0x7FFF).</summary>
    public Func<int> Rand { get; } = rand;

    // (rand2 << 15 | rand1) % 1000000: the draw of g_nRandLow / g_nRandHigh.
    private uint DrawMillion()
    {
        int nLow = Rand();
        int nHigh = Rand();
        return unchecked((uint)nLow | (uint)(nHigh << 15)) % 1000000;
    }

    /// <summary>
    /// CRefDropData::GenerateMonsterDrops (sub_7245C0): the most items and the rounds of the
    /// monster's class (a group 11 / 12 customizing entry gives the rounds), the customizing drops
    /// (or the unique drops of classes 3 / 8), the random group drops and the assigned drops, then
    /// per round the eight draws (gold, the class selections 0, 2, 3, 6, 10, 4 / 5 and 8 / 9) until
    /// the list holds the most items. The rent infos of the assigned drops are records of the
    /// table <paramref name="rentTable"/> gives (asked for only when an assigned drop is rented).
    /// </summary>
    public void Generate(RefObjChar monster, Func<DBTable?> rentTable, byte byKind, List<InstanceItem> list, float fRatio)
    {
        uint dwLevel = monster.Lvl;
        int nCountry = monster.Country;
        int nMax;
        int nRounds;
        switch (byKind & 0x0F)
        {
            case 1:
                nMax = 9;
                nRounds = 2;
                break;
            case 3:
                nMax = IsCodeName(monster, "MOB_RM_ROC") ? 250 : 60;
                nRounds = 10;
                break;
            case 4:
                nMax = 30;
                nRounds = 5;
                break;
            case 5:
                nMax = 60;
                nRounds = 60;
                break;
            case 6:
                nMax = 20;
                nRounds = 4;
                break;
            case 7:
                nMax = 30;
                nRounds = 8;
                break;
            case 8:
                nMax = 60;
                nRounds = 10;
                break;
            default:
                nMax = 8;
                nRounds = 1;
                break;
        }
        RefCustomizingReservedItemDropEntry? entry = null;
        bool bEntry = false;
        if (HasCustomizingDrop(monster, 11, byKind))
        {
            entry = FindCustomizingDrop(monster, 11, byKind);
            bEntry = true;
        }
        else if (HasCustomizingDrop(monster, 12, byKind))
        {
            entry = FindCustomizingDrop(monster, 12, byKind);
            bEntry = true;
        }
        if (bEntry && entry != null)
            nRounds = unchecked((int)entry.Dw0C[1]);

        if (HasAnyCustomizingDrop(monster, byKind))
            AddCustomizingDrops(list, monster, byKind, nMax);
        else if ((byKind & 0x0F) is 3 or 8)
            AddUniqueDrops(list, monster);
        AddRndItemDrops(monster, list, nMax);
        AddAssignedItemDrop(rentTable, monster, list, nMax);

        // The count is taken once; the draws below count their own items.
        int nCount = list.Count;
        for (int nRound = 0; nRound < nRounds; ++nRound)
        {
            for (int nDraw = 0; nDraw < 8; ++nDraw)
            {
                if (nCount >= nMax)
                    return;
                InstanceItem item = NewRecord();
                bool bResult = nDraw switch
                {
                    0 => SetDropGold(monster, dwLevel, byKind, item),
                    1 => DrawClassItem(0, byKind, dwLevel, nCountry, item, monster, fRatio),
                    2 => DrawClassItem(2, byKind, dwLevel, nCountry, item, monster, fRatio),
                    3 => DrawClassItem(3, byKind, dwLevel, nCountry, item, monster, fRatio),
                    4 => DrawClassItem(6, byKind, dwLevel, nCountry, item, monster, fRatio),
                    5 => DrawClassItem(10, byKind, dwLevel, nCountry, item, monster, fRatio),
                    6 => DrawClassItem((Rand() % 2 != 0 ? 1 : 0) + 4, byKind, dwLevel, nCountry, item, monster, fRatio),
                    _ => DrawClassItem((Rand() % 2 != 0 ? 1 : 0) + 8, byKind, dwLevel, nCountry, item, monster, fRatio),
                };
                item.ClearAllDirty();
                if (bResult)
                {
                    ++nCount;
                    list.Add(item);
                }
            }
            if (nCount >= nMax)
                return;
        }
    }

    /// <summary>
    /// CDBTable::CreateRecord + InitData of the item table (see <see cref="ItemRecords"/>); null
    /// makes detached records (tests).
    /// </summary>
    public Func<InstanceItem>? RecordFactory { get; init; }

    // CDBTable::CreateRecord + InitData.
    private InstanceItem NewRecord() => RecordFactory?.Invoke() ?? ItemRecords.Create(null);

    // CompareStringA(NORM_IGNORECASE | NORM_IGNOREKANATYPE) == CSTR_EQUAL / Util_StrCmpNoCase == 0.
    private static bool IsCodeName(RefObjCommon obj, string name) =>
        string.Equals(obj.CodeName128, name, StringComparison.OrdinalIgnoreCase);

    // InstanceItem_IsTypeID(w, 1): equipment (3-1).
    private static bool IsEquipType(ushort wTypeID) => RefTypeID.Is(wTypeID, 0, 3, 1);

    // -- the customizing entries (RefObjChar sub_72DF10 / sub_72DF90 / sub_72DEE0) --------------

    /// <summary>RefObjChar::FindCustomizingDrop (sub_72DF10): the first entry of the group whose b00 is the kind's class.</summary>
    public static RefCustomizingReservedItemDropEntry? FindCustomizingDrop(RefObjChar monster, int nGroup, byte byKind)
    {
        if ((uint)nGroup >= CustomizingGroupCount)
            return null;
        foreach (RefCustomizingReservedItemDropEntry entry in monster.CustomizingReservedItemDrops[nGroup])
        {
            if ((byKind & 0x0F) == entry.B00)
                return entry;
        }
        return null;
    }

    /// <summary>RefObjChar::HasCustomizingDrop (sub_72DF90).</summary>
    public static bool HasCustomizingDrop(RefObjChar monster, int nGroup, byte byKind) =>
        FindCustomizingDrop(monster, nGroup, byKind) != null;

    /// <summary>RefObjChar::HasAnyCustomizingDrop (sub_72DEE0): one of the 16 groups has an entry of the kind.</summary>
    public static bool HasAnyCustomizingDrop(RefObjChar monster, byte byKind)
    {
        for (int nGroup = 0; nGroup < CustomizingGroupCount; ++nGroup)
        {
            if (HasCustomizingDrop(monster, nGroup, byKind))
                return true;
        }
        return false;
    }

    // -- the draws of the tables ---------------------------------------------------------------

    /// <summary>
    /// RefDropClassEntry::PickItem (sub_72E140): rand() % the total weight, the first item at or
    /// above it (the last item past the end); null without items.
    /// </summary>
    private RefDropItemAssign? PickItem(RefDropClassEntry entry)
    {
        if (entry.Count == 0 || entry.Prob.Count == 0)
            return null;
        uint dwRand = unchecked((uint)Rand()) % entry.Count;
        RefDropItemAssign? last = null;
        foreach ((uint dwKey, RefDropItemAssign assign) in entry.Prob)
        {
            if (dwKey >= dwRand)
                return assign;
            last = assign;
        }
        return last;
    }

    /// <summary>
    /// RefDropClassEntry::PickFromList (sub_7242E0, RefItemDrop.cpp:49): the item of the entry
    /// <paramref name="nClass"/> of the list (<see cref="PickItem(RefDropClassEntry)"/>); null for
    /// an index out of the list or an entry without items.
    /// </summary>
    public RefDropItemAssign? PickFromList(IReadOnlyList<RefDropClassEntry> entries, int nClass)
    {
        if (nClass < 0 || entries.Count == 0 || nClass >= entries.Count)
            return null;
        RefDropClassEntry entry = entries[nClass];
        if (entry.Prob.Count == 0)
            return null;
        return PickItem(entry);
    }

    /// <summary>RefDropClassEntry::PickItemOfType (sub_72E040): a random item of the TypeID's list, null for an unknown TypeID.</summary>
    private RefDropItemAssign? PickItemOfType(RefDropClassEntry entry, uint dwTypeID)
    {
        if (!entry.ItemsByType.TryGetValue(dwTypeID, out List<RefDropItemAssign>? items))
            return null;
        return items[Rand() % items.Count];
    }

    /// <summary>
    /// RefDropClassSlot::PickItem (sub_724120): an item of the class index of the country (3: a
    /// random one of 0 / 1). An empty index steps down by the class step with
    /// <paramref name="bFallback"/>. Equipment above <paramref name="nMaxReqLevel"/> makes the
    /// next step down draw an item of its TypeID; the item found is kept with rand() % 100 at most
    /// its dw08.
    /// </summary>
    /// <remarks>A class step of 0 would loop for ever in the original (it never is 0); the port stops.</remarks>
    private RefDropItemAssign? PickItem(RefDropClassSlot slot, int nCountry, int nClass, int nMaxReqLevel, bool bFallback)
    {
        if (nCountry < 0)
        {
            Diagnostics.AssertFail("RefDropClassSlot::PickItem: country");
            return null;
        }
        if (nCountry >= 3)
        {
            if (nCountry != 3)
            {
                Diagnostics.AssertFail("RefDropClassSlot::PickItem: country");
                return null;
            }
            nCountry = Rand() % 2;
        }
        if (nClass < 0)
            return null;
        IReadOnlyList<RefDropClassEntry> entries = slot.Entries[nCountry];
        if (entries.Count == 0 || nClass >= entries.Count)
            return null;
        int nStep = slot.ClassStep;
        RefDropClassEntry? entry = entries[nClass];
        if (entry.Prob.Count == 0)
        {
            if (!bFallback || nClass <= 0 || nStep == 0)
                return null;
            while (nClass > 0)
            {
                if (nClass < nStep)
                    break;
                nClass -= nStep;
                if (entries[nClass].Prob.Count != 0)
                {
                    entry = entries[nClass];
                    break;
                }
            }
        }
        if (entry.Prob.Count == 0)
            return null;
        RefDropItemAssign? result = null;
        uint dwTypeID = 0;
        for (; ; )
        {
            if (entries[nClass].Prob.Count != 0)
            {
                RefDropClassEntry current = entries[nClass];
                result = dwTypeID != 0 ? PickItemOfType(current, dwTypeID) : PickItem(current);
                if (result == null)
                    return null;
                RefObjCommon item = result.Item;
                ushort wTypeID = item.TypeID;
                int nReqLevel = item.ReqLevel.Count > 0 ? item.ReqLevel[0].Level : 0;
                if (!IsEquipType(wTypeID) || nReqLevel <= nMaxReqLevel)
                    break;
                dwTypeID = wTypeID;
            }
            if (nStep == 0)
                break;
            nClass -= nStep;
            if (nClass < 0)
                break;
        }
        if (result != null && (uint)(Rand() % 100) <= result.Dw08)
            return result;
        return null;
    }

    /// <summary>
    /// RefMagicOptTables::PickDropGold (sub_724330): the gold of the level's row; rand() % 101
    /// above Prob gives 0.
    /// </summary>
    internal int PickDropGold(uint dwLevel)
    {
        if (!_tables.DropGold.TryGetValue(dwLevel, out RefDropGold? row))
            return 0;
        if ((uint)(Rand() % 101) > row.Prob)
            return 0;
        float fRand = (float)(Rand() / 32767.0);
        if (row.GoldMax < row.GoldMin)
            Diagnostics.AssertFail("RefMagicOptTables::PickDropGold: GoldMax below GoldMin");
        return (int)((double)unchecked(row.GoldMax - row.GoldMin) * fRand + row.GoldMin);
    }

    /// <summary>
    /// RefMagicOptTables::PickDropOptLevel (sub_724400): the first row (in level order) whose Prob
    /// is not below the draw gives its level (1 .. 8) - 1; 0 otherwise.
    /// </summary>
    private int PickDropOptLevel()
    {
        uint dwDraw = DrawMillion();
        foreach (RefDropOptLevelSel row in _tables.DropOptLevelSel.Values)
        {
            if (dwDraw <= row.Prob)
            {
                int nLevel = row.Level;
                if (nLevel < 1)
                    return 0;
                if (nLevel >= 8)
                    nLevel = 8;
                return nLevel - 1;
            }
            if (row.Prob >= 1000000.0)
                return 0;
        }
        return 0;
    }

    /// <summary>
    /// RefMagicOptTables::PickDropClass (sub_7244F0): the class index of the selection's row of
    /// the key at the draw % (1000000 / divisor), divided by a rate other than 1; -1 for none.
    /// </summary>
    private int PickDropClass(int nSel, uint dwKey, float fRate, uint dwDivisor)
    {
        if (nSel < 0 || nSel >= RefMagicOptTables.DropClassSelCount)
            Diagnostics.AssertFail("RefMagicOptTables::PickDropClass: selection");
        if (!_tables.DropClassSel[nSel].TryGetValue(dwKey, out SortedDictionary<uint, uint>? sel))
            return -1;
        int nLow = Rand();
        int nHigh = Rand();
        uint dwDraw = unchecked((uint)(nHigh << 15) | (uint)nLow) % (1000000 / dwDivisor);
        float fDiff = Math.Abs((float)(fRate - 1.0));
        uint dwValue = fDiff > 0.000001f ? unchecked((uint)(long)((double)(int)dwDraw / fRate)) : dwDraw;
        foreach ((uint dwCumulative, uint dwClass) in sel)
        {
            if (dwCumulative >= dwValue)
                return (int)dwClass;
        }
        return -1;
    }

    /// <summary>RefMagicOptGroupByName::PickLevelByProb (sub_72F410): the level whose running Prob reaches the draw.</summary>
    private RefMagicOptLevel? PickLevelByProb(RefMagicOptGroupByName group)
    {
        uint dwDraw = DrawMillion();
        uint dwTotal = 0;
        foreach (RefMagicOptLevel level in group.Levels)
        {
            dwTotal = unchecked(dwTotal + level.Prob);
            if (dwDraw <= dwTotal)
                return level;
        }
        return null;
    }

    // -- the drops before the rounds -----------------------------------------------------------

    // The magic option of one level into the parameter slot: (value << 32) | ID, MagParamNum the slot + 1.
    private static void SetMagicOption(InstanceItem item, int nSlot, ushort wID, uint dwValue)
    {
        if (nSlot >= InstanceItem.MagParamCount)
            return;
        item.SetMagParam(nSlot, unchecked((long)(((ulong)dwValue << 32) | wID)));
        item.MagParamNum = (byte)(nSlot + 1);
    }

    /// <summary>
    /// CRefDropData::AddAssignedItemDrop (sub_724A00): per entry DropAmountMin .. Max draws, each
    /// kept when the draw of a million is at most DropRatio * 1000000: the item, Data 1, its
    /// OptLevel and magic options, the rent info of the entry (a failed one logs and drops the item).
    /// </summary>
    private void AddAssignedItemDrop(Func<DBTable?> rentTable, RefObjChar monster, List<InstanceItem> list, int nMax)
    {
        foreach (RefMonsterAssignedItemDropEntry entry in monster.AssignedItemDrops)
        {
            if (entry.RefItemID == 0 || entry.DropAmountMin > entry.DropAmountMax)
                continue;
            int nDraws = entry.DropAmountMin + Rand() % (entry.DropAmountMax - entry.DropAmountMin + 1);
            for (int nDraw = 0; nDraw < nDraws; ++nDraw)
            {
                if (list.Count >= nMax)
                    break;
                uint dwDraw = DrawMillion();
                if (entry.DropRatio * 1000000.0 < dwDraw)
                    continue;
                InstanceItem item = NewRecord();
                item.RefItemID = unchecked((int)entry.RefItemID);
                item.Data = 1;
                item.OptLevel = entry.OptLevel;
                for (int nOpt = 0; nOpt < entry.MagicOptIDs.Count; ++nOpt)
                {
                    if (entry.MagicOptIDs[nOpt] == 0)
                        continue;
                    RefMagicOptLevel? level = _tables.FindMagicOptLevelEntry(entry.MagicOptIDs[nOpt]);
                    if (level == null)
                    {
                        Diagnostics.AssertFail("CRefDropData::AddAssignedItemDrop: unknown magic option");
                        continue;
                    }
                    SetMagicOption(item, item.MagParamNum, level.ID, entry.MagicOptValues[nOpt]);
                }
                if (entry.RentItem != null)
                {
                    if (rentTable() is not { } table || item.CreatePackedRentInfo(table, entry.RentItem) == 0)
                    {
                        Diagnostics.Log(LogFlags.Fatal,
                            $"###{RefItemDropFile}CRefDropData::AddAssignedItemDrop675### Insert RentItemData Fail!(RefMonID:{monster.ID},RefItemID:{entry.RefItemID})");
                        continue;
                    }
                }
                item.ClearAllDirty();
                list.Add(item);
            }
        }
    }

    /// <summary>
    /// CRefDropData::SetDropGold (sub_726900): the gold of the level, x9 for a party monster, x4
    /// for class 7, then x the group 11 value of a customizing monster (0: no gold) or x30 for
    /// classes 3 / 8, x4 for class 4; RefItemID 1 / 2 / 3 by the amount.
    /// </summary>
    private bool SetDropGold(RefObjChar monster, uint dwLevel, byte byKind, InstanceItem item)
    {
        int nGold = PickDropGold(dwLevel);
        if (nGold <= 0)
            return false;
        switch (byKind >> 4)
        {
            case 0:
                break;
            case 1:
                nGold = (int)(nGold * 9.0);
                break;
            default:
                Diagnostics.AssertFail("CRefDropData::SetDropGold: monster type");
                break;
        }
        int nRarity = byKind & 0x0F;
        if (nRarity == 7)
            nGold = unchecked(nGold * 4);
        if (HasAnyCustomizingDrop(monster, byKind))
        {
            if (HasCustomizingDrop(monster, 11, byKind))
            {
                RefCustomizingReservedItemDropEntry? entry = FindCustomizingDrop(monster, 11, byKind);
                if (entry != null)
                    nGold = unchecked(nGold * (int)entry.Dw0C[0]);
                if (nGold == 0)
                    return false;
            }
        }
        else if (nRarity is 3 or 8)
        {
            nGold = unchecked(nGold * 30);
        }
        else if (nRarity == 4)
        {
            nGold = unchecked(nGold * 4);
        }
        item.RefItemID = nGold >= 10000 ? 3 : nGold >= 1000 ? 2 : 1;
        if (nGold >= 0x7FFFFFFF)
            Diagnostics.AssertFail("CRefDropData::SetDropGold: amount");
        item.Data = nGold;
        return true;
    }

    /// <summary>
    /// CRefDropData::AddRndItemDrops (sub_724E30): per random drop entry, kept when the draw of a
    /// million is at most F24 * 1000000, DropAmountMin .. Max items of its drop item group, each
    /// row drawn at random and kept by its SelectRatio (a B20 1 entry draws each row once):
    /// equipment with its white stats and the type 1 magic options of the row's group; another
    /// item with Data 1. A full list logs and stops; an unknown group logs, asserts and stops.
    /// </summary>
    private void AddRndItemDrops(RefObjChar monster, List<InstanceItem> list, int nMax)
    {
        // The items still to draw of the previous entry (0 after its loop) count to the limit.
        int nLeft = 0;
        foreach (RefMonsterAssignedItemRndDropEntry entry in monster.AssignedItemRndDrops)
        {
            if (nLeft + list.Count >= nMax)
            {
                Diagnostics.Log(LogFlags.Warning, $"Mob inventory is full. Assigned monster item setting was bypass! ({RefItemDropLine713})");
                return;
            }
            uint dwDraw = DrawMillion();
            if (entry.F24 * 1000000.0 < dwDraw)
                continue;

            int nMin = entry.DropAmountMin;
            nLeft = nMin + Rand() % (entry.DropAmountMax - nMin + 1);
            IReadOnlyList<RefDropItemGroupRow>? group = _refData.GetDropItemGroup(entry.ItemGroupID);
            if (group == null)
            {
                Diagnostics.Log(LogFlags.Fatal, $"Invalid DropItemGroupID is used! [DropItemGroupID: {unchecked((int)entry.ItemGroupID)}]");
                Diagnostics.AssertFail("CRefDropData::AddRndItemDrops: drop item group");
                return;
            }
            List<byte> indices = new(group.Count);
            for (int i = 0; i < group.Count; ++i)
                indices.Add(unchecked((byte)i));
            while (nLeft > 0 && indices.Count > 0)
            {
                int nPick = (int)((uint)Rand() % (uint)indices.Count);
                int nRow = indices[nPick];
                uint dwRowDraw = DrawMillion();
                if (dwRowDraw > unchecked((uint)(long)(group[nRow].SelectRatio * 1000000.0)))
                    continue;
                if (entry.B20 == 1)
                    indices.Remove(unchecked((byte)nRow));
                RefDropItemGroupRow row = group[nRow];
                RefObjCommon? obj = _refData.FindRefObj(unchecked((int)row.RefItemID));
                if (obj == null)
                {
                    Diagnostics.AssertFail("CRefDropData::AddRndItemDrops: unknown item");
                    continue;
                }
                InstanceItem item = NewRecord();
                item.RefItemID = obj.ID;
                ushort wTypeID = obj.TypeID;
                if (IsEquipType(wTypeID))
                {
                    if (!ItemVarianceInit(item, obj as RefObjItem, null))
                        continue;
                    if (_refData.HasMagicOptGroup(row.RefMagicGroupID))
                    {
                        int nSlot = 0;
                        foreach (RefMagicOptGroup magic in _refData.FindMagicOptGroup(row.RefMagicGroupID))
                        {
                            if (nSlot >= InstanceItem.MagParamCount)
                                break;
                            if (magic.Type != 1)
                                continue;
                            RefMagicOptLevel? level = _tables.FindMagicOptLevelEntry(unchecked((ushort)magic.MagicOptID));
                            if (level == null)
                            {
                                Diagnostics.Log(LogFlags.Fatal, $"Unregistered MagicOptionID[{unchecked((int)magic.MagicOptID)}] used! : {RefItemDropLine813}");
                                continue;
                            }
                            uint dwValue = magic.CustomValue;
                            if (dwValue == 0)
                                dwValue = level.Desc?.Random() ?? 0;
                            SetMagicOption(item, nSlot, level.ID, dwValue);
                            ++nSlot;
                        }
                    }
                }
                else
                {
                    if (!RefTypeID.Is(wTypeID, 0, 3, 3))
                        Diagnostics.AssertFail("CRefDropData::AddRndItemDrops: not an expendable");
                    ClearItemColumns(item);
                    item.Data = 1;
                }
                item.ClearAllDirty();
                list.Add(item);
                --nLeft;
            }
        }
    }

    // The columns of a new item that is not equipment: variance, magic parameter count, plus, ID64 0.
    private static void ClearItemColumns(InstanceItem item)
    {
        item.Variance = 0;
        item.MagParamNum = 0;
        item.OptLevel = 0;
        item.ID64 = 0;
    }

    // A new record of the reference object with Data 1 (the dirty bits stay, as in the original).
    private InstanceItem NewItem(RefObjCommon obj)
    {
        InstanceItem item = NewRecord();
        item.RefItemID = obj.ID;
        item.Data = 1;
        return item;
    }

    /// <summary>
    /// ItemDrop_AddReturnScroll (sub_725820): ITEM_ETC_SCROLL_RETURN_02, when it is an expendable,
    /// at the end of the list.
    /// </summary>
    private void AddReturnScroll(List<InstanceItem> list)
    {
        RefObjCommon? obj = _refData.FindRefObjByCodeName("ITEM_ETC_SCROLL_RETURN_02");
        if (obj == null)
            return;
        ushort wTypeID = obj.TypeID;
        if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0x0C || (wTypeID & 0x60) != 0x60)
            return;
        list.Add(NewItem(obj));
    }

    /// <summary>
    /// CRefDropData::CreateEquipItem (sub_725600): an equipment of the level band of the country
    /// (drop class 0, falling back), with its options (<see cref="InitItemOptions"/>); null for an
    /// accessory (<paramref name="drawn"/> still names it) or when the options fail.
    /// </summary>
    private InstanceItem? CreateEquipItem(uint dwLevel, int nCountry, out RefObjCommon? drawn)
    {
        drawn = null;
        int? nBand = null;
        foreach ((int nFirst, int nValue) in _tables.LevelBands)
        {
            if (nFirst >= (int)dwLevel)
            {
                nBand = nValue;
                break;
            }
        }
        if (nBand == null)
            return null;
        RefDropItemAssign? assign = PickItem(_tables.DropClasses[0], nCountry, nBand.Value, (int)dwLevel, true);
        if (assign == null)
            return null;
        RefObjCommon obj = assign.Item;
        drawn = obj;
        if (!IsEquipType(obj.TypeID))
            Diagnostics.AssertFail("CRefDropData::CreateEquipItem: not equipment");
        if (RefTypeID.IsAccessoryType(obj.TypeID))
            return null;
        InstanceItem item = NewRecord();
        item.RefItemID = obj.ID;
        item.ResolveRefObj(_refData);
        return InitItemOptions(item, null) ? item : null;
    }

    /// <summary>
    /// CRefDropData::InitItemOptions (sub_725720): the plus of the block (flag 4; a plus that is
    /// not valid for the item asserts, false) or 5 lowered twice to rand() % 5 + 1, the white stats
    /// (<see cref="ItemVarianceInit"/>), the magic options (false when it gets none, as the
    /// original returns AddMagicOptions' result). False for an item that is not equipment.
    /// </summary>
    public bool InitItemOptions(InstanceItem item, ItemOptionBlock? block)
    {
        if (item.RefItemID == 0 || item.RefObj is not RefObjItem refItem)
        {
            Diagnostics.AssertFail("CRefDropData::InitItemOptions: no reference item");
            return false;
        }
        if (!IsEquipType(refItem.TypeID))
            return false;
        byte byFlags = block != null ? (byte)block.Flags : (byte)0;
        if ((byFlags & ItemOptionBlock.FlagOptLevel) != 0)
        {
            if (!refItem.IsValidSlotForItem(block!.OptLevel))
            {
                Diagnostics.AssertFail("CRefDropData::InitItemOptions: plus");
                return false;
            }
            item.OptLevel = block.OptLevel;
        }
        else
        {
            item.OptLevel = 5;
            for (int i = 0; i < 2; ++i)
            {
                int nLevel = Rand() % 5 + 1;
                if (item.OptLevel > nLevel)
                    item.OptLevel = (byte)nLevel;
            }
        }
        if (!ItemVarianceInit(item, refItem, block))
            return false;
        return AddMagicOptions(refItem, item, block);
    }

    /// <summary>
    /// CInstanceItem::InitVariance (sub_6BEA80, ServerCommon\RefInstanceGenerator.cpp): the white
    /// stats of the record's reference item without an option block (<see cref="ItemVarianceInit"/>);
    /// the record's reference must be resolved. False for an item that is not equipment.
    /// </summary>
    public bool InitVariance(InstanceItem item) => ItemVarianceInit(item, item.RefObj as RefObjItem, null);

    /// <summary>
    /// CRefDropData::AddCustomizingDrops (sub_725FD0): the customizing drop of each of the 16
    /// groups while the list holds fewer than the most items.
    /// </summary>
    private void AddCustomizingDrops(List<InstanceItem> list, RefObjChar monster, byte byKind, int nMax)
    {
        if (!HasAnyCustomizingDrop(monster, byKind))
            return;
        for (int nGroup = 0; nGroup < CustomizingGroupCount; ++nGroup)
        {
            if (list.Count >= nMax)
                break;
            AddCustomizingDrop(list, monster, nGroup, byKind);
        }
    }

    /// <summary>
    /// CRefDropData::AddCustomizingDrop (sub_725990): the drops of the group's entry: 0 equipment
    /// with the group 0 options of dw04 4 (MATTR_NOT_REPARABLE raising the durability), 6 the
    /// reinforce recipes, 10 items of drop class 10, 14 return scrolls; 1 / 11 / 12 / 13 nothing
    /// here (the other steps read them); any other group asserts.
    /// </summary>
    private void AddCustomizingDrop(List<InstanceItem> list, RefObjChar monster, int nGroup, byte byKind)
    {
        if (!HasAnyCustomizingDrop(monster, byKind) || !HasCustomizingDrop(monster, nGroup, byKind))
            return;
        RefCustomizingReservedItemDropEntry? entry = FindCustomizingDrop(monster, nGroup, byKind);
        if (entry == null)
            return;
        uint dwMin = entry.Dw0C[0];
        uint dwSpan = unchecked(entry.Dw0C[1] - dwMin + 1);
        uint dwLevel = monster.Lvl;
        switch (nGroup)
        {
            case 0:
            {
                int nCount = unchecked((int)(dwMin + (uint)Rand() % dwSpan));
                if (nCount <= 0)
                    return;
                for (int n = 0; n < nCount; ++n)
                {
                    InstanceItem? item = CreateEquipItem(dwLevel, monster.Country, out RefObjCommon? drawn);
                    if (item == null)
                        continue;
                    bool bRaised = false;
                    foreach (RefCustomizingReservedItemDropEntry opt in monster.CustomizingReservedItemDrops[0])
                    {
                        if (opt.Dw04 != 4 || (uint)(Rand() % 101) >= opt.Dw0C[1])
                            continue;
                        int nSlot = item.MagParamNum;
                        if (nSlot >= InstanceItem.MagParamCount)
                            break;
                        RefMagicOptLevel? level = _tables.FindMagicOptLevelEntry(unchecked((ushort)opt.Dw0C[0]));
                        if (level == null)
                        {
                            Diagnostics.AssertFail("CRefDropData::AddCustomizingDrop: unknown magic option");
                            continue;
                        }
                        if (level.Group is { } group && string.Equals(group.MOptName128, "MATTR_NOT_REPARABLE", StringComparison.OrdinalIgnoreCase))
                        {
                            if (drawn != null && RefTypeID.IsAccessoryType(drawn.TypeID))
                                continue;
                            if (drawn is RefObjItem drawnItem && nSlot < drawnItem.MaxMagicOptCount && !drawn.IsEquipOfCountry(2))
                            {
                                AddDataPercent(item, level.Desc?.Dword10 ?? 0);
                                bRaised = true;
                            }
                        }
                        uint dwValue = opt.Dw0C[2];
                        if (dwValue == 0)
                            dwValue = level.Desc?.Random() ?? 0;
                        SetMagicOption(item, nSlot, level.ID, dwValue);
                    }
                    // The item of a Rarity 8 monster without MATTR_NOT_REPARABLE is not kept.
                    if (monster.Rarity != 8 || bRaised)
                        list.Add(item);
                }
                return;
            }
            case 1:
            case 11:
            case 12:
            case 13:
                return;
            case 6:
            {
                // Two draws whose results the original drops.
                Rand();
                if (monster.Rarity == 8)
                    Rand();
                int nCount = unchecked((int)(dwMin + (uint)Rand() % dwSpan));
                for (int n = nCount; n > 0; --n)
                {
                    int nRecipe = Rand() % 4;
                    if (_refData.FindRefObjByCodeName(s_reinforceRecipes[nRecipe]) is { } obj)
                        list.Add(NewItem(obj));
                }
                return;
            }
            case 10:
            {
                int nCount = unchecked((int)(dwMin + (uint)Rand() % dwSpan));
                if (nCount <= 0)
                    return;
                for (int n = 0; n < nCount; ++n)
                {
                    int nClass = PickDropClass(10, dwLevel, 1000000.0f, 1);
                    if (nClass < 0)
                        continue;
                    RefDropItemAssign? assign = PickItem(_tables.DropClasses[10], monster.Country, nClass, (int)dwLevel, false);
                    if (assign == null)
                        return;
                    RefObjCommon obj = assign.Item;
                    if (!RefTypeID.Is(obj.TypeID, 0, 3, 3))
                        return;
                    list.Add(NewItem(obj));
                }
                return;
            }
            case 14:
            {
                Rand();     // dropped, as in group 6
                int nCount = unchecked((int)(dwMin + (uint)Rand() % dwSpan));
                if (monster.Rarity == 8 || nCount <= 0)
                    return;
                for (int n = nCount; n > 0; --n)
                    AddReturnScroll(list);
                return;
            }
            default:
                Diagnostics.AssertFail("CRefDropData::AddCustomizingDrop: group " + nGroup);
                return;
        }
    }

    // Data + Data * nPercent / 100 (a negative share becomes 0).
    private static void AddDataPercent(InstanceItem item, uint dwPercent)
    {
        int nData = item.Data;
        int nAdd = (int)(dwPercent / 100.0 * unchecked((uint)nData));
        if (nAdd < 0)
            nAdd = 0;
        item.Data = unchecked(nData + nAdd);
    }

    /// <summary>
    /// CRefDropData::AddUniqueDrops (sub_726020): equipment with MATTR_NOT_REPARABLE level 1 (5 .. 8
    /// items; 1 .. 2 for Rarity 8; 50 .. 80 for MOB_RM_ROC; a drawn accessory draws again), more
    /// equipment, reinforce recipes and return scrolls, the counts by the monster.
    /// </summary>
    private void AddUniqueDrops(List<InstanceItem> list, RefObjChar monster)
    {
        uint dwLevel = monster.Lvl;
        int nCountry = monster.Country;

        int nCount = Rand() % 4 + 5;
        if (monster.Rarity == 8)
            nCount = Rand() % 2 + 1;
        else if (IsCodeName(monster, "MOB_RM_ROC"))
            nCount = Rand() % 31 + 50;
        RefMagicOptGroupByName? group = _tables.FindMagicOptByCodeName("MATTR_NOT_REPARABLE");
        // Without MATTR_NOT_REPARABLE in the reference data the items get no option.
        RefMagicOptLevel? level = group?.FindByMLevel(1);
        for (int i = 0; i < nCount; ++i)
        {
            InstanceItem? item = CreateEquipItem(dwLevel, nCountry, out RefObjCommon? drawn);
            if (item != null)
            {
                if (drawn == null)
                    Diagnostics.AssertFail("CRefDropData::AddUniqueDrops: no reference");
                int nSlot = item.MagParamNum;
                if (level != null && drawn is RefObjItem drawnItem && nSlot < drawnItem.MaxMagicOptCount && !drawn.IsEquipOfCountry(2))
                {
                    SetMagicOption(item, nSlot, level.ID, level.Desc?.Random() ?? 0);
                    AddDataPercent(item, level.Desc?.Dword10 ?? 0);
                }
                list.Add(item);
            }
            else if (drawn != null)
            {
                // A drawn accessory (TID3 5 or 12) does not count.
                ushort wTypeID = drawn.TypeID;
                if (IsEquipType(wTypeID) && ((wTypeID >> 7) & 0x0F) is 5 or 12)
                    --i;
            }
        }

        nCount = Rand() % 3;
        if (IsCodeName(monster, "MOB_TK_BONELORD"))
            nCount = Rand() % 2;
        else if (IsCodeName(monster, "MOB_TQ_WHITESNAKE"))
            nCount = Rand() % 3 + 1;
        else if (IsCodeName(monster, "MOB_RM_ROC"))
            nCount = Rand() % 11 + 10;
        else if (monster.Rarity == 8)
            nCount = 0;
        for (int n = nCount; n > 0; --n)
        {
            if (CreateEquipItem(dwLevel, nCountry, out _) is { } item)
                list.Add(item);
        }

        nCount = Rand() % 3;
        if (IsCodeName(monster, "MOB_TQ_WHITESNAKE"))
            nCount = Rand() % 3 + 1;
        else if (IsCodeName(monster, "MOB_RM_ROC"))
            nCount = Rand() % 51 + 50;
        else if (monster.Rarity == 8)
            nCount = Rand() % 2 + 1;
        for (int n = 0; n < nCount; ++n)
        {
            int nRecipe = Rand() % 4;
            if (_refData.FindRefObjByCodeName(s_reinforceRecipes[nRecipe]) is { } obj)
                list.Add(NewItem(obj));
        }

        nCount = Rand() % 11 + 10;
        if (monster.Rarity == 8)
            nCount = 0;
        else if (IsCodeName(monster, "MOB_RM_ROC"))
            nCount = Rand() % 51 + 100;
        for (int n = nCount; n > 0; --n)
            AddReturnScroll(list);
    }

    /// <summary>
    /// CRefDropData::DrawClassItem (sub_726A70): the tries of the kind (a party monster x9; uniques
    /// 30 / 60 x, class 4 x4, class 8 x30; a customizing group 12 value) of a drop class of the
    /// selection (selection 0 becomes 1 on a 1 in 1000 draw, or the customizing group 1 draw):
    /// equipment gets a plus (a plus above the class limit tries again), its white stats and magic
    /// options; another item the entry's dw0C as Data.
    /// </summary>
    private bool DrawClassItem(int nSel, byte byKind, uint dwLevel, int nCountry, InstanceItem item, RefObjChar monster, float fRatio)
    {
        int nMul = 1;
        int nTries = 1;
        switch (byKind >> 4)
        {
            case 0:
                break;
            case 1:
                nTries = 9;
                nMul = 9;
                break;
            default:
                Diagnostics.AssertFail("CRefDropData::DrawClassItem: monster type");
                break;
        }
        if (!HasAnyCustomizingDrop(monster, byKind))
        {
            switch (byKind & 0x0F)
            {
                case 3:
                    if (!IsCodeName(monster, "MOB_TQ_WHITESNAKE"))
                        nTries = 2 * (15 * nTries);
                    else
                        nTries *= 60;
                    break;
                case 4:
                    nTries = 4 * nMul;
                    break;
                case 8:
                    nTries = 2 * (15 * nMul);
                    break;
            }
            if (nSel == 0)
                nSel = Rand() % 1000 == 1 ? 1 : 0;
        }
        else
        {
            if (HasCustomizingDrop(monster, 12, byKind) && FindCustomizingDrop(monster, 12, byKind) is { } entry12)
                nTries = unchecked(nMul * (int)entry12.Dw0C[0]);
            if (nSel == 0)
            {
                bool bDraw = true;
                int nDraw = 0;
                if (HasCustomizingDrop(monster, 1, byKind))
                {
                    RefCustomizingReservedItemDropEntry? entry1 = FindCustomizingDrop(monster, 1, byKind);
                    if (entry1 != null)
                        nDraw = (int)((uint)Rand() % entry1.Dw0C[0]);
                    else
                        bDraw = false;
                }
                else
                {
                    nDraw = Rand() % 1000;
                }
                if (bDraw && nDraw == 1)
                    nSel = 1;
            }
        }
        if (nTries <= 0)
            return false;
        for (int nTry = 0; nTry < nTries; ++nTry)
        {
            int nClass;
            if (HasAnyCustomizingDrop(monster, byKind) && HasCustomizingDrop(monster, 1, byKind))
            {
                RefCustomizingReservedItemDropEntry? entry1 = FindCustomizingDrop(monster, 1, byKind);
                if (entry1 == null)
                    continue;
                nClass = PickDropClass(nSel, dwLevel, fRatio, entry1.Dw0C[1]);
            }
            else
            {
                nClass = PickDropClass(nSel, dwLevel, fRatio, 1);
            }
            if (nClass < 0)
                continue;
            RefDropItemAssign? assign = PickItem(_tables.DropClasses[nSel], nCountry, nClass, (int)dwLevel, nSel < 2);
            if (assign == null)
                continue;
            RefObjCommon obj = assign.Item;
            item.RefItemID = obj.ID;
            if (item.RefItemID == 0)
                Diagnostics.AssertFail("CRefDropData::DrawClassItem: RefItemID 0");
            ushort wTypeID = obj.TypeID;
            if (IsEquipType(wTypeID))
            {
                RefObjItem? refItem = obj as RefObjItem;
                item.OptLevel = (byte)PickDropOptLevel();
                if (item.OptLevel > 8)
                {
                    Diagnostics.AssertFail("CRefDropData::DrawClassItem: OptLevel");
                    item.OptLevel = 8;
                }
                int nItemClass = refItem?.ItemClass ?? 0;
                // A plus above the class limit draws again (the columns stay set).
                if (nItemClass >= 1 && nItemClass - 1 < _tables.Adw00.Count
                    && item.OptLevel <= (int)_tables.Adw00[nItemClass - 1] && ItemVarianceInit(item, refItem, null))
                {
                    if (refItem != null)
                        AddMagicOptions(refItem, item, null);
                    return true;
                }
                continue;
            }
            if (!RefTypeID.Is(wTypeID, 0, 3, 3))
                Diagnostics.AssertFail("CRefDropData::DrawClassItem: not an expendable");
            ClearItemColumns(item);
            item.Data = unchecked((int)assign.Dw0C);
            return true;
        }
        return false;
    }

    // -- the magic options (_AddMagicOptions 0x7276A0) ----------------------------------------

    // The number of magic options to roll: the smallest of four rand() % 6 + 1 draws and the
    // item's MaxMagicOptCount, kept within 1 .. 6 and 1 .. MaxMagicOptCount.
    private int RollMagicOptCount(int nMax)
    {
        int nNum = nMax;
        for (int k = 4; k != 0; --k)
        {
            int nDraw = Rand() % 6 + 1;
            if (nNum > nDraw)
                nNum = nDraw;
        }
        if (nNum < 1)
            nNum = 1;
        else if (nNum >= 6)
            nNum = 6;
        int nUpper = nMax < 1 ? 1 : nMax;
        if (nNum >= nUpper)
            nNum = nUpper;
        return nNum;
    }

    /// <summary>
    /// _AddMagicOptions (0x7276A0): MagParamNum 0; without given parameters (flag 2 of the block)
    /// about 70 % of the items that are not rare equipment get none (false); else the count rolled
    /// (or the block's count), each a random group of the item's type in the each-level table of
    /// its country (a given parameter: the group with the level of its ID,
    /// RefData_FindAssignedMagicOptEntry, else skipped; a group used once is skipped, a 'nrep'
    /// level draws a random slot again and skips a given one, an option that applies to nothing
    /// of the item is skipped) with a level by probability and a random value (a given value out
    /// of the level's range asserts: false, the parameters set so far stay, MagParamNum 0). False
    /// without the table entry.
    /// </summary>
    private bool AddMagicOptions(RefObjItem refItem, InstanceItem item, ItemOptionBlock? block)
    {
        item.MagParamNum = 0;
        uint dwFlags = block?.Flags ?? 0;
        bool bFromBlock = (dwFlags & ItemOptionBlock.FlagMagicOptions) != 0;
        ushort wTypeID = refItem.TypeID;
        bool bEquip = (wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0x0C && (wTypeID & 0x60) == 0x20;
        if (!(bEquip && refItem.Rarity == 2) && !bFromBlock)
        {
            if (Rand() % 101 > 30)
                return false;
        }
        int nMax = refItem.MaxMagicOptCount;
        int nNum = RollMagicOptCount(nMax);

        uint dwKey = (uint)((wTypeID & 0xF800) << 5) | (uint)((wTypeID >> 7) & 0x0F);
        if (refItem.Country >= EachLevelTableCount)
        {
            Diagnostics.AssertFail("_AddMagicOptions: country");
            return false;
        }
        if (!_tables.EachLevelTables[refItem.Country].TryGetValue(dwKey, out RefMagOptEachLevelSlots? slots))
            return false;

        HashSet<int> used = [];
        int nAdded = 0;
        if (bFromBlock)
            nNum = block!.MagParamNum;
        if (nNum < 0 || nNum > 12)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({nNum}) is out of range!");
            Diagnostics.AssertFail("_AddMagicOptions: count");
            return false;
        }
        for (int i = 0; i < nNum; ++i)
        {
            IReadOnlyList<RefMagicOptGroupByName> groups = slots.Groups[0];
            if (groups.Count == 0)
                continue;
            int nIndex;
            RefMagicOptGroupByName? group = null;
            RefMagicOptLevel? level = null;
            uint dwBlockValue = 0;
            if (bFromBlock)
            {
                // The given parameter: the level ID in the low, the value in the high DWORD.
                long nParam = block!.MagParams[i];
                dwBlockValue = unchecked((uint)(nParam >> 32));
                if (!_tables.FindAssignedMagicOptEntry(unchecked((ushort)nParam), refItem, out group, out level, out uint dwIndex))
                    continue;
                nIndex = (int)dwIndex;
            }
            else
            {
                nIndex = (int)((uint)Rand() % (uint)groups.Count);
            }
            if (used.Contains(nIndex))
                continue;
            if (!bFromBlock)
            {
                group = groups[nIndex];
                level = PickLevelByProb(group);
            }
            if (level?.Desc == null)
                continue;
            if (level.Desc.Code == CodeNotRepairable)
            {
                // A random slot is drawn again; a given one is skipped (the C++ fix of the
                // original's endless retry).
                if (!bFromBlock)
                    --i;
                continue;
            }
            if (!level.CountApplicableParams(refItem))
                continue;
            if (level.MLevel >= 0xFFFF)
                Diagnostics.AssertFail("_AddMagicOptions: MLevel");
            uint dwValue;
            if (bFromBlock)
            {
                if (group == null || !group.IsValueInRange(dwBlockValue, level.MLevel))
                {
                    Diagnostics.AssertFail("_AddMagicOptions: value out of range");
                    return false;
                }
                dwValue = dwBlockValue;
            }
            else
            {
                dwValue = level.Desc.Random();
            }
            item.SetMagParam(nAdded, unchecked((long)(((ulong)dwValue << 32) | level.ID)));
            ++nAdded;
            used.Add(nIndex);
        }
        if (nAdded > 12)
            Diagnostics.AssertFail("_AddMagicOptions: added");
        int nLimit = bFromBlock ? block!.MagParamNum : nMax;
        if (nAdded > nLimit)
        {
            Diagnostics.AssertFail("_AddMagicOptions: above MaxMagicOptCount");
            nAdded = nLimit;
        }
        item.MagParamNum = (byte)nAdded;
        return true;
    }

    // -- the white stats (ItemVariance_*, chunk 97) --------------------------------------------

    /// <summary>
    /// ItemVariance_Init (sub_727590): variance 0, then six stats for armor and shields, seven for
    /// weapons (3-1-6), two for accessories, none for 3-1-13-4 (a block with a variance asserts:
    /// false, ItemOptionBlock_CheckNoVariance sub_728EB0); another equipment asserts (false), a
    /// non-equipment is false. The block's variance (flag 1) or data (flag 8) replaces the draws.
    /// </summary>
    private bool ItemVarianceInit(InstanceItem item, RefObjItem? refItem, ItemOptionBlock? block)
    {
        if (refItem == null)
            return false;
        ushort wTypeID = refItem.TypeID;
        if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0xC || (wTypeID & 0x60) != 0x20)
            return false;
        item.Variance = 0;
        if (IsArmorType(wTypeID))
            return InitStats(item, refItem, 6, block);
        if (RefTypeID.Is(wTypeID, 0, 3, 1, 6))
            return InitStats(item, refItem, 7, block);
        if (IsShieldType(wTypeID))
            return InitStats(item, refItem, 6, block);
        if (RefTypeID.IsAccessoryType(wTypeID))
            return InitTwoStats(item, block);
        if (RefTypeID.Is_3_1_13_4(wTypeID))
        {
            if (((block?.Flags ?? 0) & ItemOptionBlock.FlagVariance) == 0)
                return true;
            Diagnostics.AssertFail("ItemOptionBlock_CheckNoVariance: a variance");
            return false;
        }
        Diagnostics.AssertFail("ItemVariance_Init: equipment type");
        return false;
    }

    // TypeID_IsArmor (GObj.cpp): 3-1 with TID3 1 / 2 / 3 / 9 / 10 / 11.
    private static bool IsArmorType(ushort wTypeID) =>
        RefTypeID.Is(wTypeID, 0, 3, 1) && ((wTypeID >> 7) & 0xF) is 1 or 2 or 3 or 9 or 10 or 11;

    // TypeID_IsShield (sub_488F60): 3-1-4 with TID4 1 or 2.
    private static bool IsShieldType(ushort wTypeID) => RefTypeID.Is(wTypeID, 0, 3, 1, 4) && (wTypeID >> 11) is 1 or 2;

    // ItemVariance_InitStats (sub_7286C0 / sub_7289E0): the block's variance (the Data from its
    // first stat, clamped), the block's Data, or nStats random stats (all drawn first; the first
    // one gives the Data, unclamped).
    private bool InitStats(InstanceItem item, RefObjItem refItem, int nStats, ItemOptionBlock? block)
    {
        byte byFlags = block != null ? (byte)block.Flags : (byte)0;
        if ((byFlags & ItemOptionBlock.FlagVariance) != 0)
        {
            item.Variance = block!.Variance;
            float fBlockLow = refItem.Dur.L;
            float fBlockScale = ScaleRange((byte)(item.Variance & 0x1F), refItem.Dur);
            SetDurability(refItem, item, unchecked((uint)(long)((double)fBlockScale + fBlockLow)));
            return true;
        }
        if ((byFlags & ItemOptionBlock.FlagData) != 0)
        {
            SetDurability(refItem, item, block!.Data);
            return true;
        }
        Span<int> stats = stackalloc int[7];
        for (int i = 0; i < nStats; ++i)
            stats[i] = (int)(RandLow() * 31.0);
        for (int i = 0; i < nStats; ++i)
            item.Variance |= (long)(stats[i] & 0x1F) << (5 * i);
        float fLow = refItem.Dur.L;
        float fScale = ScaleRange((byte)stats[0], refItem.Dur);
        item.Data = (int)(long)((double)fScale + fLow);
        return true;
    }

    /// <summary>
    /// ItemVariance_SetDurability (sub_728470): a durability that is not valid for the item asserts;
    /// the value clamped into the durability range (a range with its minimum above the maximum is
    /// logged "CLAMP() ==> ..." and ends at the minimum, then the maximum) becomes the Data; its stat
    /// (Data - min) / (max - min) * 31 is ORed into the variance bits 0 .. 4 of an armor, a 3-1-6
    /// weapon or a shield.
    /// </summary>
    private static void SetDurability(RefObjItem refItem, InstanceItem item, uint dwDurability)
    {
        if (!refItem.IsValidDurability(dwDurability))
            Diagnostics.AssertFail("ItemVariance_SetDurability: durability");
        refItem.GetDurabilityRange(out int nMin, out int nMax);
        float fMin = (uint)nMin;
        float fMax = (uint)nMax;
        uint dwMax = unchecked((uint)(long)fMax);
        uint dwMin = unchecked((uint)(long)fMin);
        uint dwValue = dwDurability;
        if (dwMin > dwMax)
        {
            Diagnostics.Log(LogFlags.FatalToFile, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "CLAMP() ==> min({0:F3}) exceeded max({1:F3}) value), File: {2}, Line: {3}", (double)dwMin, (double)dwMax, RefItemDropFile, 3592));
            dwValue = unchecked((uint)(long)fMin);
        }
        if (dwValue >= dwMin)
        {
            if (dwValue >= dwMax)
                dwValue = dwMax;
        }
        else
        {
            dwValue = unchecked((uint)(long)fMin);
        }
        item.Data = unchecked((int)dwValue);
        int nStat = (int)(((double)unchecked((uint)item.Data) - fMin) / ((double)fMax - fMin) * 31.0);
        ushort wTypeID = refItem.TypeID;
        if (IsArmorType(wTypeID) || RefTypeID.Is(wTypeID, 0, 3, 1, 6) || IsShieldType(wTypeID))
            item.Variance |= (long)(nStat & 0x1F);
    }

    // ItemVariance_InitTwoStats (sub_728D50): the block's variance (flag 1) or two 5-bit stats
    // (both drawn first), then Data 1.
    private bool InitTwoStats(InstanceItem item, ItemOptionBlock? block)
    {
        if (((block?.Flags ?? 0) & ItemOptionBlock.FlagVariance) != 0)
        {
            item.Variance = block!.Variance;
        }
        else
        {
            byte byStat1 = (byte)(int)(RandLow() * 31.0);
            double dDraw2 = RandLow();
            item.Variance |= (byte)(byStat1 & 0x1F);
            byte byStat2 = (byte)(int)(dDraw2 * 31.0);
            item.Variance |= (long)(byStat2 & 0x1F) << 5;
        }
        item.Data = 1;
        return true;
    }

    // ItemVariance_ScaleRange (sub_728ED0): the part byStat / 31 of the range's (truncated) width.
    private static float ScaleRange(byte byStat, RefObjItemRange range)
    {
        float fScale = (float)(byStat / 31.0);
        if (!(range.L <= range.U))
            Diagnostics.AssertFail("ItemVariance_ScaleRange: L above U");
        uint dwWidth = unchecked((uint)(long)((double)range.U - range.L));
        return (float)(dwWidth * (double)fScale);
    }

    // ItemVariance_RandLow (sub_729280): the smallest of three rand() / 32767 draws.
    private float RandLow()
    {
        float fMin = 1.0f;
        for (int i = 3; i != 0; --i)
        {
            float fDraw = (float)(Rand() / 32767.0);
            if (fMin > fDraw)
                fMin = fDraw;
        }
        if (fMin > 1.0)
            Diagnostics.AssertFail("ItemVariance_RandLow: above 1");
        return fMin;
    }
}
