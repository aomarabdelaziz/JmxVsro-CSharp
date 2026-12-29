using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.Tests;

// The reference data of ServerCommon (ReferenceData.cpp, RefDataObj.cpp, RefDataTeleport.cpp, ...)
// built from in-memory rows: the slot builders the shard manager registers, their lookups and the
// derived fields.
internal static partial class ServerCommonTests
{
    // The message boxes, log lines and asserts of ServerCommon go to lists while the scope is open.
    private sealed class RefDiagScope : IDisposable
    {
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;
        private readonly Action<uint, string>? _oldLog = ServerCommonDiagnostics.LogHandler;
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;

        public readonly List<string> Boxes = [];
        public readonly List<(uint Flags, string Text)> Logs = [];
        public readonly List<string> Asserts = [];

        public RefDiagScope()
        {
            ServerCommonDiagnostics.MessageBoxHandler = Boxes.Add;
            ServerCommonDiagnostics.LogHandler = (f, t) => Logs.Add((f, t));
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
        }

        public void Dispose()
        {
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
            ServerCommonDiagnostics.LogHandler = _oldLog;
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
        }
    }

    internal static DBCell RI(long n) => new() { Int = n };
    internal static DBCell RS(string s) => new() { Text = s };
    internal static DBCell RF(double f) => new() { Real = f };
    internal static DBCell RT(DateTime t) => new() { Time = DBTimestamp.FromDateTime(t) };

    internal static RefTableEntry RefEntry(RefTableSlot slot, params DBRow[] rows)
    {
        DBTable table = new();
        Check(table.Open(RefTables.Get(slot)!, null), "open " + slot);
        return new RefTableEntry(table, rows);
    }

    // The 124 slots of RegisterRefTables with the given entries.
    internal static List<RefTableEntry?> RefSlots(params (RefTableSlot Slot, RefTableEntry Entry)[] entries)
    {
        List<RefTableEntry?> list = [.. new RefTableEntry?[RefTables.SlotCount]];
        foreach ((RefTableSlot slot, RefTableEntry entry) in entries)
            list[(int)slot] = entry;
        return list;
    }

    internal static DBRow ClimateRow(int nID, byte btWeather) =>
        DBRow.FromValues(RI(nID), RI(btWeather), RI(2), RI(3), RI(4), RI(500), RI(60), RI(5), RI(6), RI(7), RI(8), RI(9), RI(10));

    public static void ReferenceTypeIDPacking()
    {
        // bit 0 CashItem, 1 Bionic, 2-4 TID1, 5-6 TID2, 7-10 TID3, 11-15 TID4.
        Check(RefTypeID.Pack(0, 1, 1, 2, 1, 0) == 0x0C6, "monster 1/2/1");
        Check(RefTypeID.Pack(0, 0, 3, 1, 6, 2) == 0x132C, "sword 3/1/6/2 (4908 = 'sword' of the magic options)");
        Check(RefTypeID.Pack(1, 0, 3, 3, 1, 1) == 0x08ED, "cash item");
        Check(RefTypeID.Is(0x0C6, 1, 1, 2, 1) && !RefTypeID.Is(0x0C6, 0, 1), "RefTypeID_Is");
        Check(RefTypeID.IsSwordWeaponType(0x132C) && !RefTypeID.IsStaffWeaponType(0x132C), "sword / staff");
        Check(RefTypeID.IsClass0C(0x132C) && !RefTypeID.IsClass0C(0x0C6), "RefObj_TypeIdIsClass0C");
        Check(RefTypeID.IsMonster(0x0C6), "monster");
        uint dw = RefTypeID.PackTypeID(0, [17, 1, 2, 3, 4, 5]);
        Check(dw == (1u | (1u << 6) | (2u << 10) | (3u << 15) | (4u << 20) | (5u << 26)), "RefObj_PackTypeID");
    }

