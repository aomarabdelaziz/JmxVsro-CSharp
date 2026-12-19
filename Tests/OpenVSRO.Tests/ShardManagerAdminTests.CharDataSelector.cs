using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerFramework;
using OpenVSRO.ShardManager.Admin;

namespace OpenVSRO.Tests;

// The character data selector (AQ_CharDataSelector, 0x4002) and its shard DB list loaders.
internal static partial class ShardManagerAdminTests
{
    /// <summary>A char data request after the header: {BYTE target, name}; the target's fields follow.</summary>
    private static Msg CdsRequest(byte byTarget, string name = "Hero", uint dwSession = 0x55) =>
        AdmRequest(0x4002, dwSession: dwSession).WriteByte(byTarget).WriteString(name);

    /// <summary>An empty response to write into.</summary>
    private static MassiveMsg CdsMsg() => new(MassiveMode.Write) { Opcode = CharDataSelectorQuery.ResponseOpcode };

    /// <summary>A new record of a registered table.</summary>
    private static T CdsRecord<T>(AdmScope scope, ShardTableSlot slot) where T : DBRecord =>
        scope.Services.Db.GetTable(slot)!.CreateRecord<T>();

    private static ulong CdsRead64(MassiveMsg msg) => msg.ReadUInt32() | ((ulong)msg.ReadUInt32() << 32);

    private static DBTimestamp CdsTime(int nDay) => new(2026, 3, (ushort)nDay, 4, 5, 6, 7000000);

    /// <summary>A magic option descriptor of a code (a range Param3 .. Param4).</summary>
    private static RefMagicOptFunc CdsRange(uint dwCode, int nMin, int nMax)
    {
        RefMagicOptSingleRange desc = new();
        desc.Init([(int)dwCode, 0, nMin, nMax, 0]);
        return desc;
    }

