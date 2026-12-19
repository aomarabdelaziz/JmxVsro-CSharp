using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The record list loaders of the character data queries (AQDBLoaders.cpp from AQ_DB_SelectItems
/// on): the items of an owner, the binding options of an item, the open market rows of an
/// account, the skills of a character, a training camp and a guild. The fortress loader is
/// <see cref="SiegeDataSelectorQuery.LoadFortressData"/>.
/// </summary>
public static partial class DBLoaders
{
    /// <summary>Result 3: more than one match.</summary>
    public const byte ResultMoreThanOne = 3;
    /// <summary>Result 13: the item rows do not match the slot rows.</summary>
    public const byte ResultItemMismatch = 13;

    /// <summary>The item owners of <see cref="SelectItems"/> (AQ_ITEMS_*).</summary>
    public enum ItemOwner
    {
        /// <summary>_Inventory slots 0 .. 12 of the character.</summary>
        Equipped = 0,
        /// <summary>_Inventory slots 13 .. 111.</summary>
        Inventory = 1,
        /// <summary>_Chest of the account (JID).</summary>
        Chest = 2,
        /// <summary>_InvCOS of a pet (COS ID).</summary>
        COS = 3,
        /// <summary>_GuildChest (guild ID).</summary>
        GuildChest = 4,
        /// <summary>_InventoryForAvatar slots 0 .. 4.</summary>
        Avatar = 5,
        /// <summary>_InventoryForLinkedStorage of an item.</summary>
        LinkedStorage = 6,
    }

    // ---------------------------------------------------------------------------------------
    // Items

    /// <summary>The slot table of an owner (null for an unknown owner).</summary>
    public static ShardTableSlot? GetSlotTable(ItemOwner owner) => owner switch
    {
        ItemOwner.Equipped or ItemOwner.Inventory => ShardTableSlot.Inventory,
        ItemOwner.Chest => ShardTableSlot.Chest,
        ItemOwner.COS => ShardTableSlot.InvCOS,
        ItemOwner.GuildChest => ShardTableSlot.GuildChest,
        ItemOwner.Avatar => ShardTableSlot.InventoryForAvatar,
        ItemOwner.LinkedStorage => ShardTableSlot.InventoryForLinkedStorage,
        _ => null,
    };

    private static string SlotRange(long qwOwnerID, int nFrom, int nTo) =>
        $"WHERE CharID={qwOwnerID} AND ItemID<>0 AND Slot >= {nFrom} AND Slot < {nTo} ORDER BY Slot ASC";

    /// <summary>The WHERE clause of the slot rows of <see cref="SelectItems"/> (null for an unknown owner).</summary>
    public static string? BuildSelectItemsSlotClause(long qwOwnerID, ItemOwner owner) => owner switch
    {
        ItemOwner.Equipped => SlotRange(qwOwnerID, 0, 13),
        ItemOwner.Inventory => SlotRange(qwOwnerID, 13, 112),
        ItemOwner.Chest => $"WHERE UserJID={qwOwnerID} AND ItemID<>0 AND ItemID " + "IS NOT NULL ORDER BY Slot ASC",
        ItemOwner.COS => $"WHERE COSID={qwOwnerID} AND ItemID<>0 AND ItemID " + "IS NOT NULL ORDER BY Slot ASC",
        ItemOwner.GuildChest => $"WHERE GuildID={qwOwnerID} AND ItemID<>0 AND ItemID " + "IS NOT NULL ORDER BY Slot ASC",
        ItemOwner.Avatar => SlotRange(qwOwnerID, 0, 5),
        ItemOwner.LinkedStorage => $"WHERE LinkedItemID = {qwOwnerID} AND ItemID <> 0 AND " + "ItemID IS NOT NULL ORDER BY Slot ASC",
        _ => null,
    };

    /// <summary>The _ITEMS statement of <see cref="SelectItems"/>: the items of the slots, joined in slot order (an unknown owner gets the linked storage text, as the original's default).</summary>
    public static string BuildSelectItemsSql(long qwOwnerID, ItemOwner owner)
    {
        switch (owner)
        {
            case ItemOwner.Equipped:
            case ItemOwner.Inventory:
                bool bEquipped = owner == ItemOwner.Equipped;
                return "SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT WITH (NOLOCK) ON " +
                    $"INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\tWHERE INV.CharID={qwOwnerID} AND " +
                    $"INV.ItemID<>0 AND INV.Slot >= {(bEquipped ? 0 : 13)} AND INV.Slot < {(bEquipped ? 13 : 112)} ORDER BY INV.Slot ASC";
            case ItemOwner.Chest:
                return "SELECT IT.* FROM _Chest C JOIN _ITEMS IT WITH (NOLOCK) ON C.ItemID=IT.ID64 " +
                    $"\t\t\t\t\t\t\t\t\t\tWHERE C.UserJID={qwOwnerID} AND C.ItemID IS NOT NULL AND " +
                    "C.ItemID<>0 ORDER BY C.Slot ASC";
            case ItemOwner.COS:
                return "SELECT IT.* FROM _InvCOS INV JOIN _ITEMS IT WITH (NOLOCK) ON INV.ItemID=IT.ID64 " +
                    $"\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.COSID={qwOwnerID} AND INV.ItemID<>0 ORDER BY " +
                    "INV.Slot ASC";
            case ItemOwner.GuildChest:
                return "SELECT IT.* FROM _GuildChest INV JOIN _ITEMS IT WITH (NOLOCK) ON " +
                    $"INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.GuildID={qwOwnerID} AND " +
                    "INV.ItemID<>0 ORDER BY INV.Slot ASC";
            case ItemOwner.Avatar:
                return "SELECT IT.* FROM _InventoryForAvatar INVAVA JOIN _ITEMS IT WITH (NOLOCK) ON " +
                    $"INVAVA.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t WHERE INVAVA.CharID={qwOwnerID} AND " +
                    $"INVAVA.ItemID<>0 AND INVAVA.Slot >= {0} AND INVAVA.Slot < {5} ORDER BY " +
                    "INVAVA.Slot ASC";
            default:
                return "SELECT IT.* FROM _INVENTORYFORLINKEDSTORAGE IL JOIN _ITEMS IT WITH (NOLOCK) " +
                    "ON IL.ItemID = IT.ID64\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE IL.LinkedItemID = " +
                    $"{qwOwnerID} AND IL.ItemID IS NOT NULL AND IL.ItemID <> 0 ORDER BY IL.Slot ASC";
        }
    }

    /// <summary>
    /// AQ_DB_SelectItems (0x485310): the slot rows of the owner (connection 4, NOLOCK) into
    /// <paramref name="slots"/>, then the _ITEMS rows of those slots into <paramref name="items"/>.
    /// 2 for owner 0, 12 for an unknown owner (asserts), 7 when a select fails (a failed item
    /// select leaves the slot rows in <paramref name="slots"/>), 13 when the counts differ (both
    /// lists freed), else 1.
    /// </summary>
    public static byte SelectItems(ShardDb db, long qwOwnerID, ItemOwner owner, List<InstanceSlot> slots, List<InstanceItem> items)
    {
        if (qwOwnerID == 0)
            return AdminQueryResults.Failed;
        if (GetSlotTable(owner) is not { } slotSlot || BuildSelectItemsSlotClause(qwOwnerID, owner) is not { } clause)
        {
            Diagnostics.AssertFail("AQ_DB_SelectItems: unknown owner type " + (int)owner);
            return AdminQueryResults.UnknownItemTarget;
        }
        DBTable? slotTable = db.GetTable(slotSlot);
        if (slotTable == null)
        {
            Diagnostics.AssertFail("AQ_DB_SelectItems: no slot table");
            return AdminQueryResults.Failed;
        }
        if (slotTable.SelectWhere(clause, Connection, slots, 1) == 0)
        {
            slotTable.FreeRecords(slots);
            return AdminQueryResults.NoRow;
        }

        DBTable? itemTable = null;
        if (slots.Count != 0)
        {
            itemTable = db.GetTable(ShardTableSlot.Item);
            if (itemTable == null)
            {
                Diagnostics.AssertFail("AQ_DB_SelectItems: no item table");
                return AdminQueryResults.Failed;
            }
            if (itemTable.SelectCustom(BuildSelectItemsSql(qwOwnerID, owner), Connection, items, 1) == 0)
            {
                // The slot rows stay in the slot list.
                itemTable.FreeRecords(items);
                return AdminQueryResults.NoRow;
            }
        }

        if (slots.Count == items.Count)
            return AdminQueryResults.Ok;
        slotTable.FreeRecords(slots);
        itemTable?.FreeRecords(items);
        return ResultItemMismatch;
    }

    // ---------------------------------------------------------------------------------------
    // Item DBID rows (binding options; the rent info of the selector uses the same clause)

    /// <summary>The clause of <see cref="LoadByItemDBID"/> and of the rent info rows: "where nItemDBID = id".</summary>
    public static string BuildItemDBIDClause(long qwItemDBID) => $"where nItemDBID = {qwItemDBID}";

    /// <summary>
    /// AQ_DB_LoadByItemDBID (0x4856f0): the _BindingOptionWithItem rows (table 0x33) of the item
    /// (connection 4, NOLOCK). 2 for item 0, 7 when the select fails (list freed), else 1.
    /// </summary>
    public static byte LoadByItemDBID(ShardDb db, long qwItemDBID, List<InstanceBindingOptionWithItem> list) =>
        LoadItemDBIDRows(db, ShardTableSlot.BindingOptionWithItem, qwItemDBID, list);

    /// <summary>The rows of an item DBID table: 2 for item 0 (or no table), 7 when the select fails (list freed), else 1.</summary>
    internal static byte LoadItemDBIDRows<T>(ShardDb db, ShardTableSlot slot, long qwItemDBID, List<T> list) where T : DBRecord
    {
        if (qwItemDBID == 0)
            return AdminQueryResults.Failed;
        DBTable? table = db.GetTable(slot);
        if (table == null)
        {
            Diagnostics.AssertFail("AQ_DB_LoadByItemDBID: no table");
            return AdminQueryResults.Failed;
        }
        if (table.SelectWhere(BuildItemDBIDClause(qwItemDBID), Connection, list, 1) == 0)
        {
            table.FreeRecords(list);
            return AdminQueryResults.NoRow;
        }
        return AdminQueryResults.Ok;
    }

    // ---------------------------------------------------------------------------------------
    // Open market

    /// <summary>The statement of <see cref="LoadOpenMarket"/> (the name is checked against injection, not escaped).</summary>
    public static string BuildLoadOpenMarketSql(string charName) =>
        "select * from _OpenMarket with(nolock) where JID = \t\t\t\t\t\t\t\t(select UserJID " +
        "from _User AS U with(nolock) JOIN _Char AS C with(nolock) ON U.CharID=C.CharID " +
        $"\t\t\t\t\t\t\t\twhere C.CharName16='{charName}') AND status < 0xff";

    /// <summary>
    /// AQ_Base::LoadOpenMarket (0x4857f0): the open market rows of the account of a character
    /// (connection 4). 2 for an empty name, 3 when the name fails the injection check (logged),
    /// 7 when the select fails (list freed), else 1.
    /// </summary>
    public static byte LoadOpenMarket(ShardDb db, List<InstanceOpenMarket> list, string charName)
    {
        if (charName.Length == 0)
            return AdminQueryResults.Failed;
        if (ShardDb.CheckSqlInjection(charName, out string found) == 1)
        {
            Log.Printf(LogFlags.FatalToFile,
                $"##AQ_Base::LoadOpenMarket 667## Query injection try by SMC! [Try string: {charName}] [Found string: {found}]");
            return ResultMoreThanOne;
        }
        DBTable? table = db.GetTable(ShardTableSlot.OpenMarket);
        if (table == null)
        {
            Diagnostics.AssertFail("AQ_Base::LoadOpenMarket: no table");
            return AdminQueryResults.Failed;
        }
        if (table.SelectCustom(BuildLoadOpenMarketSql(charName), Connection, list, 0) == 0)
        {
            table.FreeRecords(list);
            return AdminQueryResults.NoRow;
        }
        return AdminQueryResults.Ok;
    }

    // ---------------------------------------------------------------------------------------
    // Skills

    /// <summary>The clause of <see cref="LoadCharSkills"/>: "where CharID = id".</summary>
    public static string BuildCharSkillsClause(int nCharID) => $"where CharID = {nCharID}";

    /// <summary>
    /// AQ_DB_LoadCharSkills (0x485a10): the _CHARSKILL and _CHARSKILLMASTERY rows of the character
    /// (connection 4, NOLOCK). 2 for character 0, 7 when a select fails or there are more than
    /// 0xFFFF skills / 0xFF masteries (both lists freed), else 1.
    /// </summary>
    public static byte LoadCharSkills(ShardDb db, int nCharID, List<InstanceSkill> skills, List<InstanceSkillMastery> masteries)
    {
        if (nCharID == 0)
            return AdminQueryResults.Failed;
        DBTable? skillTable = db.GetTable(ShardTableSlot.Skill);
        DBTable? masteryTable = db.GetTable(ShardTableSlot.SkillMastery);
        if (skillTable == null || masteryTable == null)
        {
            Diagnostics.AssertFail("AQ_DB_LoadCharSkills: no table");
            return AdminQueryResults.Failed;
        }
        string clause = BuildCharSkillsClause(nCharID);
        if (skillTable.SelectWhere(clause, Connection, skills, 1) == 0)
        {
            skillTable.FreeRecords(skills);
            return AdminQueryResults.NoRow;
        }
        if (masteryTable.SelectWhere(clause, Connection, masteries, 1) == 0 || skills.Count > 0xFFFF || masteries.Count > 0xFF)
        {
            skillTable.FreeRecords(skills);
            masteryTable.FreeRecords(masteries);
            return AdminQueryResults.NoRow;
        }
        return AdminQueryResults.Ok;
    }

    // ---------------------------------------------------------------------------------------
    // Training camp

    /// <summary>The records of a training camp (the three lists of AQ_DB_LoadCharTrainingCamp).</summary>
    public sealed class TrainingCampData
    {
        /// <summary>The camp (one row).</summary>
        public List<InstanceTrainingCamp> Camps { get; } = [];
        /// <summary>The members of the camp.</summary>
        public List<InstanceTrainingCampMember> Members { get; } = [];
        /// <summary>The buff states of the camp.</summary>
        public List<InstanceTrainingCampBuffStatus> Buffs { get; } = [];

        /// <summary>AQ_DB_FreeCharTrainingCamp: every list back to its table (not in the original).</summary>
        public void Free(ShardDb db)
        {
            db.GetTable(ShardTableSlot.TrainingCamp)?.FreeRecords(Camps);
            db.GetTable(ShardTableSlot.TrainingCampMember)?.FreeRecords(Members);
            db.GetTable(ShardTableSlot.TrainingCampBuffStatus)?.FreeRecords(Buffs);
        }
    }

    /// <summary>The camp ID call of <see cref="LoadCharTrainingCamp"/> (the name is checked against injection, not escaped).</summary>
    public static string BuildGetCharTrainingCamp(string charName) => $"{{?=CALL _GetCharTrainingCamp ('{charName}')}}";

    /// <summary>
    /// AQ_DB_LoadCharTrainingCamp (0x485b50): the camp ID of the character
    /// (_GetCharTrainingCamp, connection 4), the camp, its members and their buffs (NOLOCK). 2 for
    /// an empty name or a failed call, 4 for a negative ID or no camp (logged), 7 when the camp
    /// select fails, 3 for two or more camps (logged); the member and buff selects only log a
    /// failure. The caller frees the lists (<see cref="TrainingCampData.Free"/>).
    /// </summary>
    public static byte LoadCharTrainingCamp(ShardDb db, string charName, TrainingCampData data)
    {
        if (charName.Length == 0)
            return AdminQueryResults.Failed;
        if ((Database.ExecDirectWithReturnValue(db.Session, Connection, BuildGetCharTrainingCamp(charName), true, false, out long value) & ~1) != 0)
            return AdminQueryResults.Failed;
        int nCampID = (int)value;
        if (nCampID < 0)
            return AdminQueryResults.NotFound;

        DBTable? campTable = db.GetTable(ShardTableSlot.TrainingCamp);
        DBTable? memberTable = db.GetTable(ShardTableSlot.TrainingCampMember);
        DBTable? buffTable = db.GetTable(ShardTableSlot.TrainingCampBuffStatus);
        if (campTable == null || memberTable == null || buffTable == null)
        {
            Diagnostics.AssertFail("AQ_DB_LoadCharTrainingCamp: no table");
            return AdminQueryResults.Failed;
        }
        if (campTable.SelectWhere($"WHERE [ID] = {nCampID}", Connection, data.Camps, 1) == 0)
        {
            campTable.FreeRecords(data.Camps);
            return AdminQueryResults.NoRow;
        }
        if (data.Camps.Count > 1)
        {
            Log.Printf(LogFlags.Fatal, $"There are 2 or more training camps (match id : {nCampID})");
            return ResultMoreThanOne;
        }
        if (data.Camps.Count == 0)
        {
            Log.Printf(LogFlags.Notify, $"There are no training camp. (charname : {charName})");
            return AdminQueryResults.NotFound;
        }

        string clause = $"WHERE CampID = {data.Camps[0].ID}";
        if (memberTable.SelectWhere(clause, Connection, data.Members, 1) == 0)
        {
            memberTable.FreeRecords(data.Members);
            Log.Printf(LogFlags.Notify, $"There are no member in this user camp. ( char name : {charName})");
        }
        if (buffTable.SelectWhere(clause, Connection, data.Buffs, 1) == 0)
        {
            buffTable.FreeRecords(data.Buffs);
            Log.Printf(LogFlags.Notify, $"There are no member buff status in this user camp. ( char name : {charName})");
        }
        return AdminQueryResults.Ok;
    }

    // ---------------------------------------------------------------------------------------
    // Guild

    /// <summary>The records of a guild (the four lists of AQ_DB_LoadGuildData).</summary>
    public sealed class GuildData
    {
        /// <summary>The guild (one row).</summary>
        public List<InstanceGuild> Guilds { get; } = [];
        /// <summary>The members of the guild.</summary>
        public List<InstanceGuildMember> Members { get; } = [];
        /// <summary>The alliance of the guild.</summary>
        public List<InstanceAlliedClan> Alliances { get; } = [];
        /// <summary>The siege fortress of the guild.</summary>
        public List<InstanceSiegeFortress> Fortresses { get; } = [];

        /// <summary>AQ_DB_FreeGuildData: every list back to its table (not in the original).</summary>
        public void Free(ShardDb db)
        {
            db.GetTable(ShardTableSlot.Guild)?.FreeRecords(Guilds);
            db.GetTable(ShardTableSlot.GuildMember)?.FreeRecords(Members);
            db.GetTable(ShardTableSlot.AlliedClan)?.FreeRecords(Alliances);
            db.GetTable(ShardTableSlot.SiegeFortress)?.FreeRecords(Fortresses);
        }
    }

    /// <summary>The guild clause of <see cref="LoadGuildData"/> (the name is checked against injection, not escaped).</summary>
    public static string BuildGuildByNameClause(string guildName) => $"WHERE Name = '{guildName}'";

    /// <summary>
    /// AQ_DB_LoadGuildData (0x486190): the guild of the name, its members, its alliance and its
    /// siege fortress (connection 4, NOLOCK). 2 for an empty name, 7 when the guild select fails,
    /// 3 for two or more guilds (logged), 4 for none (logged); the other selects only log a
    /// failure. The caller frees the lists (<see cref="GuildData.Free"/>).
    /// </summary>
    public static byte LoadGuildData(ShardDb db, string guildName, GuildData data)
    {
        if (guildName.Length == 0)
            return AdminQueryResults.Failed;
        DBTable? guildTable = db.GetTable(ShardTableSlot.Guild);
        DBTable? memberTable = db.GetTable(ShardTableSlot.GuildMember);
        DBTable? allianceTable = db.GetTable(ShardTableSlot.AlliedClan);
        DBTable? fortressTable = db.GetTable(ShardTableSlot.SiegeFortress);
        if (guildTable == null || memberTable == null || allianceTable == null || fortressTable == null)
        {
            Diagnostics.AssertFail("AQ_DB_LoadGuildData: no table");
            return AdminQueryResults.Failed;
        }
        if (guildTable.SelectWhere(BuildGuildByNameClause(guildName), Connection, data.Guilds, 1) == 0)
        {
            guildTable.FreeRecords(data.Guilds);
            return AdminQueryResults.NoRow;
        }
        if (data.Guilds.Count > 1)
        {
            Log.Printf(LogFlags.Fatal, $"There are 2 or more guilds (match name : {guildName})");
            return ResultMoreThanOne;
        }
        if (data.Guilds.Count == 0)
        {
            Log.Printf(LogFlags.Notify, $"There are no guild. (name : {guildName})");
            return AdminQueryResults.NotFound;
        }

        int nGuildID = data.Guilds[0].ID;
        if (memberTable.SelectWhere($"WHERE GuildID = {nGuildID}", Connection, data.Members, 1) == 0)
        {
            memberTable.FreeRecords(data.Members);
            Log.Printf(LogFlags.Notify, $"There are no member in this guild. ( guild name : {guildName})");
        }
        if (allianceTable.SelectWhere($"WHERE ID = {data.Guilds[0].Alliance}", Connection, data.Alliances, 1) == 0)
        {
            allianceTable.FreeRecords(data.Alliances);
            Log.Printf(LogFlags.Notify, $"There are no alliance for this guild. ( guild name : {guildName})");
        }
        if (fortressTable.SelectWhere($"WHERE GuildID = {nGuildID}", Connection, data.Fortresses, 1) == 0)
        {
            fortressTable.FreeRecords(data.Fortresses);
            Log.Printf(LogFlags.Notify, $"This guild don`t have Siege Fortress. ( guild name : {guildName})");
        }
        return AdminQueryResults.Ok;
    }
}