    public static void ReferenceBuildAllTablesSkipsEmpty()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate)),
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld,
                DBRow.FromValues(RI(1), RS("WORLD_A"), RI(0), RI(1), RI(2), RI(0), RI(0), RI(0), RI(0), RI(0), RS("CFG")))));
        Check(data.BuildAllTables(tables), "build with an empty table");
        Check(diag.Logs.Count == 1 && diag.Logs[0].Flags == 0x2000000
              && diag.Logs[0].Text == "!!! there is no record in this[_REFCLIMATE] table !!!", "empty table log");
        Check(data.Climates.Count == 0 && data.FindGameWorld(1) != null, "the other tables are built");

        // The first failing table stops the build with a message box.
        ReferenceData data2 = new();
        tables = RefSlots((RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(1, 1), ClimateRow(1, 2))));
        Check(!data2.BuildAllTables(tables), "duplicate climate fails");
        Check(diag.Boxes.Contains("!!! failed to build reference data from this[_REFCLIMATE] table"), "failure box");
    }

    // SM-020: a silk price (kind 2) beside another price that costs something.
    public static void ReferencePriceSuits()
    {
        Check(RefPrice.HasOnlyAllowedCurrencies(0) && RefPrice.HasOnlyAllowedCurrencies(0b0001) && RefPrice.HasOnlyAllowedCurrencies(0b0110)
              && !RefPrice.HasOnlyAllowedCurrencies(0b0011), "silk prices stand alone");
        RefPrice price = new();
        price.SetCost(0, 0);
        price.SetCost(1, 25);
        Check(price.Mask == 0b0011 && price.GetChargedMask() == 0b0010, "a gold price of 0 is not charged");
    }

    public static void ReferenceClimates()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots((RefTableSlot.Climate,
            RefEntry(RefTableSlot.Climate, ClimateRow(7, 2), ClimateRow(0, 9), ClimateRow(3, 1))))), "build");
        Check(data.Climates.Count == 2, "ID 0 dropped");
        Check(string.Join(",", data.Climates.Keys) == "3,7", "climates in ID order");
        RefClimate climate = data.FindClimate(7)!;
        Check(climate.InitialWeather == 2 && climate.Duration == 500 && climate.DurationVariance == 60 && climate.ProbRain == 10, "climate columns");
        Check(data.FindClimate(5) == null, "unknown climate");
    }

    internal static DBRow RegionRow(int nID, string strContinent, string strArea, int nClimate, params int[] anLinked)
    {
        List<DBCell> cells = [RI(nID), RI(1), RI(2), RS(strContinent), RS(strArea), RI(0), RI(nClimate), RI(100), RI(0), RI(0), RS("xxx")];
        for (int i = 0; i < 10; ++i)
            cells.Add(RI(i < anLinked.Length ? anLinked[i] : 0));
        return DBRow.FromValues([.. cells]);
    }

    public static void ReferenceRegionsAndAssocServers()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.Climate, RefEntry(RefTableSlot.Climate, ClimateRow(2, 1))),
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer,
                DBRow.FromValues(RS("CHINA"), RI(1)), DBRow.FromValues(RS("FORT_JA_AREA"), RI(1)),
                DBRow.FromValues(RS("NOWHERE"), RI(0)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region,
                RegionRow(25000, "china", "JANGAN", 2, 25001, 99),
                RegionRow(25001, "CHINA", "JANGAN_E", 0, 25000),
                RegionRow(25002, "NOWHERE", "NONE", 0))));
        Check(data.BuildAllTables(tables), "build");
        Check(data.RegionBindAssocServers.Count == 2, "rows without AssocServer dropped");
        Check(data.FindAssocServerByAreaName("china") == 1, "assoc server, case ignored");
        RefRegion region = data.FindRegion(25000)!;
        Check(region.AssocServer == 1 && region.AreaName == "JANGAN" && region.Climate == data.FindClimate(2), "region columns");
        Check(region.LinkedRegions[0] == data.FindRegion(25001) && region.LinkedRegions[1] == null, "linked regions");
        Check(data.FindRegion(25002) == null, "region without AssocServer dropped");
        Check(data.GetRegionName(25001) == "JANGAN_E" && data.GetRegionName(1) == "Unknown Region", "RefData_GetRegionName");

        // A fortress area whose AssocServer differs from its region fails.
        ReferenceData data2 = new();
        tables = RefSlots((RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer,
            DBRow.FromValues(RS("CHINA"), RI(1)), DBRow.FromValues(RS("FORT_JA_AREA"), RI(2)))));
        Check(!data2.BuildAllTables(tables), "fortress mismatch fails");
        Check(diag.Boxes.Exists(b => b.Contains("The un-matched values between 'FORT_JA_AREA' (2) and 'CHINA' (1) makes server unstable", StringComparison.Ordinal)),
            "fortress mismatch box");
    }

    internal static DBRow GameWorldRow(int nID, string strCode, string strConfig) =>
        DBRow.FromValues(RI(nID), RS(strCode), RI(1), RI(10), RI(32), RI(1), RI(2), RI(3), RI(3600), RI(60), RS(strConfig));

    public static void ReferenceGameWorlds()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.GameWorld, RefEntry(RefTableSlot.GameWorld,
                GameWorldRow(5, "INS_TEMPLE_SETH", "TEMPLE"), GameWorldRow(2, "INS_TEMPLE_SETH", "OTHER"),
                GameWorldRow(3, "BATTLE_ARENA", "ARENA"))),
            (RefTableSlot.InstanceWorldRegion, RefEntry(RefTableSlot.InstanceWorldRegion,
                DBRow.FromValues(RI(5), RI(-32000)), DBRow.FromValues(RI(0), RI(1)))),
            (RefTableSlot.InstanceWorldStartPos, RefEntry(RefTableSlot.InstanceWorldStartPos,
                DBRow.FromValues(RI(5), RI(-32000), RI(100), RI(0), RI(200), RI(1)))),
            (RefTableSlot.GameWorldConfig, RefEntry(RefTableSlot.GameWorldConfig,
                DBRow.FromValues(RI(1), RI(1), RS("TEMPLE"), RS("DISAPPEAR"), RS("60"), RS("INT32")),
                DBRow.FromValues(RI(0), RI(2), RS("TEMPLE"), RS("SKIPPED"), RS("1"), RS("INT32")),
                DBRow.FromValues(RI(1), RI(3), RS("TEMPLE"), RS("OTHER"), RS("2"), RS("INT32")))));
        Check(data.BuildAllTables(tables), "build");
        Check(string.Join(",", data.GameWorlds.Keys) == "2,3,5", "game worlds in ID order");
        Check(data.FindGameWorldByCodeName("INS_TEMPLE_SETH")!.ID == 2, "code name index: the lowest ID of a name");
        Check(data.FindGameWorldByCodeName("ins_temple_seth") == null, "code name index is case-sensitive");
        RefGameWorld world = data.FindGameWorld(3)!;
        Check(world.WorldMaxUserCount == 32 && world.WorldDurationTime == 3600 && world.ConfigGroupCodeName128 == "ARENA", "game world columns");
        Check(data.InstanceWorldRegions.Count == 1 && data.InstanceWorldRegions[0].RegionID == -32000, "instance regions without WorldID dropped");
        Check(data.InstanceWorldStartPositions.Count == 1 && data.InstanceWorldStartPositions[0].PosZ == 200, "start positions");
        IReadOnlyList<RefGameWorldConfig> configs = data.FindGameWorldConfigs("TEMPLE");
        Check(configs.Count == 2 && configs[0].ValueCodeName128 == "DISAPPEAR" && configs[1].ValueCodeName128 == "OTHER", "configs of a group, out of service dropped");
        Check(data.FindGameWorldConfigs("NONE").Count == 0, "unknown config group");
    }

    private static DBRow ServerEventRow(int nService, int nID, DateTime end) =>
        DBRow.FromValues(RI(nService), RI(nID), RI(1), RI(2), RS("EVENT"), RT(end.AddDays(-10)), RT(end),
                         RI(3), RI(4), RI(5), RI(99), RI(6), RI(7), RI(8));

    private static DBRow ServerEventRewardRow(int nID, int nEventID, int nType) =>
        DBRow.FromValues(RI(1), RI(nID), RI(nEventID), RI(10), RI(11), RI(nType), RI(12));

    public static void ReferenceServerEvents()
    {
        using RefDiagScope diag = new();
        DateTime now = new(2026, 6, 1, 12, 0, 0);
        ReferenceData data = new() { LocalNow = () => now };
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.ServerEvent, RefEntry(RefTableSlot.ServerEvent,
                ServerEventRow(1, 10, now.AddDays(1)),
                ServerEventRow(1, 11, now.AddSeconds(-1)),
                ServerEventRow(0, 12, now.AddDays(1)),
                ServerEventRow(1, 13, now))),
            (RefTableSlot.ServerEventReward, RefEntry(RefTableSlot.ServerEventReward,
                ServerEventRewardRow(100, 10, RefServerEventReward.TypeExpUpForPlayers),
                ServerEventRewardRow(101, 10, RefServerEventReward.TypeSpawnMonster),
                ServerEventRewardRow(102, 13, RefServerEventReward.TypePlain),
                ServerEventRewardRow(103, 11, RefServerEventReward.TypePlain),
                ServerEventRewardRow(99, 10, RefServerEventReward.TypePlain))),
            (RefTableSlot.ServerEventReward_ExpUPForPlayers, RefEntry(RefTableSlot.ServerEventReward_ExpUPForPlayers,
                DBRow.FromValues(RI(100), RI(7), RI(150), RI(25)),
                DBRow.FromValues(RI(555), RI(7), RI(1), RI(1)))),
            (RefTableSlot.ServerEventReward_SpawnMonster, RefEntry(RefTableSlot.ServerEventReward_SpawnMonster,
                DBRow.FromValues(RI(101), RI(0x10005), RF(1.5), RF(2.5), RF(-3.5)))));
        Check(data.BuildAllTables(tables), "build");
        Check(string.Join(",", data.ServerEvents.Keys) == "10,13", "out of service and ended events dropped (an end of now is kept)");
        RefServerEvent ev = data.FindServerEvent(10)!;
        Check(ev.Str10 == "EVENT" && ev.W4E == 5 && ev.B50 == 6 && ev.Dw54 == 7 && ev.B58 == 8, "server event columns (one dropped column)");
        Check(data.FindServerEventReward(103) == null, "reward of an ended event skipped");
        var exp = data.FindServerEventReward(100) as RefServerEventRewardExpUpForPlayers;
        Check(exp != null && exp.Dw18 == 7 && exp.Rate1 == 1.0f && exp.Rate2 == 0.25f && exp.ServerEventID == 10, "exp up: rates clamped to [0, 1]");
        var spawn = data.FindServerEventReward(101) as RefServerEventRewardSpawnMonster;
        Check(spawn != null && spawn.W18 == 5 && spawn.PosX == 1.5f && spawn.PosZ == -3.5f, "spawn monster: DWORD kept as WORD, position");
        RefServerEventReward? plain = data.FindServerEventReward(102);
        Check(plain != null && plain.GetType() == typeof(RefServerEventReward) && plain.B16 == 12, "plain reward");
        Check(string.Join(",", data.GetServerEventRewardIDs(10)) == "100,101,99", "rewards of an event in table order");
        Check(data.GetServerEventRewardIDs(77).Count == 0, "no rewards");

        // An unknown reward type fails the build.
        ReferenceData data2 = new() { LocalNow = () => now };
        tables = RefSlots(
            (RefTableSlot.ServerEvent, RefEntry(RefTableSlot.ServerEvent, ServerEventRow(1, 10, now.AddDays(1)))),
            (RefTableSlot.ServerEventReward, RefEntry(RefTableSlot.ServerEventReward, ServerEventRewardRow(1, 10, 9))));
        Check(!data2.BuildAllTables(tables), "unknown reward type fails");
    }

    private static DBRow RentRow(int nService, string strKey, int nItem, int nFlags, int nCount, params int[] anValue)
    {
        List<DBCell> cells = [RI(nService), RS(strKey), RI(nItem), RI(1), RI(2), RI(nFlags),
                              RT(new DateTime(2026, 1, 1)), RT(new DateTime(2027, 1, 1)), RI(nCount)];
        for (int i = 0; i < 5; ++i)
            cells.Add(RI(i < anValue.Length ? anValue[i] : 0));
        return DBRow.FromValues([.. cells]);
    }

    public static void ReferenceRentItems()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<RefTableEntry?> tables = RefSlots((RefTableSlot.RentItem, RefEntry(RefTableSlot.RentItem,
            RentRow(1, "RENT_ONE", 100, 2, 1, 7),
            RentRow(1, "RENT_THREE", 101, 2, 3, 10, 20, 30, 40),
            RentRow(1, "RENT_NONE", 102, 0, 0),
            RentRow(0, "RENT_OFF", 103, 2, 0),
            RentRow(1, "RENT_ONE", 104, 0, 0))));
        Check(data.BuildAllTables(tables), "build");
        RefRentItem one = data.FindRentItem("RENT_ONE")!;
        Check(one.RefItemID == 100 && one.B04 == 1 && one.B05 == 2 && one.Flags == 2 && one.Ts1C.Year == 2027, "rent columns (first row of a key)");
        Check(one.Values.Count == 1 && one.PickValue() == 7 && !one.HasNoValueList(), "the sole value");
        RefRentItem three = data.FindRentItem("RENT_THREE")!;
        Check(three.Values.Count == 3, "count values kept");
        for (int i = 0; i < 20; ++i)
        {
            uint dw = three.PickValue();
            Check(dw is 10 or 20 or 30, "a random value of the list");
        }
        RefRentItem none = data.FindRentItem("RENT_NONE")!;
        Check(none.HasNoValueList() && none.PickValue() == 0, "no value list");
        Check(data.FindRentItem("RENT_OFF") == null && data.FindRentItem("rent_one") == null, "out of service / case-sensitive");

        // A row in service with a bad count fails the build.
        ReferenceData data2 = new();
        tables = RefSlots((RefTableSlot.RentItem, RefEntry(RefTableSlot.RentItem, RentRow(1, "BAD", 1, 2, 6))));
        Check(!data2.BuildAllTables(tables), "bad value count fails");
    }

    // A _RefObjCommon row (58 columns).
    private static DBRow ObjCommonRow(int nID, string strCode, byte btBionic, byte btTID1, byte btTID2, byte btTID3, byte btTID4,
                                      int nLink, byte btCountry = 0, byte btCanTrade = 1, string strOrg = "xxx",
                                      string strAssocFile1 = "xxx", int nRegion = 0)
    {
        List<DBCell> cells =
        [
            RI(1), RI(nID), RS(strCode), RS(strCode + "_NAME"), RS(strOrg), RS("SN_" + strCode), RS("xxx"),
            RI(0), RI(btBionic), RI(btTID1), RI(btTID2), RI(btTID3), RI(btTID4),
            RI(2500), RI(btCountry), RI(0),
            RI(btCanTrade), RI(1), RI(1), RI(0x80), RI(1), RI(1), RI(0), RI(0), RI(1), RI(0),
            RI(1000), RI(1), RI(2), RI(3), RI(4), RI(500),
            RI(1), RI(10), RI(-1), RI(0), RI(-1), RI(0), RI(-1), RI(0),
            RI(0), RI(nRegion), RI(0), RI(0), RI(0), RI(0), RI(10), RI(20), RI(100), RI(5), RI(6), RI(0),
            RS("obj.bsr"), RS("drop.bsr"), RS("icon.ddj"), RS(strAssocFile1), RS("xxx"),
            RI(nLink),
        ];
        return DBRow.FromValues([.. cells]);
    }

    // A _RefObjChar row.
    private static DBRow ObjCharRow(int nID, byte btLvl, byte btGender, int nExp, byte btKnockdown)
    {
        List<DBCell> cells = [RI(nID), RI(btLvl), RI(btGender), RI(1000), RI(500)];
        for (int i = 0; i < 32; ++i)
            cells.Add(RI(i));
        cells.AddRange([RI(0), RI(1), RI(2), RI(3), RI(4), RI(1), RI(0), RI(100), RI(2), RI(1001),
                        RI(10), RI(11), RI(12), RI(13), RI(14), RI(15), RI(16), RI(17), RI(nExp), RI(3), RI(btKnockdown), RI(0)]);
        for (int i = 0; i < 10; ++i)
            cells.Add(RI(i == 0 ? 33 : 0));
        cells.Add(RI(0)); // TextureType
        for (int i = 0; i < 10; ++i)
            cells.Add(RI(0));
        cells.Add(RI(77));
        return DBRow.FromValues([.. cells]);
    }

    // A _RefObjItem row (105 columns).
    private static DBRow ObjItemRow(int nID, byte btReqGender, byte btItemClass, string strDesc1)
    {
        List<DBCell> cells = [RI(nID), RI(1), RI(btReqGender), RI(10), RI(20), RI(btItemClass), RI(0)];
        cells.AddRange([RF(10), RF(20)]);                       // Dur
        for (int i = 0; i < 21; ++i)
            cells.Add(RF(i == 19 ? 3000 : 0));                  // PD .. MDInt (MDInt_L 3000)
        cells.AddRange([RI(0), RI(1), RI(2), RI(3), RI(4), RI(5), RI(3), RI(1), RI(6)]);
        for (int i = 0; i < 23; ++i)
            cells.Add(RF(0));
        for (int i = 0; i < 20; ++i)
        {
            cells.Add(RI(i == 0 ? 3000 : 0));
            cells.Add(RS(i == 0 ? strDesc1 : "xxx"));
        }
        cells.AddRange([RI(3), RI(0), RI(0)]);
        return DBRow.FromValues([.. cells]);
    }

    private static DBRow TeleportRow(int nID, string strCode, int nAssocObj, int nCanBringCOS) =>
        DBRow.FromValues(RI(1), RI(nID), RS(strCode), RS(strCode + "_NAME"), RI(nAssocObj), RS("ZONE"), RI(25000),
                         RI(100), RI(-50), RI(200), RI(30), RI(1), RI(1), RI(1), RI(nCanBringCOS), RI(0));

    private static DBRow TeleLinkRow(int nOwner, int nTarget, int nFee)
    {
        List<DBCell> cells = [RI(1), RI(nOwner), RI(nTarget), RI(nFee), RI(1), RI(2), RI(3)];
        for (int i = 0; i < 5; ++i)
        {
            cells.Add(RI(i == 1 ? 9 : 0));
            cells.Add(RI(i == 1 ? 100 : 0));
            cells.Add(RI(0));
        }
        return DBRow.FromValues([.. cells]);
    }

    public static void ReferenceObjects()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<DBCell> dropCells = [RI(1), RI(20), RI(1), RI(0), RI(1), RI(2), RF(0.5)];
        for (int i = 0; i < 9; ++i)
            dropCells.AddRange([RI(0), RI(0)]);
        dropCells.Add(RS("xxx"));
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.RegionBindAssocServer, RefEntry(RefTableSlot.RegionBindAssocServer, DBRow.FromValues(RS("CHINA"), RI(1)))),
            (RefTableSlot.Region, RefEntry(RefTableSlot.Region, RegionRow(25000, "CHINA", "JANGAN", 0))),
            (RefTableSlot.ObjCommon, RefEntry(RefTableSlot.ObjCommon,
                ObjCommonRow(1, "MOB_CH_TIGER", 1, 1, 2, 1, 0, 100, strAssocFile1: "x GP:25"),
                ObjCommonRow(2, "MOB_HUNTER_A", 1, 1, 2, 1, 3, 101),
                ObjCommonRow(3, "STORE_CH_GATE", 0, 4, 1, 0, 0, 300, nRegion: 25000),
                ObjCommonRow(10, "CHAR_CH_MAN_ADVENTURER", 1, 1, 1, 0, 0, 102),
                ObjCommonRow(20, "ITEM_CH_SWORD_01_A", 0, 3, 1, 6, 2, 200, strOrg: "ITEM_CH_SWORD_BASE"),
                ObjCommonRow(21, "ITEM_CH_SWORD_BASE", 0, 3, 1, 6, 2, 201, btCanTrade: 0),
                ObjCommonRow(22, "ITEM_ETC_E_SPECIAL", 0, 3, 3, 8, 0, 202))),
            (RefTableSlot.ObjItem, RefEntry(RefTableSlot.ObjItem,
                ObjItemRow(200, 2, 1, "cooltime:0x10"), ObjItemRow(201, 2, 4, "xxx"), ObjItemRow(202, 2, 1, "xxx"))),
            (RefTableSlot.ObjChar, RefEntry(RefTableSlot.ObjChar,
                ObjCharRow(100, 5, 0, 120, 1), ObjCharRow(101, 7, 0, 140, 0), ObjCharRow(102, 1, 1, 0, 0))),
            (RefTableSlot.ObjStruct, RefEntry(RefTableSlot.ObjStruct, DBRow.FromValues(RI(300), RI(0)))),
            (RefTableSlot.Teleport, RefEntry(RefTableSlot.Teleport,
                TeleportRow(1, "GATE_CH", 3, 1), TeleportRow(2, "GATE_WC", 0, 0))),
            (RefTableSlot.TeleLink, RefEntry(RefTableSlot.TeleLink, TeleLinkRow(1, 2, 5000), TeleLinkRow(1, 99, 1))),
            (RefTableSlot.CharGenData, RefEntry(RefTableSlot.CharGenData,
                DBRow.FromValues(RI(1), RI(10)), DBRow.FromValues(RI(1), RI(20)), DBRow.FromValues(RI(1), RI(12345)))),
            (RefTableSlot.Monster_AssignedItemDrop, RefEntry(RefTableSlot.Monster_AssignedItemDrop, DBRow.FromValues([.. dropCells]))),
            (RefTableSlot.CustomizingReservedItemDropForMonster, RefEntry(RefTableSlot.CustomizingReservedItemDropForMonster,
                DBRow.FromValues(RI(1), RI(2), RI(4), RI(3), RI(10), RI(11), RI(12), RI(13), RI(14)))));
        Check(data.BuildAllTables(tables), "build");

        // RefObjCommon / RefObjChar.
        var tiger = data.FindRefObj(1) as RefObjChar;
        Check(tiger != null && tiger.CodeName128 == "MOB_CH_TIGER" && tiger.TypeID == RefTypeID.Pack(0, 1, 1, 2, 1, 0), "monster object and TypeID");
        Check(tiger!.Lvl == 5 && tiger.ExpToGive == 120 && tiger.MaxHP == 1000 && tiger.KORecoverTime == 3000, "char row, KO_RecoverTime 3000 with Knockdown");
        Check(tiger.DecayTime == 2.5f && tiger.GP == 25 && tiger.OrgObjCodeName128.Length == 0 && tiger.DescStrID128.Length == 0, "decay, GP, xxx -> empty");
        Check(tiger.Flags == (RefObjFlags.CanTrade | RefObjFlags.CanSell | RefObjFlags.CanBorrow80 | RefObjFlags.CanDrop
                              | RefObjFlags.CanPick | RefObjFlags.CanUse | RefObjFlags.CanBeVehicle), "flags");
        Check(tiger.HasDefaultSkill && tiger.DefaultSkill[0] == 33 && tiger.N3FC == 77 && tiger.Resist[31] == 31, "default skills and the last column");
        Check(tiger.CanStore == (ushort)((4 * (1 | (4 << 9))) | ((32 * (2 | (4 * 3))) & 0x7FF)), "CanStore packing");
        Check(tiger.SpecialFlag2 == 0 && tiger.ReqLevel[0] == new RefObjReqLevel(1, 10), "special flags, ReqLevel");
        Check(data.MonstersByLevel[4].Count == 1 && data.MonstersByLevel[4][0] == tiger, "monster by level");
        Check(data.HunterMonsters[0][6].Count == 1 && data.HunterMonsters[0][6][0].ID == 2, "hunter by kind and level");

        // RefObjItem.
        var sword = data.FindRefObj(20) as RefObjItem;
        Check(sword != null && sword.ReqGender == 2 && sword.ItemClass == 1 && sword.Dur == new RefObjItemRange(10, 20, 0), "item row");
        Check(sword!.MDInt.L == 3.0f && sword.Range == 6 && sword.AmmoTID4[4] == 5, "item permill range and columns");
        Check(sword.CoolTimeID == 0x10 && sword.CoolTime == 3000 && sword.MaxMagicOptCount == 3, "cooltime parameter");
        Check(sword.OrgObjID == 21, "OrgObjID of the same TID1 / TID2");
        Check(data.SpecialItemIDs.Contains(22) && !data.SpecialItemIDs.Contains(20), "special item IDs");
        Check(data.GetEventItems(0, 0).Count == 1 && data.GetEventItems(0, 0)[0] == sword, "event items: tradable equipment of Rarity 0");

        // Structures, the objects built in code.
        var gate = data.FindRefObj(3) as RefObjStruct;
        Check(gate != null && gate.Region == data.FindRegion(25000) && data.FindRegion(25000)!.Structs[0] == gate, "structure in its region");
        RefObjCommon dummy = data.FindRefObj(-1)!;
        Check(dummy is RefObjDummy && dummy.CodeName128 == "DUMMY_OBJECT" && dummy.TypeID == 84 && dummy.Country == 3
              && dummy.Price == gate!.Price && data.FindRefObjByCodeName("DUMMY_OBJECT") == dummy, "DUMMY_OBJECT");
        Check(data.FindRefObj(-2) is RefObjEventDaemon && data.GetObjectCodeName(-2) == "EVENT_DAEMON", "EVENT_DAEMON");
        Check(data.GetObjectCodeName(12345) == "Unknown Object", "RefData_GetObjectCodeName");

        // Teleports.
        RefTeleport teleport = data.FindTeleportByCodeName("GATE_CH")!;
        Check(teleport.AssocRefObj == gate && gate!.Teleport == teleport && teleport.GenRegion == data.FindRegion(25000), "teleport links");
        Check(string.Join(",", gate!.TeleportFlags) == "7,8,9", "teleport flags 7, 9 and 8 (CanBringCOS with a link)");
        Check(teleport.Links.Count == 1 && teleport.FindLink(2)!.Fee == 5000 && teleport.Links[0].Restricts.Count == 1
              && teleport.Links[0].Restricts[0] == new RefTeleLinkRestrict(9, 100, 0), "telelink (unknown target dropped)");
        Check(teleport.GenPosY == -50 && teleport.GenWorldID == 1, "teleport columns");

        // CharGen.
        Check(data.CharGen.ObjIDs.Count == 2 && data.CharGen.Races[0].Genders[1].CharObjIDs[0] == 10, "char gen: unknown object skipped");
        Check(data.CharGen.Races[0].Genders[0].ItemObjIDs[0] == 20 && data.CharGen.Races[0].Genders[1].ItemObjIDs[0] == 20, "item of both genders");
        Check(data.CharGen.ValidateNewCharacter(10, [20, 0, 0, 0]) && !data.CharGen.ValidateNewCharacter(10, [21, 0, 0, 0]), "ValidateNewCharacter");
        Check(diag.Logs.Exists(l => l.Text == "[CRefCharGen::AddEntry] There is no Refobj like this or Service is 0 (ObjID : 12345)"), "char gen log");

        // Drops of slots 0x56 / 0x57.
        Check(tiger.AssignedItemDrops.Count == 1 && tiger.AssignedItemDrops[0].RefItemID == 20 && tiger.AssignedItemDrops[0].RentItem == null
              && tiger.AssignedItemDrops[0].DropRatio == 0.5f, "assigned item drop");
        Check(tiger.CustomizingReservedItemDrops[3].Count == 1 && tiger.CustomizingReservedItemDrops[3][0].Dw0C[4] == 14, "customizing drop of group 3");
    }

    private static DBRow MagicOptRow(int nID, string strName, int nMLevel, int nCode, string strAvail)
    {
        List<DBCell> cells = [RI(1), RI(nID), RS(strName), RS("+"), RI(nMLevel), RF(0.5), RI(3)];
        for (int i = 0; i < 16; ++i)
            cells.Add(RI(i switch { 0 => nCode, 1 => 0x00010002, 2 => 0x00030000, 9 => 42, _ => 0 }));
        for (int i = 0; i < 6; ++i)
            cells.Add(RI(0));
        for (int i = 0; i < 10; ++i)
        {
            cells.Add(RS(i == 0 ? strAvail : "xxx"));
            cells.Add(RI(0));
        }
        return DBRow.FromValues([.. cells]);
    }

    public static void ReferenceMagicOpt()
    {
        using RefDiagScope diag = new();
        List<DBRow> rows = [MagicOptRow(1, "MATTR_STR", 1, 0x737472, "weapon"), MagicOptRow(2, "MATTR_STR", 2, 0x737472, "armor")];
        for (int i = 3; i <= 0x44; ++i)
            rows.Add(MagicOptRow(i, "MATTR_R" + i, 1, 0x687061, "ring"));
        ReferenceData data = new();
        Check(data.BuildAllTables(RefSlots((RefTableSlot.MagicOpt, RefEntry(RefTableSlot.MagicOpt, [.. rows])))), "build");
        RefMagicOptGroupByName group = data.MagicOpt.FindMagicOptByCodeName("mattr_str")!;
        Check(group.Levels.Count == 2 && group.ParamCode == 0x737472 && !group.NoPlus && group.Param10 == 42, "group by name");
        RefMagicOptFunc desc = data.MagicOpt.FindMagicOption(2, out uint dwMLevel)!;
        Check(desc is RefMagicOptSixValues six && string.Join(",", six.Values) == "1,2,3" && dwMLevel == 2, "six values descriptor");
        Check(desc.GetMin() == 1 && desc.GetMax() == 3 && group.IsValueInRange(3, 2) && !group.IsValueInRange(4, 2), "range");
        RefMagicOptLevel level = data.MagicOpt.FindMagicOptLevelEntry(1)!;
        Check(level.Prob == 500000 && level.Weight == 3 && level.AvailItems.Count == 1 && level.AvailItems[0].TypeID == 812, "level and avail items");
        Check(data.MagicOpt.FindMagicOptLevelEntry(3)!.Desc is RefMagicOptSingleRange, "range descriptor");
        Check(data.MagicOpt.Groups.Count == 0x44 - 1, "groups");

        // An old table (fewer than 0x44 rows) fails the build.
        ReferenceData data2 = new();
        Check(!data2.BuildAllTables(RefSlots((RefTableSlot.MagicOpt, RefEntry(RefTableSlot.MagicOpt, rows[0], rows[1])))), "old table fails");
        Check(diag.Boxes.Contains("ssiba crazy DOWOOL copy newest magic option table!!!!")
              && diag.Logs.Exists(l => l.Flags == 0x2000000 && l.Text == "ssiba crazy DOWOOL copy newest magic option table!!!!"), "old table box and log");
    }
}
