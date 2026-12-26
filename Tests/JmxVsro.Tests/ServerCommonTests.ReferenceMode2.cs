using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The mode-2 (game server) reference tables of ServerCommon built from in-memory rows: gacha,
// HWAN levels, default quests, and the game server table lists.
internal static partial class ServerCommonTests
{
    public static void ReferenceGachaFreeParam()
    {
        using RefDiagScope diag = new();
        Check(GachaFreeParam.PackFourCC("intv") == 0x696E7476 && GachaFreeParam.PackFourCC("a") == 0x61, "PackFourCC right aligned");

        GachaFreeParamEntry m = GachaFreeParam.ParseToken("M:intv,3,42");
        Check(m.Valid && m.Type == GachaFreeParamType.MagicOption && m.Code == 0x696E7476 && m.Level == 3 && m.Value == 42, "M token");
        GachaFreeParamEntry d = GachaFreeParam.ParseToken("D:15");
        Check(d.Type == GachaFreeParamType.Durability && d.Value == 15, "D token");
        Check(diag.Asserts.Count == 0, "no asserts on valid tokens");

        GachaFreeParam free = new();
        free.Parse("no marker <D:1>");
        Check(free.Entries.Count == 0, "no [BIIV]: nothing parsed");
        free.Parse("[BIIV]<D:5><O:2><D:7><M:str,1,3>");
        Check(free.Entries.Count == 3 && free.Entries[1].Type == GachaFreeParamType.OptLevel && free.Entries[2].Code == GachaFreeParam.PackFourCC("str"),
              "parts in order, the duplicate D dropped");
        Check(diag.Asserts.Count == 1, "the duplicate asserts");
    }

    private static DBRow GachaItemRow(int nSet, int nItem, int nWeight, int nWinKey) =>
        DBRow.FromValues(RI(1), RI(nSet), RI(nItem), RI(nWeight), RI(1), RI(nWinKey), RI(0),
                         RI(0), RS("xxx"), RI(0), RS("xxx"), RI(0), RS("xxx"), RI(0), RS("xxx"));

    public static void ReferenceGachaSets()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.ObjCommon, RefEntry(RefTableSlot.ObjCommon, ObjCommonRow(22, "ITEM_ETC_E_SPECIAL", 0, 3, 3, 8, 0, 202))),
            (RefTableSlot.ObjItem, RefEntry(RefTableSlot.ObjItem, ObjItemRow(202, 2, 1, "xxx"))),
            (RefTableSlot.GachaNpcMap, RefEntry(RefTableSlot.GachaNpcMap, DBRow.FromValues(RI(1), RI(500), RI(10), RI(20)))),
            (RefTableSlot.GachaCode, RefEntry(RefTableSlot.GachaCode,
                DBRow.FromValues(RS("WIN"), RI(10)), DBRow.FromValues(RS("lose"), RI(20)))),
            (RefTableSlot.GachaItemSet, RefEntry(RefTableSlot.GachaItemSet,
                GachaItemRow(10, 22, 0, 7), GachaItemRow(10, 22, 0, 9),
                GachaItemRow(20, 22, 1, 0), GachaItemRow(20, 22, 1, 0), GachaItemRow(20, 22, 2, 0),
                GachaItemRow(20, 999, 5, 0))));
        Check(data.BuildAllTables(tables), "build");

        RefGachaNpcMap? npc = data.FindGachaNpcMap(500);
        Check(npc != null && npc.SelectionGachaID == 10 && npc.WasteGachaID == 20, "NPC map");
        Check(data.FindGachaCode(10)!.IsWin && data.FindGachaCode(20)!.IsLose, "codes, case ignored");

        Check(data.FindWinReward(10, 7)?.WinKey == 7 && data.FindWinReward(10, 9) != null && data.FindWinReward(10, 8) == null, "WIN keys");
        Check(data.FindWinReward(20, 7) == null && data.RollLoseReward(10, 0) == null, "the other kind finds nothing");

        RefGachaItemSet? first = data.RollLoseReward(20, 0);
        RefGachaItemSet? second = data.RollLoseReward(20, 2501);
        RefGachaItemSet? third = data.RollLoseReward(20, 9999);
        Check(first != null && second != null && third != null && first != second && second != third, "LOSE rolls hit three rows");
        Check(data.RollLoseReward(20, 2500) == first && data.RollLoseReward(20, 5001) == third, "running totals 2500 / 5000 / 10000");
        Check(third!.Weight == 2, "the heaviest row last");
        Check(diag.Asserts.Exists(a => a.Contains("gacha item 999")), "the unknown object asserts and is dropped");
    }

    public static void ReferenceHwanAndDefaultQuest()
    {
        using RefDiagScope diag = new();
        ReferenceData data = new();
        List<RefTableEntry?> tables = RefSlots(
            (RefTableSlot.HWANLevel, RefEntry(RefTableSlot.HWANLevel,
                DBRow.FromValues(RI(1), RI(0), RI(0), RI(0), RI(0), RI(0), RI(0), RI(0), RI(0), RI(0), RI(0)),
                DBRow.FromValues(RI(1), RI(100), RI(5), RI(101), RI(6), RI(0), RI(0), RI(0), RI(0), RI(0), RI(0)))),
            (RefTableSlot.DefaultQuest, RefEntry(RefTableSlot.DefaultQuest,
                DBRow.FromValues(RI(1), RI(7), RI(2), RS("QNO_FIRST"), RI(3)),
                DBRow.FromValues(RI(0), RI(8), RI(2), RS("QNO_OFF"), RI(3)))));
        Check(data.BuildAllTables(tables), "build");

        Check(data.HwanLevels.Count == 2, "a level per row");
        var bonus = data.GetHwanBonus(1);
        Check(bonus != null && bonus.Contains((100u, (byte)5)) && bonus.Contains((101u, (byte)6)), "level 1 bonuses");
        Check(data.GetHwanBonus(5) == null && diag.Asserts.Count == 1, "a level out of range asserts");

        RefDefaultQuest? quest = data.FindDefaultQuest(7);
        Check(quest != null && quest.Name == "QNO_FIRST" && quest.B04 == 2 && quest.B05 == 3, "default quest");
        Check(data.FindDefaultQuest(8) == null, "out of service: dropped");
    }

    public static void GameServerShardDbLists()
    {
        Check(ShardTableLists.RefAll.Length == 122, "s_aRefAll size");
        Check(ShardTableLists.InstanceMode2.Length == 21, "mode-2 instance list size");

        ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.GameServerMode };
        Check(db.RegisterInstanceTables(), "register mode-2 instance tables");
        Check(db.GetTable(ShardTableSlot.Quot) != null && db.GetTable(ShardTableSlot.DeletedChar) == null, "mode-2 slot set, mode-1 slot empty");
    }
}