    public static void CharDataSelectorRequests()
    {
        using AdmScope scope = new();
        List<MassiveMsg> sink = [];

        CharDataSelectorQuery job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.QueryTarget == 0xFF, "no target before the request");
        Check(job.ReadRequest(CdsRequest(1), 3) && job.QueryTarget == 1 && job.Name == "Hero" && job.RequestID == 7 &&
              job.Operator == "gm" && job.SessionID == 0x55 && job.RelayID == 3, "information request");
        Check(job.Desc == "Querying Data of Character (Information) : [ CharName Hero ]", "information description");

        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(11, "").WriteUInt32(77), 3) && job.TargetID == 77 &&
              job.Desc == "Querying Data of Character (Guild Chest Items) : [ GuildName  ]", "guild chest by ID");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(7, "").WriteUInt32(12), 3) && job.TargetID == 12 &&
              job.Desc == "Querying Data of Character (Chest Items) : [ CharName  ]", "chest by account");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(10).WriteUInt32(900), 3) && job.TargetID == 900 &&
              job.Desc == "Querying Data of Character (INVALID!!!) : [ CharName Hero ]", "pet inventory request");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(16).WriteUInt64(0x1122334455667788), 3) && job.ItemSerial == 0x1122334455667788,
              "linked storage serial (full QWORD)");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(21).WriteUInt32(4), 3) && job.ThemeID == 4 &&
              job.Desc == "Querying Data of Character (Collection Book) : [ CharName Hero ]", "collection book theme");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(23, "").WriteByte(2).WriteString("2026-01-01").WriteString("2026-02-01").WriteUInt32(31).WriteByte(5), 3) &&
              job.Status == 2 && job.RegDateFrom == "2026-01-01" && job.RegDateBefore == "2026-02-01" && job.TidGroupID == 31 &&
              job.ItemClass == 5, "open market by date");

        string[] targets =
        [
            "", " (Information)", " (Equiped Items)", " (Inventory Items)", " (COS Inventory Items)", " (Quest Information)",
            " (Skill Information)", " (Chest Items)", " (Guild Information)", " (INVALID!!!)", " (INVALID!!!)",
            " (Guild Chest Items)", " (TrainingCamp Information)", " (INVALID!!!)", " (Avatar Inventory Items)",
        ];
        for (byte i = 1; i < targets.Length; ++i)
        {
            string prefix = i == 11 ? " : [ GuildName " : " : [ CharName ";
            Check(CharDataSelectorQuery.BuildDescription(i, "X") == "Querying Data of Character" + targets[i] + prefix + "X ]",
                  "description of target " + i);
        }
        Check(CharDataSelectorQuery.BuildDescription(0xFF, "X") == "Querying Data of Character (INVALID!!!) : [ CharName X ]", "unknown target");

        // A short message, an injected name: result 5; a name with a blank fails after the description.
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(CdsRequest(7), 3) && job.Result == AdminQueryResults.Injection, "short request (no account ID)");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(AdmRequest(0x4002).WriteByte(23).WriteString("").WriteByte(1).WriteString("a"), 3) &&
              job.Result == AdminQueryResults.Injection, "short open market request");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(CdsRequest(1, "a'b"), 3) && job.Result == AdminQueryResults.Injection && job.Desc.Length == 0,
              "quote in the name");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(CdsRequest(1, "x;drop table"), 3) && job.Result == AdminQueryResults.Injection, "keyword in the name");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(CdsRequest(3, "Bad Name"), 3) && job.Result == AdminQueryResults.Failed &&
              job.Desc == "Querying Data of Character (Inventory Items) : [ CharName Bad Name ]", "blank in the name");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(CdsRequest(1, dwSession: 0), 3) && job.Result == AdminQueryResults.NoSession, "no session");
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(!job.ReadRequest(CdsRequest(1), 0) && job.Result == AdminQueryResults.NoRelay, "no relay");

        // The reset of the pooled job (ReleaseId).
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(21).WriteUInt32(4), 3), "theme request");
        job.TargetID = 9;
        job.ReturnToPool();
        Check(job.QueryTarget == 0xFF && job.TargetID == 0 && job.ThemeID == 0 && job.Result == AdminQueryResults.Failed, "release resets");

        // An unknown target: result 11 after the description.
        job = scope.Job<CharDataSelectorQuery>(sink);
        Check(job.ReadRequest(CdsRequest(13), 3), "unknown target request");
        Check(!job.Execute() && job.Result == AdminQueryResults.UnknownTarget, "unknown target execute");
        job.OnFail();
        Check(sink.Count == 1 && sink[0].Opcode == 0x8002, "one answer 0x8002");
        MassiveMsg answer = AdmRead(sink[0]);
        Check(AdmText(answer) == "Querying Data of Character (INVALID!!!) : [ CharName Hero ]" && answer.ReadByte() == 2 && answer.ReadByte() == 11,
              "unknown target answer");

        // The loaders without a DB: bad arguments.
        ShardDb db = scope.Services.Db;
        Check(DBLoaders.SelectItems(db, 0, DBLoaders.ItemOwner.Inventory, [], []) == AdminQueryResults.Failed, "items of owner 0");
        int nAsserts = scope.Asserts.Count;
        Check(DBLoaders.SelectItems(db, 5, (DBLoaders.ItemOwner)9, [], []) == AdminQueryResults.UnknownItemTarget &&
              scope.Asserts.Count == nAsserts + 1, "unknown owner asserts");
        Check(DBLoaders.LoadByItemDBID(db, 0, []) == AdminQueryResults.Failed, "binding options of item 0");
        Check(DBLoaders.LoadOpenMarket(db, [], "") == AdminQueryResults.Failed, "open market without name");
        Check(DBLoaders.LoadOpenMarket(db, [], "a'b") == DBLoaders.ResultMoreThanOne, "open market injection");
        Check(DBLoaders.LoadCharSkills(db, 0, [], []) == AdminQueryResults.Failed, "skills of character 0");
        Check(DBLoaders.LoadCharTrainingCamp(db, "", new DBLoaders.TrainingCampData()) == AdminQueryResults.Failed, "camp without name");
        Check(DBLoaders.LoadGuildData(db, "", new DBLoaders.GuildData()) == AdminQueryResults.Failed, "guild without name");
        Check(CharDataSelectorQuery.GetItemOwner(2) == DBLoaders.ItemOwner.Equipped && CharDataSelectorQuery.GetItemOwner(16) == DBLoaders.ItemOwner.LinkedStorage &&
              CharDataSelectorQuery.GetItemOwner(5) == null, "item owners of the targets");
        Check(DBLoaders.GetSlotTable(DBLoaders.ItemOwner.Avatar) == ShardTableSlot.InventoryForAvatar &&
              DBLoaders.GetSlotTable(DBLoaders.ItemOwner.COS) == ShardTableSlot.InvCOS, "slot tables");
    }

    public static void CharDataSelectorStatements()
    {
        const string tab11 = "\t\t\t\t\t\t\t\t\t\t\t";
        Check(DBLoaders.BuildSelectItemsSlotClause(5, DBLoaders.ItemOwner.Equipped) ==
              "WHERE CharID=5 AND ItemID<>0 AND Slot >= 0 AND Slot < 13 ORDER BY Slot ASC", "equipped slots");
        Check(DBLoaders.BuildSelectItemsSlotClause(5, DBLoaders.ItemOwner.Inventory) ==
              "WHERE CharID=5 AND ItemID<>0 AND Slot >= 13 AND Slot < 112 ORDER BY Slot ASC", "inventory slots");
        Check(DBLoaders.BuildSelectItemsSlotClause(5, DBLoaders.ItemOwner.Avatar) ==
              "WHERE CharID=5 AND ItemID<>0 AND Slot >= 0 AND Slot < 5 ORDER BY Slot ASC", "avatar slots");
        Check(DBLoaders.BuildSelectItemsSlotClause(6, DBLoaders.ItemOwner.Chest) ==
              "WHERE UserJID=6 AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC", "chest slots");
        Check(DBLoaders.BuildSelectItemsSlotClause(7, DBLoaders.ItemOwner.COS) ==
              "WHERE COSID=7 AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC", "pet slots");
        Check(DBLoaders.BuildSelectItemsSlotClause(8, DBLoaders.ItemOwner.GuildChest) ==
              "WHERE GuildID=8 AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC", "guild chest slots");
        Check(DBLoaders.BuildSelectItemsSlotClause(0x100000001, DBLoaders.ItemOwner.LinkedStorage) ==
              "WHERE LinkedItemID = 4294967297 AND ItemID <> 0 AND ItemID IS NOT NULL ORDER BY Slot ASC", "linked slots keep the full ID");
        Check(DBLoaders.BuildSelectItemsSlotClause(1, (DBLoaders.ItemOwner)7) == null, "no clause for an unknown owner");

        Check(DBLoaders.BuildSelectItemsSql(5, DBLoaders.ItemOwner.Equipped) ==
              "SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT WITH (NOLOCK) ON INV.ItemID=IT.ID64 " + tab11 +
              "WHERE INV.CharID=5 AND INV.ItemID<>0 AND INV.Slot >= 0 AND INV.Slot < 13 ORDER BY INV.Slot ASC", "equipped items");
        Check(DBLoaders.BuildSelectItemsSql(5, DBLoaders.ItemOwner.Inventory).EndsWith(
              "WHERE INV.CharID=5 AND INV.ItemID<>0 AND INV.Slot >= 13 AND INV.Slot < 112 ORDER BY INV.Slot ASC", StringComparison.Ordinal), "inventory items");
        Check(DBLoaders.BuildSelectItemsSql(6, DBLoaders.ItemOwner.Chest) ==
              "SELECT IT.* FROM _Chest C JOIN _ITEMS IT WITH (NOLOCK) ON C.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t" +
              "WHERE C.UserJID=6 AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC", "chest items");
        Check(DBLoaders.BuildSelectItemsSql(7, DBLoaders.ItemOwner.COS) ==
              "SELECT IT.* FROM _InvCOS INV JOIN _ITEMS IT WITH (NOLOCK) ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t  " +
              "WHERE INV.COSID=7 AND INV.ItemID<>0 ORDER BY INV.Slot ASC", "pet items");
        Check(DBLoaders.BuildSelectItemsSql(8, DBLoaders.ItemOwner.GuildChest) ==
              "SELECT IT.* FROM _GuildChest INV JOIN _ITEMS IT WITH (NOLOCK) ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t  " +
              "WHERE INV.GuildID=8 AND INV.ItemID<>0 ORDER BY INV.Slot ASC", "guild chest items");
        Check(DBLoaders.BuildSelectItemsSql(5, DBLoaders.ItemOwner.Avatar) ==
              "SELECT IT.* FROM _InventoryForAvatar INVAVA JOIN _ITEMS IT WITH (NOLOCK) ON INVAVA.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t " +
              "WHERE INVAVA.CharID=5 AND INVAVA.ItemID<>0 AND INVAVA.Slot >= 0 AND INVAVA.Slot < 5 ORDER BY INVAVA.Slot ASC", "avatar items");
        Check(DBLoaders.BuildSelectItemsSql(-2, DBLoaders.ItemOwner.LinkedStorage) ==
              "SELECT IT.* FROM _INVENTORYFORLINKEDSTORAGE IL JOIN _ITEMS IT WITH (NOLOCK) ON IL.ItemID = IT.ID64" +
              "\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tWHERE IL.LinkedItemID = -2 AND IL.ItemID IS NOT NULL AND IL.ItemID <> 0 ORDER BY IL.Slot ASC",
              "linked storage items (signed serial)");

        Check(DBLoaders.BuildItemDBIDClause(0x123456789A) == "where nItemDBID = 78187493530", "item DBID clause");
        Check(DBLoaders.BuildCharSkillsClause(42) == "where CharID = 42", "skill clause");
        Check(DBLoaders.BuildGetCharTrainingCamp("Hero") == "{?=CALL _GetCharTrainingCamp ('Hero')}", "camp call");
        Check(DBLoaders.BuildGuildByNameClause("Lions") == "WHERE Name = 'Lions'", "guild clause");
        Check(DBLoaders.BuildLoadOpenMarketSql("Hero") ==
              "select * from _OpenMarket with(nolock) where JID = \t\t\t\t\t\t\t\t(select UserJID from _User AS U with(nolock) " +
              "JOIN _Char AS C with(nolock) ON U.CharID=C.CharID \t\t\t\t\t\t\t\twhere C.CharName16='Hero') AND status < 0xff", "open market of a char");
        Check(CharDataSelectorQuery.BuildOpenMarketByDateSql(1, 31, 5, "2026-01-01", "x' OR '1'='1") ==
              "SELECT OM.* FROM [dbo].[_OpenMarket] OM WITH(NOLOCK) JOIN [dbo].[_RefObjCommon] COM WITH(NOLOCK) \t\t\t\t\t\t\t" +
              "ON OM.RefItemID=COM.ID WHERE OM.Status=1 AND OM.TidGroupID=31 AND OM.ItemClass=5 AND " +
              "(OM.RegDate >= '2026-01-01' AND OM.RegDate < 'x'' OR ''1''=''1')", "open market by date and class (quotes doubled)");
        Check(CharDataSelectorQuery.BuildOpenMarketByDateSql(0, 0xFFFFFFFF, 0, "a", "b") ==
              "SELECT OM.* FROM [dbo].[_OpenMarket] OM WITH(NOLOCK) JOIN [dbo].[_RefObjCommon] COM WITH(NOLOCK) \t\t\t   " +
              "ON OM.RefItemID=COM.ID WHERE OM.Status=0 AND OM.TidGroupID=-1 AND (OM.RegDate >= 'a' AND OM.RegDate < 'b')",
              "open market by date (TidGroupID as %d)");

        Check(CharDataSelectorQuery.BuildCharByNameClause("Hero") == "WHERE CharName16 = 'Hero'", "char clause");
        Check(CharDataSelectorQuery.BuildCharIDClause(9) == "WHERE CharID = 9", "char ID clause");
        Check(CharDataSelectorQuery.BuildCollectionBookClause(9, 0) == "WHERE CharID = 9" &&
              CharDataSelectorQuery.BuildCollectionBookClause(9, 3) == "WHERE CharID = 9 AND ThemeID = 3", "collection book clause");
        Check(CharDataSelectorQuery.BuildGuildByIDClause(12) == "WHERE ID = 12" && CharDataSelectorQuery.BuildPetByIDClause(13) == "WHERE ID = 13",
              "ID clauses");
        Check(CharDataSelectorQuery.BuildPetSlotSql(900) ==
              "SELECT SLOT FROM _INVCOS WHERE COSID=900 AND ItemID<>0 AND ItemID IS NOT NULL ORDER BY Slot ASC", "pet slot statement");
        Check(CharDataSelectorQuery.BuildPetItemSql(900) ==
              "SELECT IT.* FROM _InvCOS INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t" +
              "WHERE INV.COSID=900 AND INV.ItemID IS NOT NULL AND INV.ItemID<>0 ORDER BY INV.Slot ASC", "pet item statement");
        Check(CharDataSelectorQuery.BuildLatestPetSql(4) == "SELECT TOP 1 * FROM _CHARCOS WHERE OWNERCHARID = 4 ORDER BY ID DESC", "latest pet");
        Check(CharDataSelectorQuery.BuildPetInventoryItemSql(4) ==
              "SELECT IT.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t" +
              "WHERE INV.CharID=4 AND INV.ItemID<>0 ORDER BY INV.Slot ASC", "pet inventory items");
        Check(CharDataSelectorQuery.BuildPetChestItemSql(6) ==
              "SELECT IT.* FROM _Chest C JOIN _ITEMS IT ON C.ItemID=IT.ID64 \t\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t" +
              "WHERE C.UserJID=6 AND C.ItemID IS NOT NULL AND C.ItemID<>0 ORDER BY C.Slot ASC", "pet storage items");

        // The full statement of a slot select (the template up to its WHERE, then the clause).
        using AdmScope scope = new();
        string? sql = scope.Services.Db.GetTable(ShardTableSlot.Inventory)!.BuildSelectWhereSql(
            DBLoaders.BuildSelectItemsSlotClause(5, DBLoaders.ItemOwner.Equipped)!, 1);
        Check(sql != null && sql.StartsWith("SELECT ", StringComparison.Ordinal) && sql.Contains("_INVENTORY", StringComparison.Ordinal) &&
              sql.EndsWith(" WHERE CharID=5 AND ItemID<>0 AND Slot >= 0 AND Slot < 13 ORDER BY Slot ASC", StringComparison.Ordinal),
              "inventory select statement: " + sql);
        Check(CharDataSelectorQuery.FormatTimestamp(CdsTime(9)) == "2026-3-9 4:5:6", "timestamp text");
    }

    public static void CharDataSelectorWriters()
    {
        using AdmScope scope = new();
        ReferenceData refData = scope.Services.RefData;

        // Information.
        InstancePC pc = CdsRecord<InstancePC>(scope, ShardTableSlot.PC);
        pc.Deleted = 1;
        pc.RefObjID = 1907;
        pc.NickName16 = "Nick";
        pc.CurLevel = 80;
        pc.MaxLevel = 90;
        pc.ExpOffset = 0x0102030405060708;
        pc.SExpOffset = 300;
        pc.Strength = 120;
        pc.Intellect = 60;
        pc.RemainGold = 5000000000;
        pc.RemainSkillPoint = 77;
        pc.RemainStatPoint = 3;
        pc.RemainHwanCount = 2;
        pc.HP = 1000;
        pc.MP = 900;
        pc.LatestRegion = -100;
        pc.PosX = 1.5f;
        pc.PosY = -2f;
        pc.PosZ = 3.25f;
        pc.DailyPK = 4;
        pc.TotalPK = 12;
        pc.PKPenaltyPoint = 33;
        pc.LastLogout = CdsTime(9);
        MassiveMsg msg = CdsMsg();
        CharDataSelectorQuery.WriteCharInfo(msg, pc, refData);
        AdmRead(msg);
        Check(msg.ReadByte() == 1 && AdmText(msg) == "Unknown Object" && AdmText(msg) == "Nick" && msg.ReadByte() == 80 && msg.ReadByte() == 90 &&
              CdsRead64(msg) == 0x0102030405060708 && msg.ReadUInt32() == 300 && msg.ReadUInt16() == 120 && msg.ReadUInt16() == 60 &&
              CdsRead64(msg) == 5000000000 && msg.ReadUInt32() == 77 && msg.ReadUInt16() == 3 && msg.ReadByte() == 2 &&
              msg.ReadUInt32() == 1000 && msg.ReadUInt32() == 900 && AdmText(msg) == "Unknown Region" && msg.ReadUInt16() == 0xFF9C &&
              BitConverter.UInt32BitsToSingle(msg.ReadUInt32()) == 1.5f && BitConverter.UInt32BitsToSingle(msg.ReadUInt32()) == -2f &&
              BitConverter.UInt32BitsToSingle(msg.ReadUInt32()) == 3.25f && msg.ReadByte() == 4 && msg.ReadUInt16() == 12 &&
              msg.ReadUInt32() == 33 && AdmText(msg) == "2026-3-9 4:5:6", "char info layout");

        InstanceCharTrijob trijob = CdsRecord<InstanceCharTrijob>(scope, ShardTableSlot.CharTrijob);
        trijob.JobType = 1;
        trijob.Level = 5;
        trijob.Exp = 0x11223344;
        trijob.Contribution = 6;
        trijob.Reward = 7;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteTrijob(msg, trijob);
        Check(CdsHex(msg) == "0105" + AdmLe32(0x11223344) + AdmLe32(6) + AdmLe32(7), "trijob layout");

        // Items: {slot, RefItemID, ID64, Serial64, Data, description}.
        InstanceInventory slot = CdsRecord<InstanceInventory>(scope, ShardTableSlot.Inventory);
        slot.Slot = 13;
        InstanceItem item = CdsRecord<InstanceItem>(scope, ShardTableSlot.Item);
        item.ID64 = 0x0123456789ABCDEF;
        item.RefItemID = 4000;
        item.Serial64 = -2;
        item.Data = 9;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteItemList([item], msg, [slot], refData);
        Check(CdsHex(msg) == "0D" + AdmLe32(4000) + "EFCDAB8967452301" + "FEFFFFFFFFFFFFFF" + AdmLe32(9) + AdmLe16(0), "item row layout");
        int nAsserts = scope.Asserts.Count;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteItemList([item], msg, [], refData);
        Check(scope.Asserts.Count == nAsserts + 1 && CdsHex(msg).Length == 0, "different list sizes assert");

        // Item description.
        RefObjItem sword = new() { TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 2), ReqGender = 1 };
        Dictionary<ushort, (RefMagicOptFunc Desc, uint MLevel)> options = new()
        {
            [10] = (CdsRange(0x6870, 1, 50), 1),
            [12] = (CdsRange(0x737472, 1, 7), 4),
            [13] = (CdsRange(0x61746861, 1, 30), 1),
            [14] = (CdsRange(0x726570, 1, 1), 1),
            [15] = (CdsRange(0x7265696E, 15, 20), 1),
            [16] = (CdsRange(0x64757261, 1, 5), 1),
            [17] = (CdsRange(0x12345678, 1, 5), 1),
        };
        RefMagicOptFunc? Find(ushort wID, out uint dwMLevel)
        {
            if (options.TryGetValue(wID, out (RefMagicOptFunc Desc, uint MLevel) entry))
            {
                dwMLevel = entry.MLevel;
                return entry.Desc;
            }
            dwMLevel = 0;
            return null;
        }
        item.OptLevel = 3;
        item.Variance = 31;
        item.MagParamNum = 4;
        item.SetMagParam(0, (5L << 32) | 10);
        item.SetMagParam(1, (9L << 32) | 11);
        item.SetMagParam(2, 12);
        item.SetMagParam(3, (2L << 32) | 13);
        Check(CharDataSelectorQuery.FormatItemDescription(item, sword, Find) == "[M] [OptLvl: +3] [Var: 31] [hp +5, str +4, atha(30%): 2]",
              "equipment description: " + CharDataSelectorQuery.FormatItemDescription(item, sword, Find));
        sword.ReqGender = 0;
        item.OptLevel = 0;
        item.Variance = 0;
        item.MagParamNum = 1;
        item.SetMagParam(0, 11);
        Check(CharDataSelectorQuery.FormatItemDescription(item, sword, Find) == "[F] []", "unknown options leave the brackets");
        sword.ReqGender = 2;
        item.MagParamNum = 0;
        Check(CharDataSelectorQuery.FormatItemDescription(item, sword, Find).Length == 0, "nothing to describe");
        RefObjItem potion = new() { TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), ReqGender = 1 };
        Check(CharDataSelectorQuery.FormatItemDescription(item, potion, Find).Length == 0 &&
              CharDataSelectorQuery.FormatItemDescription(item, null, Find).Length == 0, "no description of other items");
        Check(CharDataSelectorQuery.FormatMagicOption(options[14].Desc, 1, 3) == "rep: 2" &&
              CharDataSelectorQuery.FormatMagicOption(options[15].Desc, 1, 0) == "reinforce +15%" &&
              CharDataSelectorQuery.FormatMagicOption(options[16].Desc, 1, 4) == "flaw -4%" &&
              CharDataSelectorQuery.FormatMagicOption(options[12].Desc, 4, 6) == "str +6" &&
              CharDataSelectorQuery.FormatMagicOption(CdsRange(0x696E74, 1, 2), 3, 0) == "int +3" &&
              CharDataSelectorQuery.FormatMagicOption(CdsRange(0x6E726570, 1, 2), 3, 0) == "unreparable" &&
              CharDataSelectorQuery.FormatMagicOption(CdsRange(0x6C75636B, 1, 40), 1, 1) == "luck(40%): 1" &&
              CharDataSelectorQuery.FormatMagicOption(CdsRange(0x61737472, 1, 9), 1, -3) == "astr +-3" &&
              CharDataSelectorQuery.FormatMagicOption(options[17].Desc, 1, 1).Length == 0 &&
              CharDataSelectorQuery.FormatMagicOption(null, 1, 1).Length == 0, "magic option texts");
        Check(CharDataSelectorQuery.FormatItemDescription(item, refData).Length == 0, "unknown reference object");
        Check(CharDataSelectorQuery.IsPetSummonItem(new RefObjItem { TypeID = RefTypeID.Pack(0, 0, 3, 2, 1, 0) }) &&
              !CharDataSelectorQuery.IsPetSummonItem(sword), "pet summon items");

        // Skills: unknown references write 0.
        InstanceSkill skill = CdsRecord<InstanceSkill>(scope, ShardTableSlot.Skill);
        skill.SkillID = 3;
        InstanceSkillMastery mastery = CdsRecord<InstanceSkillMastery>(scope, ShardTableSlot.SkillMastery);
        mastery.MasteryID = 257;
        mastery.Level = 40;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteSkills(msg, [skill], [mastery], refData);
        Check(CdsHex(msg) == AdmLe32(3) + "00" + AdmLe32(0) + "28", "skill layout");

        // Quests and the collection book.
        InstanceQuest quest = CdsRecord<InstanceQuest>(scope, ShardTableSlot.Quest);
        quest.QuestID = 500;
        quest.Status = 2;
        quest.AchievementCount = 3;
        quest.StartTime = CdsTime(1);
        quest.EndTime = CdsTime(2);
        msg = CdsMsg();
        CharDataSelectorQuery.WriteQuestRow(msg, quest);
        Check(CdsHex(msg) == AdmLe32(500) + "02" + AdmLe16(3) + AdmStr("2026-3-1 4:5:6") + AdmStr("2026-3-2 4:5:6"), "quest layout");
        InstanceCollectionBook book = CdsRecord<InstanceCollectionBook>(scope, ShardTableSlot.CollectionBook);
        book.ThemeID = 4;
        book.SlotIndex = 6;
        book.RegDate = CdsTime(3);
        msg = CdsMsg();
        CharDataSelectorQuery.WriteCollectionBookRow(msg, book);
        Check(CdsHex(msg) == AdmLe32(4) + AdmLe32(6) + AdmStr("2026-3-3 4:5:6"), "collection book layout");

        // Binding options and rent info.
        InstanceBindingOptionWithItem option = CdsRecord<InstanceBindingOptionWithItem>(scope, ShardTableSlot.BindingOptionWithItem);
        option.bOptType = 1;
        option.nSlot = 2;
        option.nOptID = 3;
        option.nOptLvl = 4;
        option.nOptValue = 5;
        option.nParam1 = 6;
        option.nParam2 = 7;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteItemDetailRows(msg, [option, option]);
        string optionHex = "0102" + AdmLe32(3) + "04" + AdmLe32(5) + AdmLe32(6) + AdmLe32(7);
        Check(CdsHex(msg) == optionHex + optionHex, "binding option layout");
        msg = CdsMsg();
        CharDataSelectorQuery.WriteRentItemInfo(msg, []);
        Check(CdsHex(msg) == AdmLe32(0), "no rent info");
        InstanceRentItemInfo rent = CdsRecord<InstanceRentItemInfo>(scope, ShardTableSlot.RentItemInfo);
        rent.nRentType = 2;
        rent.nCanDelete = 1;
        rent.nCanRecharge = 0;
        rent.PeriodBeginTime = CdsTime(1);
        rent.PeriodEndTime = CdsTime(2);
        rent.MeterRateTime = CdsTime(3);
        msg = CdsMsg();
        CharDataSelectorQuery.WriteRentItemInfo(msg, [rent]);
        string hex = CdsHex(msg);
        Check(hex.Length == 56 * 2 && hex.StartsWith(AdmLe32(2) + AdmLe16(1) + AdmLe16(0) + "EA07030001000400050006" + "00C0CF6A00", StringComparison.Ordinal),
              "rent info layout: " + hex);

        // Open market.
        InstanceOpenMarket market = CdsRecord<InstanceOpenMarket>(scope, ShardTableSlot.OpenMarket);
        market.JID = 1;
        market.PersnalID = 2;
        market.CharName16 = "Hero";
        market.Status = 3;
        market.RefItemID = 4;
        market.TidGroupID = 5;
        market.ItemClass = 6;
        market.ItemID = 7;
        market.SellCnt = 8;
        market.RegDate = CdsTime(1);
        market.EndDate = CdsTime(2);
        market.Price = 9;
        market.Deposit = 10;
        market.SellFee = 99;
        market.UseCash = 11;
        market.Serial64 = 12;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteOpenMarketRows(msg, [market]);
        AdmRead(msg);
        Check(msg.ReadUInt32() == 1 && msg.ReadUInt32() == 2 && AdmText(msg) == "Hero" && msg.ReadByte() == 3 && msg.ReadUInt32() == 4 &&
              msg.ReadUInt32() == 5 && msg.ReadByte() == 6 && CdsRead64(msg) == 7 && msg.ReadUInt32() == 8 && msg.ReadBytes(32).Length == 32 &&
              CdsRead64(msg) == 9 && CdsRead64(msg) == 10 && msg.ReadUInt32() == 11 && CdsRead64(msg) == 12, "open market layout");
        CdsCheckEnd(msg, "open market row ends");

        // Pets.
        InstanceCOS pet = CdsRecord<InstanceCOS>(scope, ShardTableSlot.COS);
        pet.ID = 70;
        pet.RefCharID = 1900;
        pet.CharName = "Wolf";
        pet.State = 2;
        pet.Lvl = 9;
        pet.ExpOffset = 1000;
        pet.HGP = 300;
        pet.RentEndTime = CdsTime(4);
        msg = CdsMsg();
        CharDataSelectorQuery.WritePet(msg, pet);
        Check(CdsHex(msg) == AdmLe32(70) + AdmLe32(1900) + AdmStr("Wolf") + "0209" + "E803000000000000" + AdmLe16(300) + AdmStr("2026-3-4 4:5:6"),
              "pet layout");

        CdsGuildWriters(scope);
        CdsCampWriters(scope);
    }

    /// <summary>The hex of a written response (every part after its massive header byte).</summary>
    private static string CdsHex(MassiveMsg msg)
    {
        AdmRead(msg);
        System.Text.StringBuilder sb = new();
        try
        {
            for (;;)
                sb.Append(msg.ReadByte().ToString("X2"));
        }
        catch (MsgReadException)
        {
        }
        return sb.ToString();
    }

    private static void CdsCheckEnd(MassiveMsg msg, string what)
    {
        bool bEnd = false;
        try
        {
            msg.ReadByte();
        }
        catch (MsgReadException)
        {
            bEnd = true;
        }
        Check(bEnd, what);
    }

    private static void CdsGuildWriters(AdmScope scope)
    {
        DBLoaders.GuildData data = new();
        InstanceGuild guild = CdsRecord<InstanceGuild>(scope, ShardTableSlot.Guild);
        guild.ID = 10;
        guild.Name = "Lions";
        guild.Lvl = 3;
        guild.GatheredSP = 500;
        guild.FoundationDate = CdsTime(1);
        guild.MasterCommentTitle = "T";
        guild.MasterComment = "C";
        guild.CurCrestRev = 4;
        guild.LastCrestRev = 5;
        guild.MercenaryAttr = 1;
        data.Guilds.Add(guild);
        InstanceGuildMember member = CdsRecord<InstanceGuildMember>(scope, ShardTableSlot.GuildMember);
        member.CharName = "Hero";
        member.CharLevel = 80;
        member.GP_Donation = 66;
        member.JoinDate = CdsTime(2);
        member.MemberClass = 1;
        member.Permission = 0xFF;
        member.Nickname = "Nick";
        data.Members.Add(member);

        // Without alliance and fortress: no ally part at all, fortress 0.
        MassiveMsg msg = CdsMsg();
        CharDataSelectorQuery.WriteGuildInfo(data, msg, (_, _) => throw new Exception("no ally select without alliance"), _ => { });
        string guildHex = AdmLe32(10) + AdmStr("Lions") + "03" + AdmLe32(500) + AdmStr("2026-3-1 4:5:6") + AdmStr("T") + AdmStr("C");
        string tailHex = AdmLe32(4) + AdmLe32(5) + "01" + AdmLe32(1) +
            AdmStr("Hero") + "50" + AdmLe32(66) + AdmStr("2026-3-2 4:5:6") + "01" + AdmLe32(0xFF) + AdmStr("Nick");
        Check(CdsHex(msg) == guildHex + AdmLe32(0) + tailHex, "guild without alliance");

        // With a fortress and an alliance of this guild, two others and an empty slot.
        InstanceSiegeFortress fortress = CdsRecord<InstanceSiegeFortress>(scope, ShardTableSlot.SiegeFortress);
        fortress.FortressID = 3;
        data.Fortresses.Add(fortress);
        InstanceAlliedClan alliance = CdsRecord<InstanceAlliedClan>(scope, ShardTableSlot.AlliedClan);
        alliance.SetAlly(0, 10);
        alliance.SetAlly(2, 20);
        alliance.SetAlly(5, 30);
        data.Alliances.Add(alliance);
        List<int> selected = [];
        int nFreed = 0;
        msg = CdsMsg();
        CharDataSelectorQuery.WriteGuildInfo(data, msg, (nID, allies) =>
        {
            selected.Add(nID);
            InstanceGuild ally = CdsRecord<InstanceGuild>(scope, ShardTableSlot.Guild);
            ally.Name = "G" + nID;
            ally.Lvl = (byte)nID;
            ally.FoundationDate = CdsTime(5);
            ally.GatheredSP = nID * 2;
            allies.Add(ally);
        }, allies =>
        {
            nFreed += allies.Count;
            allies.Clear();
        });
        string allyHex = AdmLe32(2) + AdmStr("G20") + "14" + AdmStr("2026-3-5 4:5:6") + AdmLe32(40) + AdmStr("G30") + "1E" + AdmStr("2026-3-5 4:5:6") + AdmLe32(60);
        Check(CdsHex(msg) == guildHex + AdmLe32(3) + tailHex + allyHex && selected.Count == 2 && selected[0] == 20 && selected[1] == 30 && nFreed == 2,
              "guild with fortress and alliance");
    }

    private static void CdsCampWriters(AdmScope scope)
    {
        DBLoaders.TrainingCampData data = new();
        MassiveMsg msg = CdsMsg();
        CharDataSelectorQuery.WriteTrainingCampInfo(data, msg);
        Check(CdsHex(msg).Length == 0, "no camp, nothing written");

        InstanceTrainingCamp camp = CdsRecord<InstanceTrainingCamp>(scope, ShardTableSlot.TrainingCamp);
        camp.ID = 8;
        camp.CreationDate = CdsTime(1);
        camp.Rank = 2;
        camp.GraduateCount = 3;
        camp.EvaluationPoint = 4;
        camp.LatestEvaluationDate = CdsTime(2);
        camp.CommentTitle = "T";
        camp.Comment = "C";
        data.Camps.Add(camp);
        foreach ((int nCharID, string name) in new[] { (100, "Mentor"), (101, "Pupil"), (100, "Twin") })
        {
            InstanceTrainingCampMember member = CdsRecord<InstanceTrainingCampMember>(scope, ShardTableSlot.TrainingCampMember);
            member.CharID = nCharID;
            member.CharName = name;
            member.JoinDate = CdsTime(3);
            member.MemberClass = 1;
            member.CharJoinedLevel = 10;
            member.CharCurLevel = 20;
            member.CharMaxLevel = 30;
            member.HonorPoint = 7;
            data.Members.Add(member);
        }
        foreach ((int nRecipient, int nDonor) in new[] { (101, 100), (0, 999) })
        {
            InstanceTrainingCampBuffStatus buff = CdsRecord<InstanceTrainingCampBuffStatus>(scope, ShardTableSlot.TrainingCampBuffStatus);
            buff.RecipientCharID = nRecipient;
            buff.DonorCharID = nDonor;
            buff.StartingTime = CdsTime(4);
            buff.RemainBuffPoint = 50;
            buff.BuffType = 2;
            data.Buffs.Add(buff);
        }
        msg = CdsMsg();
        CharDataSelectorQuery.WriteTrainingCampInfo(data, msg);
        string memberTail = AdmStr("2026-3-3 4:5:6") + "010A141E" + AdmLe32(7);
        string buffTail = AdmStr("2026-3-4 4:5:6") + AdmLe32(50) + "02";
        string expected = AdmLe32(8) + AdmStr("2026-3-1 4:5:6") + "02" + AdmLe32(3) + AdmLe32(4) + AdmStr("2026-3-2 4:5:6") + AdmStr("T") + AdmStr("C") +
            AdmLe32(3) + AdmStr("Mentor") + memberTail + AdmStr("Pupil") + memberTail + AdmStr("Twin") + memberTail +
            AdmLe32(2) + AdmStr("Pupil") + AdmStr("Mentor") + buffTail + AdmStr("") + AdmStr("") + buffTail;
        Check(CdsHex(msg) == expected, "training camp layout (the first name of an ID, gone members empty)");
    }
}
