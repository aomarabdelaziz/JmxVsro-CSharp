using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The character data loader of SR_GameServer (Phase 2, part 2, step b1): the statements of a
// login's load on a fake shard database, the data they fill and the failures.
internal static partial class GameServerTests
{
    // A shard database answered from memory: the rows of a select come from Rows (by the table
    // slot and the statement); every statement is recorded.
    private sealed class FakeShardQueries : IShardQueries
    {
        public readonly List<string> Statements = [];
        public readonly HashSet<ShardTableSlot> Missing = [];
        public Func<ShardTableSlot, string, IEnumerable<DBRecord>> Rows = (_, _) => [];
        public Func<ShardTableSlot, bool> Succeeds = _ => true;
        public int ProcResult;
        public long ProcReturn;

        public bool HasTable(ShardTableSlot slot) => !Missing.Contains(slot);
        public bool SelectCustom<T>(ShardTableSlot slot, string sql, List<T> list) where T : DBRecord => Fill(slot, sql, list);
        public bool SelectWhere<T>(ShardTableSlot slot, string clause, List<T> list) where T : DBRecord => Fill(slot, clause, list);
        public bool SelectByKey<T>(ShardTableSlot slot, List<T> list, params object[] keys) where T : DBRecord =>
            Fill(slot, "KEY " + string.Join(",", keys), list);
        public int CallWithReturnValue(string sql, bool bInt64, out long value)
        {
            Statements.Add("CALL " + sql);
            value = ProcReturn;
            return ProcResult;
        }
        public Func<string, int> ExecResult = _ => 0;
        public int Execute(string sql)
        {
            Statements.Add("EXEC " + sql);
            return ExecResult(sql);
        }
        public Func<string, (int Result, int Value)> StorageResult = _ => (0, 1);
        public int ExecuteWithReturnValue(string sql, out int value)
        {
            Statements.Add("STRG " + sql);
            (int nResult, value) = StorageResult(sql);
            return nResult;
        }
        public Func<string, IList<DBParam>, int> ParamsResult = (_, _) => 0;
        public int ExecuteWithParams(string sql, IList<DBParam> parameters)
        {
            Statements.Add("PARAMS " + sql);
            return ParamsResult(sql, parameters);
        }

        private bool Fill<T>(ShardTableSlot slot, string text, List<T> list) where T : DBRecord
        {
            Statements.Add($"{slot} {text}");
            if (!Succeeds(slot))
                return false;
            list.AddRange(Rows(slot, text).OfType<T>());
            return true;
        }
    }

    private const int LoadCharID = 42, LoadJID = 1234;

    private static readonly RefObjCommon SummonRef = new() { ID = 3000, CodeName128 = "ITEM_COS_P_HORSE", TypeID = RefTypeID.Pack(0, 0, 3, 2, 1, 1) };
    private static readonly RefObjCommon CubeRef = new() { ID = 3001, CodeName128 = "ITEM_MAGIC_CUBE", TypeID = RefTypeID.Pack(0, 0, 3, 2, 3, 1) };
    private static readonly RefObjChar PetRef = new() { ID = 3100, CodeName128 = "COS_P_BEAR", TypeID = RefTypeID.Pack(0, 1, 1, 2, 3, 3), InventorySize = 2 };

    // The rows of a character with a summon item (COS 7), a magic cube with a linked storage, an own
    // COS (5) with an inventory, a trader's trijob and the rest of the tables.
    private static FakeShardQueries LoaderDb()
    {
        InstanceItem summon = new() { ID64 = 900, RefItemID = 3000, Data = 7, RefObj = SummonRef };
        InstanceItem cube = new() { ID64 = 901, RefItemID = 3001, Data = 0xFF, RefObj = CubeRef };
        InstanceCOS own = new() { ID = 5, OwnerCharID = LoadCharID, RefCharID = 3100, State = 3, RefObj = PetRef };
        InstanceCOS summoned = new() { ID = 7, OwnerCharID = LoadCharID, RefCharID = 3100, State = 0, RefObj = PetRef };
        FakeShardQueries db = new();
        db.Rows = (slot, text) => slot switch
        {
            ShardTableSlot.PC => [new InstancePC { CharID = LoadCharID, CharName16 = "Loaded" }],
            ShardTableSlot.Inventory => [new InstanceInventory { Slot = 13 }, new InstanceInventory { Slot = 14 }],
            ShardTableSlot.InventoryForLinkedStorage => [new InstanceInventoryForLinkedStorage { Slot = 0 }],
            ShardTableSlot.InvCOS => [new InstanceInvCOS { Slot = 1 }],
            ShardTableSlot.Item when text.Contains("FROM _Inventory INV", StringComparison.Ordinal) => [summon, cube],
            ShardTableSlot.Item when text.Contains("_INVENTORYFORLINKEDSTORAGE", StringComparison.Ordinal) => [new InstanceItem { ID64 = 950 }],
            ShardTableSlot.Item when text.Contains("_InvCOS", StringComparison.Ordinal) => [new InstanceItem { ID64 = 960 }],
            ShardTableSlot.COS when text.StartsWith("SELECT * FROM _CHARCOS", StringComparison.Ordinal) => [own],
            ShardTableSlot.COS => [summoned],
            ShardTableSlot.Skill => [new InstanceSkill(), new InstanceSkill()],
            ShardTableSlot.SkillMastery => [new InstanceSkillMastery()],
            ShardTableSlot.StaticAvatar => [new InstanceStaticAvatar()],
            ShardTableSlot.CharTrijob => [new InstanceCharTrijob { CharID = LoadCharID, JobType = 1 }],
            ShardTableSlot.CharTrijobSafeTrade => [new InstanceCharTrijobSafeTrade()],
            ShardTableSlot.ChestInfo => [new InstanceChestInfo()],
            ShardTableSlot.BlockedWhispererEntity => [new InstanceBlockedWhispererEntity { OwnerID = LoadCharID, TargetName = "Pest" }],
            _ => [],
        };
        return db;
    }

    private static CharacterLoader Loader(FakeShardQueries db, List<int>? counts = null) =>
        new(db, new ReferenceData(), () => counts?.Add(1), () => new DateTime(2026, 12, 25, 9, 5, 7));

    public static void CharacterLoad()
    {
        using DiagScope diag = new();
        FakeShardQueries db = LoaderDb();
        List<int> counts = [];
        CharacterData data = new();
        Check(Loader(db, counts).LoadCharacter(LoadJID, LoadCharID, data), "loaded: " + string.Join(" | ", diag.Logs));
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));

        string[] expected =
        [
            "PC KEY 42",
            "CALL {?=CALL _DelExpiredRentItemInStorage (0, 42,'2026-12-25 9:5:7')}",
            "Inventory SELECT SLOT FROM _INVENTORY WHERE CharID=42 AND ItemID<>0 ORDER BY Slot ASC",
            "Item SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID=42 AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "BindingOptionWithItem SELECT BIND.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.CharID=42 AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "RentItemInfo SELECT R.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID=42 AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "CALL {?=CALL _DelExpiredRentItemInStorage (5, 42,'2026-12-25 9:5:7')}",
            "InventoryForAvatar SELECT SLOT FROM _INVENTORYFORAVATAR WHERE CharID=42 AND ItemID>0 ORDER BY Slot ASC",
            "COS SELECT * FROM _CHARCOS WHERE OWNERCHARID = 42 ORDER BY ID DESC",
            "COS WHERE ID = 7",
            "InventoryForLinkedStorage SELECT SLOT FROM _INVENTORYFORLINKEDSTORAGE WHERE LinkedItemID = 901 AND ItemID <> 0 AND ItemID IS NOT NULL ORDER BY SLOT ASC",
            "Item SELECT IT.* FROM _INVENTORYFORLINKEDSTORAGE INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t   WHERE INV.LinkedItemID=901 AND INV.ItemID<>0 AND INV.ItemID IS NOT NULL ORDER BY INV.Slot ASC",
            "CALL {?=CALL _DelExpiredRentItemInStorage (2, 5,'2026-12-25 9:5:7')}",
            "InvCOS SELECT SLOT FROM _INVCOS WHERE COSID=5 AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC",
            "Item SELECT IT.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.COSID=5 AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "BindingOptionWithItem SELECT BIND.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.COSID=5 AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "RentItemInfo SELECT R.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _RentItemInfo R ON IT.ID64=R.nItemDBID \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE INV.COSID=5 AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC",
            "TimedJobForPet WHERE CharID = 5",
            "TimedJobForPet WHERE CharID = 7",
            "Skill WHERE CharID = 42",
            "SkillMastery WHERE CharID = 42",
            "Quest WHERE CharID = 42",
            "TimedJob WHERE CharID = 42 OR JID = 1234",
            "StaticAvatar WHERE CharID = 42",
            "CharInstanceGameWorldData WHERE CharID = 42",
            "CharTrijob WHERE CharID = 42",
            "ClientConfig WHERE CharID = 42 ORDER BY ConfigType, SlotSeq",
            "BlockedWhispererEntity WHERE OwnerID = 42",
            "CharTrijobSafeTrade WHERE CharID = 42",
            "ChestInfo KEY 1234",
            "CollectionBook SELECT * FROM _CharCollectionBook WHERE CharID = 42 ",
        ];
        for (int i = 0; i < Math.Max(expected.Length, db.Statements.Count); ++i)
        {
            string want = i < expected.Length ? expected[i] : "(none)";
            string got = i < db.Statements.Count ? db.Statements[i] : "(none)";
            Check(want == got, $"statement {i}: expected [{want}] got [{got}]");
        }

        Check(data.Record?.CharName16 == "Loaded" && data.InventorySlots.SequenceEqual(new byte[] { 13, 14 }) && data.Items.Count == 2, "character and inventory");
        Check(data.AvatarSlots.Count == 0 && data.AvatarItems.Count == 0, "an empty avatar inventory");
        Check(data.Cos.Select(c => c.Record.ID).SequenceEqual(new[] { 5, 7 }), "the own COS, then the summon item's");
        Check(data.Cos[0].InventorySlots.SequenceEqual(new byte[] { 1 }) && data.Cos[0].Items.Single().ID64 == 960 && data.Cos[1].Items.Count == 0,
            "a summoned, alive COS has its inventory");
        Check(data.LinkedStorages.Keys.Single() == 901 && data.LinkedStorages[901].Slots.SequenceEqual(new byte[] { 0 }) && data.LinkedStorages[901].Items.Single().ID64 == 950, "the cube's storage");
        Check(data.Skills.Count == 2 && data.Masteries.Count == 1 && data.StaticAvatars.Count == 1, "skills, masteries, static avatar");
        Check(data.Trijob?.JobType == 1 && data.SafeTrade != null && data.ChestInfo != null, "trijob, safe trade, chest info");
        Check(data.BlockedWhisperers.Single().TargetName == "Pest", "blocked whisperers");
        Check(counts.Count > 20, "the queries are counted");
    }

    public static void CharacterLoadFailures()
    {
        using DiagScope diag = new();

        FakeShardQueries db = LoaderDb();
        db.Rows = (_, _) => [];
        Check(!Loader(db).LoadCharacter(LoadJID, LoadCharID, new CharacterData()) && diag.Logs.Last() == "LOADTARGET_CHARDATA_N_INVENTORY Failed (679)", "no character: line 679");
        Check(!Loader(db).LoadCharacter(LoadJID, 0, new CharacterData()), "CharID 0");

        // Each required part, cut off in turn.
        (ShardTableSlot Slot, string Log)[] parts =
        [
            (ShardTableSlot.StaticAvatar, "LOADTARGET_STATICAVARTARS Failed (CharID:42)"),
            (ShardTableSlot.CharTrijob, "LOADTARGET_CHARDATA_N_INVENTORY Failed (889)"),
            (ShardTableSlot.ChestInfo, "failed to load user's chest size [UserJID: 1234]"),
            (ShardTableSlot.CharTrijobSafeTrade, "LOADTARGET_CHARDATA_N_INVENTORY Failed SafeTrade (986)"),
            (ShardTableSlot.COS, "LOADTARGET_CHARDATA_N_INVENTORY Failed (752)"),
        ];
        foreach ((ShardTableSlot slot, string log) in parts)
        {
            db = LoaderDb();
            db.Succeeds = s => s != slot;
            Check(!Loader(db).LoadCharacter(LoadJID, LoadCharID, new CharacterData()) && diag.Logs.Last() == log, $"{slot}: [{log}] got [{diag.Logs.Last()}]");
        }

        // The rent item procedure refuses the inventory.
        db = LoaderDb();
        db.ProcReturn = -3;
        int nAsserts = diag.Asserts.Count;
        Check(!Loader(db).LoadCharacter(LoadJID, LoadCharID, new CharacterData()), "procedure -3");
        Check(diag.Logs.Contains("_DelExpiredRentItemInStorage::Item delete Failed! StorageType[0],StorageID[42]")
              && diag.Logs.Last() == "LOADTARGET_CHARDATA_N_INVENTORY(PC Inventory) Failed (693)" && diag.Asserts.Count > nAsserts, "logged and asserted");
        db = LoaderDb();
        db.ProcResult = 100;
        Check(Loader(db).LoadCharacter(LoadJID, LoadCharID, new CharacterData()), "SQL_NO_DATA is not an error");

        // A trijob that is not a trader's reads no safe trade.
        db = LoaderDb();
        Func<ShardTableSlot, string, IEnumerable<DBRecord>> rows = db.Rows;
        db.Rows = (slot, text) => slot == ShardTableSlot.CharTrijob ? [new InstanceCharTrijob { JobType = 2 }] : rows(slot, text);
        CharacterData data = new();
        Check(Loader(db).LoadCharacter(LoadJID, LoadCharID, data) && data.SafeTrade == null
              && !db.Statements.Exists(s => s.StartsWith("CharTrijobSafeTrade", StringComparison.Ordinal)), "no safe trade");
    }
}
