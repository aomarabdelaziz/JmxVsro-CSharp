using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.Tests;

// The instance records of ServerCommon (InstanceRecords.cpp): column lists, the SQL text the table
// layer builds from them (expected strings written from CDBTableInfo::BuildSqlTemplates), the
// column setter / dirty bit rules, InitData, CopyTo, the rent info / binding option helpers and
// the ByteStream layouts of Write.
internal static partial class ServerCommonTests
{
    private const string TimeFormat = "convert(datetime, '%d-%d-%d %d:%d:%d')";

    // The asserts of the table layer and of ServerCommon go to the list while the scope is open.
    private sealed class AssertScope : IDisposable
    {
        private readonly Action<string>? _oldDb = DBAssert.Handler;
        private readonly Action<string>? _oldCommon = ServerCommonDiagnostics.AssertHandler;

        public AssertScope(List<string> asserts)
        {
            DBAssert.Handler = asserts.Add;
            ServerCommonDiagnostics.AssertHandler = asserts.Add;
        }

        public void Dispose()
        {
            DBAssert.Handler = _oldDb;
            ServerCommonDiagnostics.AssertHandler = _oldCommon;
        }
    }

    // Opens the table of a description from SQLColumns rows of its declared columns (in order,
    // ordinal 1..n; strings of their declared size or 17), plus the extra undeclared columns.
    private static DBTable OpenDescribedTable(DBRecordDescription description, params (string Name, DBColumnType Type)[] extra)
    {
        List<DBDescribedColumn> described = [];
        for (int i = 0; i < description.Columns.Count; ++i)
        {
            DBColumnDef def = description.Columns[i];
            int nSize = def.Type == DBColumnType.String && def.Size != 0 ? def.Size : 0;
            described.Add(DBDescribedColumn.Of(def.Name, def.Type, i + 1, nSize));
        }
        foreach ((string name, DBColumnType type) in extra)
            described.Add(DBDescribedColumn.Of(name, type, described.Count + 1));
        DBTable table = new();
        Check(table.OpenDescribed(description, described), "OpenDescribed " + description.TableName);
        return table;
    }

    private static string Names(DBRecordDescription description) => string.Join(",", description.Columns.Select(c => c.Name));

    private static string Groups(DBRecordDescription description) => string.Join(",", description.Columns.Select(c => c.Group));

    private static string Hex(ReadOnlySpan<byte> data) => Convert.ToHexString(data);

    /// <summary>Table names, flags, column order / groups / sizes of the descriptions and the registration lists.</summary>
    public static void RecordsDescriptions()
    {
        Check(InstancePC.Table.TableName == "_CHAR" && InstancePC.Table.Flags == (DBTableFlags.Update | DBTableFlags.Flag04), "_CHAR flags");
        Check(Names(InstancePC.Table) ==
              "CharID,Deleted,RefObjID,CharName16,NickName16,Scale,CurLevel,MaxLevel,ExpOffset,SExpOffset,Strength,Intellect," +
              "RemainGold,RemainSkillPoint,RemainStatPoint,RemainHwanCount,GatheredExpPoint,HP,MP,LatestRegion,PosX,PosY,PosZ," +
              "AppointedTeleport,AutoInvestExp,InventorySize,DailyPK,TotalPK,PKPenaltyPoint,GuildID,LastLogout,TelRegion,TelPosX," +
              "TelPosY,TelPosZ,DiedRegion,DiedPosX,DiedPosY,DiedPosZ,WorldID,TelWorldID,DiedWorldID,HwanLevel", "_CHAR columns");
        Check(Groups(InstancePC.Table) == "0,1,1,1,7,1,2,2,2,2,2,2,3,4,4,4,4,6,6,5,5,5,5,7,7,8,9,9,9,1,10,11,11,11,11,12,12,12,12,5,11,12,13",
              "_CHAR groups");
        Check(InstancePC.Table.Columns[30].Type == DBColumnType.Timestamp && InstancePC.Table.Columns[20].Type == DBColumnType.Float &&
              InstancePC.Table.Columns[8].Type == DBColumnType.Int64 && InstancePC.Table.Columns[10].Type == DBColumnType.Short &&
              InstancePC.Table.Columns[1].Type == DBColumnType.Byte, "_CHAR types");

        Check(Names(InstanceItem.Table) ==
              "ID64,RefItemID,OptLevel,Variance,Data,CreaterName,MagParamNum,MagParam1,MagParam2,MagParam3,MagParam4,MagParam5," +
              "MagParam6,MagParam7,MagParam8,MagParam9,MagParam10,MagParam11,MagParam12,Serial64", "_ITEMS columns");
        Check(Groups(InstanceItem.Table) == "0,1,3,4,2,1,5,5,5,5,5,5,5,5,5,5,5,5,5,1", "_ITEMS groups");

        Check(InstanceGuild.Table.TableName == "_GUILD", "_GUILD name");
        Check(Names(InstanceGuild.Table) ==
              "ID,Name,Lvl,GatheredSP,FoundationDate,Alliance,MasterCommentTitle,MasterComment,Booty,LastCrestRev,CurCrestRev,MercenaryAttr",
              "_GUILD columns");
        Check(Groups(InstanceGuild.Table) == "0,1,2,3,1,4,5,5,6,7,7,8", "_GUILD groups");

        // _Memo: the declared size 1000 of Message stays in the columns after it.
        Check(string.Join(",", InstanceMemo.Table.Columns.Select(c => c.Size)) == "0,0,1000,1000,1000,1000", "_Memo sizes");

        Check(Names(InstanceAlliedClan.Table) == "ID,Ally1,Ally2,Ally3,Ally4,Ally5,Ally6,Ally7,Ally8,LastCrestRev,CurCrestRev", "_ALLIEDCLANS");
        Check(Names(InstanceGuildWar.Table) == "ID,WarType,VictoryPointIndex,LodgedGold,WarEndTime,Guild1,Guild2,PointGain1,PointGain2,Data1,Data2",
              "_GUILDWAR");
        Check(InstanceInventory.Table.Flags == DBTableFlags.Flag04 && InstanceGPHistory.Table.Flags == (DBTableFlags)0x16 &&
              InstanceCollectionBook.Table.Flags == (DBTableFlags)0x6 && InstanceServerEventReward.Table.Flags == (DBTableFlags)0x17 &&
              InstanceAssociatedReputation.Table.Flags == (DBTableFlags)0x15 && InstanceSiegeFortressRequest.Table.Flags == (DBTableFlags)0x15 &&
              InstanceLogItem.Table.Flags == DBTableFlags.Flag04, "flags");

        // The registration lists: order, slots, flags.
        Check(string.Join(",", ShardTableLists.InstanceCommon.Select(t => t.Description.TableName)) ==
              "_USER,_CHAR,_INVENTORY,_ITEMS,_CHARCOS,_GUILD,_GPHistory,_GUILDMEMBER,_ALLIEDCLANS,_GUILDWAR,_CHARSKILL," +
              "_CHARSKILLMASTERY,_CHEST,_Friend,_Memo,_CHARQUEST,_INVCOS,_GUILDCHEST,_CharInstanceWorldData,_CharTrijob," +
              "_TRAININGCAMP,_TRAININGCAMPMEMBER,_TRAININGCAMPBUFFSTATUS,_SiegeFortress,_SiegeFortressRequest," +
              "_SIEGEFORTRESSSTRUCT,_INVENTORYFORAVATAR,_INVENTORYFORLINKEDSTORAGE,_BindingOptionWithItem,_RentItemInfo,_OpenMarket",
              "InstanceCommon tables");
        Check(string.Join(",", ShardTableLists.InstanceCommon.Select(t => t.Slot)) ==
              "0,1,2,4,7,11,15,12,13,14,5,6,3,20,21,10,8,32,26,31,22,23,25,37,40,42,46,48,51,52,56", "InstanceCommon slots");
        Check(ShardTableLists.InstanceCommon.All(t => t.MultiThreaded && t.Describe), "InstanceCommon flags");
        Check(string.Join(",", ShardTableLists.InstanceMode1.Select(t => t.Description.TableName + ":" + t.Slot)) ==
              "_DELETEDCHAR:16,_AssociationReputation:50,_ServerEvent:53,_ServerEventReward:54,_CharCollectionBook:55", "InstanceMode1");
        Check(string.Join(",", ShardTableLists.LogMode1.Select(t => t.Description.TableName + ":" + t.Slot)) ==
              "_LOGEVENTCHAR:0,_LOGEVENTITEM:1,_LOGEVENTSIEGEFORTRESS:3,_LOGSERVEREVENT:5,_LogSchedule:6", "LogMode1");
    }

    /// <summary>The templates of _CHAR, group and all-groups UPDATE texts of a record, the key statements.</summary>
    public static void RecordsCharSql()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);
        DBTable table = OpenDescribedTable(InstancePC.Table);
        DBTableInfo info = table.Info;
        Check(info.KeyWhere == "WHERE CharID=%d", "_CHAR key");
        Check(info.Select == "SELECT * FROM _CHAR WHERE CharID=%d", "_CHAR select");
        Check(info.SelectNoLock == "SELECT * FROM _CHAR WITH (NOLOCK) WHERE CharID=%d", "_CHAR select nolock");
        Check(info.Count == "SELECT COUNT(CharID) FROM _CHAR WHERE CharID=%d", "_CHAR count");
        Check(info.Insert.Length == 0 && info.Delete.Length == 0, "_CHAR no insert / delete");
        Check(info.Groups[5].Set == "LatestRegion=%d,PosX=%f,PosY=%f,PosZ=%f,WorldID=%d", "_CHAR group 5 set");
        Check(info.Groups[5].Update == "UPDATE _CHAR SET LatestRegion=%d,PosX=%f,PosY=%f,PosZ=%f,WorldID=%d WHERE CharID=%d", "_CHAR group 5");
        Check(info.Groups[10].Update == "UPDATE _CHAR SET LastLogout=" + TimeFormat + " WHERE CharID=%d", "_CHAR group 10");
        Check(info.UpdateAll ==
              "UPDATE _CHAR SET Deleted=%u,RefObjID=%d,CharName16='%s',Scale=%u,GuildID=%d," +
              "CurLevel=%u,MaxLevel=%u,ExpOffset=%I64d,SExpOffset=%d,Strength=%d,Intellect=%d," +
              "RemainGold=%I64d," +
              "RemainSkillPoint=%d,RemainStatPoint=%d,RemainHwanCount=%u,GatheredExpPoint=%d," +
              "LatestRegion=%d,PosX=%f,PosY=%f,PosZ=%f,WorldID=%d," +
              "HP=%d,MP=%d," +
              "NickName16='%s',AppointedTeleport=%d,AutoInvestExp=%u," +
              "InventorySize=%d," +
              "DailyPK=%u,TotalPK=%d,PKPenaltyPoint=%d," +
              "LastLogout=" + TimeFormat + "," +
              "TelRegion=%d,TelPosX=%f,TelPosY=%f,TelPosZ=%f,TelWorldID=%d," +
              "DiedRegion=%d,DiedPosX=%f,DiedPosY=%f,DiedPosZ=%f,DiedWorldID=%d," +
              "HwanLevel=%u WHERE CharID=%d", "_CHAR update all");

        InstancePC pc = table.CreateRecord<InstancePC>();
        pc.CharID = 7;
        Check(pc.Dirty == 0, "key column: no dirty bit");
        pc.PosX = 1.5f;
        pc.PosZ = -2.25f;
        pc.WorldID = 1;
        Check(pc.Dirty == 1UL << 5, "group 5 dirty");
        Check(pc.BuildUpdate(info, out string sql, 5) == 1 &&
              sql == "UPDATE _CHAR SET LatestRegion=0,PosX=1.500000,PosY=0.000000,PosZ=-2.250000,WorldID=1 WHERE CharID=7", "group 5 update: " + sql);
        Check(pc.Dirty == 0, "group 5 cleared");
        Check(pc.BuildUpdate(info, out _, 5) == 0, "clean group");

        pc.SetHP(100);
        pc.SetMP(50);
        pc.HwanLevel = 3;
        pc.GuildID = 9;
        Check(pc.Dirty == ((1UL << 6) | (1UL << 13)), "groups 6 and 13 dirty");
        Check(pc.BuildUpdate(info, out sql, -1) == 1 && sql == "UPDATE _CHAR SET HP=100,MP=50,HwanLevel=3 WHERE CharID=7", "update all dirty: " + sql);
        Check(pc.Dirty == 0, "all cleared");

        pc.LastLogout = DBTimestamps.Of(2024, 5, 6, 7, 8, 9);
        Check(pc.BuildUpdate(info, out sql, 10) == 1 &&
              sql == "UPDATE _CHAR SET LastLogout=convert(datetime, '2024-5-6 7:8:9') WHERE CharID=7", "timestamp update: " + sql);

        Check(table.BuildSelectByKeySql(0, 7) == "SELECT * FROM _CHAR WHERE CharID=7", "select by key");
        Check(table.BuildSelectByKeySql(1, 7) == "SELECT * FROM _CHAR WITH (NOLOCK) WHERE CharID=7", "select by key nolock");
        Check(table.BuildSelectByKeySql(0) == null, "wrong key count");
        Check(table.BuildCountSql(7) == "SELECT COUNT(CharID) FROM _CHAR WHERE CharID=7", "count");
        Check(table.BuildDeleteSql(7) == null, "_CHAR has no delete");
        Check(asserts.Count == 0, "no assert: " + string.Join(" | ", asserts));
    }

    /// <summary>_ITEMS with an undeclared column (explicit SELECT list in group order) and the magic parameter group.</summary>
    public static void RecordsItemSql()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);
        DBTable table = OpenDescribedTable(InstanceItem.Table, ("UnusedColumn", DBColumnType.Int));
        DBTableInfo info = table.Info;
        string magParams = string.Join(",", Enumerable.Range(1, 12).Select(i => "MagParam" + i));
        Check(info.Select == "SELECT ID64,RefItemID,CreaterName,Serial64,Data,OptLevel,Variance,MagParamNum," + magParams +
              " FROM _ITEMS WHERE ID64=%I64d", "_ITEMS select: " + info.Select);
        Check(info.Count == "SELECT COUNT(ID64) FROM _ITEMS WHERE ID64=%I64d", "_ITEMS count");
        Check(info.Groups[5].Update == "UPDATE _ITEMS SET MagParamNum=%u," +
              string.Join(",", Enumerable.Range(1, 12).Select(i => "MagParam" + i + "=%I64d")) + " WHERE ID64=%I64d", "_ITEMS group 5");
        Check(info.Groups[3].Update == "UPDATE _ITEMS SET OptLevel=%u WHERE ID64=%I64d", "_ITEMS group 3");

        InstanceItem item = table.CreateRecord<InstanceItem>();
        item.ID64 = 0x100000001;
        item.MagParamNum = 2;
        item.SetMagParam(0, 5);
        item.SetMagParam(1, -1);
        item.SetMagParam(12, 1);
        Check(asserts.Count == 1, "index 12 asserts");
        asserts.Clear();
        Check(item.BuildUpdate(info, out string sql, 5) == 1 &&
              sql == "UPDATE _ITEMS SET MagParamNum=2,MagParam1=5,MagParam2=-1," +
                     string.Join(",", Enumerable.Range(3, 10).Select(i => "MagParam" + i + "=0")) + " WHERE ID64=4294967297", "magic update: " + sql);
        Check(table.BuildSelectByKeySql(0, 4294967297L) ==
              "SELECT ID64,RefItemID,CreaterName,Serial64,Data,OptLevel,Variance,MagParamNum," + magParams + " FROM _ITEMS WHERE ID64=4294967297",
              "_ITEMS select by key");
        Check(asserts.Count == 0, "no assert: " + string.Join(" | ", asserts));
    }

    /// <summary>_GUILD strings, two-column keys, insert / delete templates, tables without key or update statement.</summary>
    public static void RecordsOtherSql()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);

        DBTable guilds = OpenDescribedTable(InstanceGuild.Table);
        Check(guilds.Info.Groups[5].Update == "UPDATE _GUILD SET MasterCommentTitle='%s',MasterComment='%s' WHERE ID=%d", "_GUILD group 5");
        InstanceGuild guild = guilds.CreateRecord<InstanceGuild>();
        guild.ID = 5;
        guild.Name = "Guild";
        Check(guild.Dirty == 0, "group 1: no dirty bit");
        guild.MasterCommentTitle = "t";
        guild.MasterComment = "c";
        Check(guild.BuildUpdate(guilds.Info, out string sql, 5) == 1 &&
              sql == "UPDATE _GUILD SET MasterCommentTitle='t',MasterComment='c' WHERE ID=5", "_GUILD notice: " + sql);
        guild.Lvl = 3;
        guild.MercenaryAttr = 1;
        Check(guild.BuildUpdate(guilds.Info, out sql, -1) == 1 && sql == "UPDATE _GUILD SET Lvl=3,MercenaryAttr=1 WHERE ID=5", "_GUILD all: " + sql);

        DBTable members = OpenDescribedTable(InstanceGuildMember.Table);
        Check(members.Info.KeyWhere == "WHERE GuildID=%d AND CharID=%d", "_GUILDMEMBER key");
        Check(members.Info.Count == "SELECT COUNT(GuildID) FROM _GUILDMEMBER WHERE GuildID=%d AND CharID=%d", "_GUILDMEMBER count");
        Check(members.BuildCountSql(1, 2) == "SELECT COUNT(GuildID) FROM _GUILDMEMBER WHERE GuildID=1 AND CharID=2", "_GUILDMEMBER count sql");

        DBTable rewards = OpenDescribedTable(InstanceServerEventReward.Table);
        Check(rewards.Info.Insert == "INSERT INTO _ServerEventReward(ServerEventID,RewardID,RemainRewardTime ) VALUES(%d,%d,%d )", "reward insert");
        Check(rewards.Info.Delete == "DELETE FROM _ServerEventReward", "reward delete");
        Check(rewards.BuildDeleteSql(3) == "DELETE FROM _ServerEventReward WHERE ServerEventID=3", "reward delete sql");
        Check(rewards.Info.UpdateAll == "UPDATE _ServerEventReward SET RewardID=%d,RemainRewardTime=%d WHERE ServerEventID=%d", "reward update all");

        DBTable history = OpenDescribedTable(InstanceGPHistory.Table);
        Check(history.Info.Insert == "INSERT INTO _GPHistory(ID,GuildID,UsedTime,CharName,UsedGP,Reason ) VALUES(%d,%d," + TimeFormat + ",'%s',%d,%u )",
              "_GPHistory insert");
        Check(history.Info.UpdateAll.Length == 0 && history.Info.Groups[2].Update.Length == 0, "_GPHistory: no update");

        DBTable deleted = OpenDescribedTable(InstanceDeletedChar.Table);
        InstanceDeletedChar del = deleted.CreateRecord<InstanceDeletedChar>();
        del.CharID = 1;
        del.UserJID = 3;
        del.DeletedDate = DBTimestamps.Of(2024, 5, 6, 7, 8, 9);
        Check(del.BuildUpdate(deleted.Info, out sql, 2) == 1 &&
              sql == "UPDATE _DELETEDCHAR SET UserJID=3,DeletedDate=convert(datetime, '2024-5-6 7:8:9') WHERE CharID=1", "_DELETEDCHAR: " + sql);

        DBTable logs = OpenDescribedTable(InstanceLogChar.Table);
        Check(logs.Info.KeyWhere.Length == 0 && logs.Info.Count.Length == 0 && logs.Info.UpdateAll.Length == 0 && logs.Info.Insert.Length == 0,
              "_LOGEVENTCHAR: no key, no statement");
        Check(logs.Info.Select == "SELECT * FROM _LOGEVENTCHAR" && logs.Info.SelectNoLock == "SELECT * FROM _LOGEVENTCHAR WITH (NOLOCK)",
              "_LOGEVENTCHAR select");
        Check(logs.BuildSelectAllSql() == "SELECT * FROM _LOGEVENTCHAR", "_LOGEVENTCHAR select all");

        DBTable inventory = OpenDescribedTable(InstanceInventory.Table);
        Check(inventory.Info.Select == "SELECT * FROM _INVENTORY" && inventory.Info.UpdateAll.Length == 0, "_INVENTORY");
        Check(asserts.Count == 0, "no assert: " + string.Join(" | ", asserts));
    }

    // A record of a table without DBTABLE_UPDATE whose column has a regular setter.
    private sealed class NoUpdateRecord : DBRecord
    {
        public static readonly DBRecordDescription Table = new("_NoUpdate", DBTableFlags.Flag04, () => new NoUpdateRecord(),
            [DBColumnDef.Int("ID", 0), DBColumnDef.Int("A", 2)]);

        public NoUpdateRecord()
            : base(Table)
        {
        }

        public int A { get => GetInt32(1); set => SetInt32(1, value); }
    }

    /// <summary>The column setter rules: compare, dirty bit of the group, assert on a table without DBTABLE_UPDATE, plain stores.</summary>
    public static void RecordsSetters()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);

        InstancePC pc = new();
        pc.CurLevel = 5;
        Check(pc.Dirty == 1UL << 2 && pc.CurLevel == 5, "CurLevel group 2");
        pc.ClearAllDirty();
        pc.CurLevel = 5;
        Check(pc.Dirty == 0, "same value: no dirty bit");
        pc.GuildID = 4;
        pc.CharName16 = "Name";
        Check(pc.Dirty == 0 && pc.GuildID == 4 && pc.CharName16 == "Name", "group 1 stores without dirty bit");
        pc.NickName16 = "Nick";
        Check(pc.Dirty == 1UL << 7 && pc.GetNickName() == "Nick", "NickName16 group 7");
        pc.LastLogout = DBTimestamps.Of(2024, 1, 1) with { Fraction = 5 };
        pc.ClearAllDirty();
        pc.LastLogout = DBTimestamps.Of(2024, 1, 1) with { Fraction = 9 };
        Check(pc.Dirty == 0 && pc.LastLogout.Fraction == 5, "timestamp: the fraction is not compared");

        InstanceCOS cos = new();
        cos.CharName = "pet";
        Check(cos.Dirty == 1UL << 7, "COS CharName group 7");

        NoUpdateRecord record = new();
        record.A = 5;
        Check(asserts.Count == 1 && record.A == 0 && record.Dirty == 0, "no DBTABLE_UPDATE: assert, value kept");
        asserts.Clear();

        InstanceInventory slot = new();
        slot.Slot = 13;
        Check(slot.Slot == 13 && slot.GetSlot() == 13 && slot.Dirty == 0 && asserts.Count == 0, "slot: plain store");
        InstanceGPHistory history = new();
        history.CharName = "x";
        history.UsedGP = 10;
        Check(history.CharName == "x" && history.UsedGP == 10 && history.Dirty == 0 && asserts.Count == 0, "_GPHistory: plain stores");
        InstanceLogItem log = new();
        log.strDesc = "d";
        log.Gold = 1L << 40;
        Check(log.strDesc == "d" && log.Gold == 1L << 40 && asserts.Count == 0, "log: plain stores");

        InstanceSiegeFortress fortress = new();
        fortress.SetIntroduction("intro");
        fortress.SetIntroModifyPermission(1);
        Check(fortress.Introduction == "intro" && fortress.IntroductionModificationPermission == 1 &&
              fortress.Dirty == ((1UL << 7) | (1UL << 10)), "siege fortress introduction");

        InstanceGuildWar war = new();
        war.SetPointGain(1, 30);
        war.SetGuild(0, 8);
        Check(war.GetPointGain(1) == 30 && war.GetGuild(0) == 8 && war.Dirty == 1UL << 3, "guild war group 3");
        war.SetPointGain(2, 1);
        Check(asserts.Count == 1 && war.Data1 == 0, "PointGain index 2 asserts");
        asserts.Clear();

        InstanceAlliedClan clan = new();
        clan.SetAlly(7, 3);
        Check(clan.GetAlly(7) == 3 && clan.Dirty == 1UL << 2, "Ally8 group 2");
        clan.SetAlly(8, 1);
        Check(asserts.Count == 1, "Ally index 8 asserts");
    }

    /// <summary>InitData of several records: what is reset, how, and what is kept.</summary>
    public static void RecordsInitData()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);

        InstancePC pc = new();
        pc.CharID = 1;
        pc.CharName16 = "a";
        pc.NickName16 = "b";
        pc.HP = 3;
        pc.PosX = 1;
        pc.TelPosX = 2;
        pc.LastLogout = DBTimestamps.Of(2024, 1, 1);
        pc.RefObj = new RefObjCommon();
        pc.InitData();
        Check(pc.CharID == 0 && pc.CharName16.Length == 0 && pc.NickName16.Length == 0 && pc.HP == 0 && pc.PosX == 0, "PC reset");
        Check(pc.TelPosX == 2 && pc.LastLogout.Year == 2024, "PC: TelPosX and LastLogout kept");
        Check(pc.Dirty == 0 && pc.RefObj == null, "PC dirty / RefObj");

        InstanceCOS cos = new();
        cos.RentEndTime = new DBTimestamp(2020, 1, 2, 3, 4, 5, 9);
        cos.Lvl = 4;
        cos.InitData();
        Check(cos.RentEndTime == new DBTimestamp(0, 0, 0, 0, 0, 0, 9) && cos.Lvl == 0 && cos.Dirty == 0, "COS RentEndTime 0, fraction kept");

        InstanceRentItemInfo rent = new();
        rent.MeterRateTime = new DBTimestamp(2020, 1, 2, 3, 4, 5, 77);
        rent.nRentType = 3;
        rent.InitData();
        Check(rent.MeterRateTime == new DBTimestamp(2000, 1, 1, 0, 0, 0, 77) && rent.PeriodBeginTime == new DBTimestamp(2000, 1, 1, 0, 0, 0, 0) &&
              rent.nRentType == 0 && rent.Dirty == 0, "rent info times 2000-01-01");

        InstanceGuildWar war = new();
        war.WarEndTime = new DBTimestamp(2020, 1, 2, 3, 4, 5, 6);
        war.SetGuild(1, 4);
        war.InitData();
        Check(war.WarEndTime == default && war.GetGuild(1) == 0 && war.Dirty == 0, "guild war reset");

        InstanceGPHistory history = new();
        history.ID = 3;
        history.Reason = 2;
        history.UsedTime = DBTimestamps.Of(2024, 1, 1);
        history.InitData();
        Check(history.ID == 0 && history.Reason == 0 && history.UsedTime.Year == 2024, "_GPHistory: UsedTime kept");

        InstanceItem item = new();
        item.RentItemInfo = new InstanceRentItemInfo();
        item.AddBindingOption(1, new InstanceBindingOptionWithItem());
        item.SetMagParam(0, 4);
        item.InitData();
        Check(item.RentItemInfo == null && item.BindingOptions.Count == 1 && item.GetMagParam(0) == 4 && item.Dirty == 0,
              "item: rent info forgotten, options and magic parameters kept");

        InstanceInventory slot = new();
        slot.Slot = 4;
        slot.InitData();
        Check(slot.Slot == 0, "slot reset");
        Check(asserts.Count == 0, "no assert: " + string.Join(" | ", asserts));
    }

    /// <summary>CopyTo of _CHARCOS and _ITEMS (rent info and binding options copied into new records of their tables).</summary>
    public static void RecordsCopyTo()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);

        InstanceCOS src = new()
        {
            ID = 1, OwnerCharID = 2, RefCharID = 3, HP = 4, MP = 5, KeeperNPC = 6, State = 7, CharName = "pet", Lvl = 8, ExpOffset = 9,
            HGP = 10, PetOption = 11, RentEndTime = DBTimestamps.Of(2024, 2, 3),
        };
        InstanceCOS dest = new();
        src.CopyTo(dest);
        Check(dest.ID == 1 && dest.OwnerCharID == 2 && dest.RefCharID == 3 && dest.HP == 4 && dest.MP == 5 && dest.KeeperNPC == 6 &&
              dest.State == 7 && dest.CharName == "pet" && dest.Lvl == 8 && dest.ExpOffset == 9 && dest.HGP == 10 && dest.PetOption == 11 &&
              dest.RentEndTime == DBTimestamps.Of(2024, 2, 3), "COS copied");
        ulong expected = 0;
        for (int nGroup = 2; nGroup <= 11; ++nGroup)
            expected |= 1UL << nGroup;
        Check(dest.Dirty == expected, "COS copy dirty bits");

        DBTable rentTable = OpenDescribedTable(InstanceRentItemInfo.Table);
        DBTable optionTable = OpenDescribedTable(InstanceBindingOptionWithItem.Table);
        InstanceItem item = new() { ID64 = 99, RefItemID = 5, OptLevel = 3, CreaterName = "me", Serial64 = 1234, MagParamNum = 14 };
        item.RefObj = new RefObjItem();
        for (int i = 0; i < InstanceItem.MagParamCount; ++i)
            item.SetMagParam(i, 100 + i);
        InstanceRentItemInfo rent = rentTable.CreateRecord<InstanceRentItemInfo>();
        rent.nItemDBID = 99;
        rent.nRentType = 2;
        item.RentItemInfo = rent;
        for (byte i = 0; i < 3; ++i)
        {
            InstanceBindingOptionWithItem option = optionTable.CreateRecord<InstanceBindingOptionWithItem>();
            option.nItemDBID = 99;
            option.bOptType = (byte)(i < 2 ? 1 : 2);
            option.nSlot = i;
            option.nOptValue = 10 + i;
            item.AddBindingOption(option.bOptType, option);
        }

        InstanceItem copy = new() { ID64 = 55 };
        item.CopyTo(copy);
        Check(copy.ID64 == 0 && copy.RefItemID == 5 && copy.OptLevel == 3 && copy.CreaterName == "me" && copy.Serial64 == 1234, "item columns");
        Check(copy.MagParamNum == 12 && copy.GetMagParam(11) == 111 && ReferenceEquals(copy.RefObj, item.RefObj), "item magic parameters / RefObj");
        Check(copy.RentItemInfo != null && !ReferenceEquals(copy.RentItemInfo, rent) && copy.RentItemInfo.nItemDBID == 99 &&
              copy.RentItemInfo.nRentType == 2 && copy.RentItemInfo.Owner == rentTable, "rent info copied");
        Check(copy.BindingOptions[1].Count == 2 && copy.BindingOptions[2].Count == 1 && copy.BindingOptions[1][1]!.nSlot == 1 &&
              !ReferenceEquals(copy.BindingOptions[1][0], item.BindingOptions[1][0]) && copy.BindingOptions[2][0]!.Owner == optionTable,
              "binding options copied");

        // An option without a table asserts and is not copied.
        item.AddBindingOption(2, new InstanceBindingOptionWithItem());
        InstanceItem copy2 = new();
        item.CopyTo(copy2);
        Check(asserts.Count == 1 && copy2.BindingOptions[2].Count == 1, "option without a table");
        asserts.Clear();

        // _CHAR is never copied.
        new InstancePC().CopyTo(new InstancePC());
        Check(asserts.Count == 1, "PC CopyTo asserts");
    }

    /// <summary>The rent info / binding option helpers of ShardDB.cpp.</summary>
    public static void RecordsItemRentAndOptions()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);
        DBTable rentTable = OpenDescribedTable(InstanceRentItemInfo.Table);
        DBTable optionTable = OpenDescribedTable(InstanceBindingOptionWithItem.Table);

        InstanceItem item = new() { ID64 = 42 };
        Check(item.GetRentType() == 0 && item.GetRentItemDBID() == 0 && item.GetRentMeterRateTime() == DBTimestamps.Of(2000, 1, 1), "no rent info");
        Check(item.SetRentItemDBID(1) == 0 && asserts.Count == 1, "SetRentItemDBID without rent info");
        asserts.Clear();

        Check(item.CreatePackedRentInfo(null, (RefRentItem?)null) == 0 && asserts.Count == 1, "CreatePackedRentInfo without table");
        asserts.Clear();
        RentItemSource source = new(3, 1, 1, DBTimestamps.Of(2024, 1, 1), DBTimestamps.Of(2024, 2, 1), 30);
        Check(item.CreatePackedRentInfo(rentTable, source) == 1, "CreatePackedRentInfo");
        InstanceRentItemInfo rent = item.RentItemInfo!;
        Check(rent.nItemDBID == 42 && rent.nRentType == 3 && rent.nCanDelete == 1 && rent.nCanRecharge == 1 && rent.nPackingState == 1 &&
              rent.nPackingTime == 30 && rent.PeriodEndTime == DBTimestamps.Of(2024, 2, 1) && rent.IsDirty(2), "packed rent info");
        Check(item.GetRentPacking(out short nState, out int nTime) == 30 && nState == 1 && nTime == 30, "GetRentPacking");
        item.StartPackedRentMeter();
        Check(rent.nPackingState == 0 && rent.MeterRateTime.Year >= 2024 && rent.MeterRateTime.Fraction == 0, "meter started");

        // From a _RefRentItem row (period only: no PickValue draw).
        InstanceItem periodItem = new() { ID64 = 44 };
        RefRentItem row = new() { Flags = 1, B04 = 1, B05 = 1, Ts0C = DBTimestamps.Of(2024, 1, 1), Ts1C = DBTimestamps.Of(2024, 3, 1) };
        Check(periodItem.CreatePackedRentInfo(rentTable, row) == 1 && periodItem.GetRentType() == 1 && periodItem.GetRentCanDelete() == 1 &&
              periodItem.GetRentCanRecharge() == 0 && periodItem.RentItemInfo!.nPackingState == 0 && periodItem.GetRentItemDBID() == 44,
              "CreatePackedRentInfo from a row");
        periodItem.GetRentPeriod(out DBTimestamp periodBegin, out DBTimestamp periodEnd);
        Check(periodBegin == DBTimestamps.Of(2024, 1, 1) && periodEnd == DBTimestamps.Of(2024, 3, 1), "GetRentPeriod");

        InstanceItem other = new() { ID64 = 43 };
        InstanceRentItemInfo otherRent = rentTable.CreateRecord<InstanceRentItemInfo>();
        rent.CopyTo(otherRent);
        otherRent.nItemDBID = 43;
        Check(other.AttachRentInfo(rentTable.CreateRecord<InstanceRentItemInfo>()) == 0, "attach: other ID");
        Check(other.AttachRentInfo(otherRent) == 1 && other.AttachRentInfo(otherRent) == 0, "attach");
        Check(item.IsSameRent(other) && !item.IsSameRent(null), "same rent");
        otherRent.PeriodEndTime = DBTimestamps.Of(2024, 3, 1);
        Check(!item.IsSameRent(other), "other period");
        Check(item.SetRentItemDBID(77) == 1 && rent.nItemDBID == 77 && item.GetRentItemDBID() == 77, "SetRentItemDBID");

        item.ReleaseRentInfo();
        Check(item.RentItemInfo == null && rent.Owner == null, "ReleaseRentInfo");

        for (byte i = 0; i < 3; ++i)
        {
            InstanceBindingOptionWithItem option = optionTable.CreateRecord<InstanceBindingOptionWithItem>();
            option.bOptType = (byte)(i < 2 ? 1 : 2);
            option.nSlot = (byte)(5 + i);
            item.AddBindingOption(option.bOptType, option);
        }
        Check(item.FindBindingOption(6)?.nSlot == 6 && item.FindBindingOption(7) == null, "FindBindingOption (type 1 only)");
        Check(item.FindBindingOptions(2)?.Count == 1 && item.FindBindingOptions(3) == null, "FindBindingOptions");
        item.SetBindingOptionsDBID(1000);
        Check(item.BindingOptions.Values.All(l => l.All(o => o!.nItemDBID == 1000 && o.Dirty == 0)), "SetBindingOptionsDBID");
        InstanceBindingOptionWithItem first = item.BindingOptions[1][0]!;
        item.ReleaseBindingOptions();
        Check(item.BindingOptions.Count == 0 && first.Owner == null, "ReleaseBindingOptions");
        Check(asserts.Count == 0, "no assert: " + string.Join(" | ", asserts));
    }

    /// <summary>ByteStream bounds and strings, and the Write / Read layouts of the records.</summary>
    public static void RecordsByteStream()
    {
        List<string> asserts = [];
        using AssertScope scope = new(asserts);

        ByteStream small = new(3);
        bool bThrown = false;
        try
        {
            small.WriteDword(1);
        }
        catch (ByteStreamException)
        {
            bThrown = true;
        }
        Check(bThrown && small.WritePos == 0 && asserts.Count == 1, "write past the capacity");
        asserts.Clear();

        ByteStream text = new(16);
        text.WriteString("ab").WriteString(null);
        Check(Hex(text.Data) == "02006162" + "0000", "strings: " + Hex(text.Data));
        text.ReadString16(out string read);
        Check(read == "ab" && text.Read<ushort>() == 0 && text.Remaining == 0, "ReadString16");

        InstancePC pc = new() { RefObjID = 0x01020304, Scale = 7, HwanLevel = 9 };
        ByteStream stream = new(256);
        pc.Write(stream, 2);
        Check(Hex(stream.Data) == "040302010709", "PC mode 2: " + Hex(stream.Data));
        stream = new ByteStream(256);
        pc.Write(stream, 1);
        Check(stream.WritePos == 55, "PC mode 1 size " + stream.WritePos);

        InstanceBindingOptionWithItem option = new() { nItemDBID = 5, bOptType = 1, nSlot = 3, nOptID = 0x12345, nOptLvl = 2, nOptValue = 9, nParam1 = 0x77, nParam2 = 8 };
        stream = new ByteStream(64);
        option.Write(stream, 1);
        Check(Hex(stream.Data) == "03" + "45230200" + "77000000", "binding option mode 1: " + Hex(stream.Data));
        stream = new ByteStream(64);
        option.bOptType = 2;
        option.Write(stream, 4);
        Check(Hex(stream.Data) == "03" + "45230200" + "09000000", "binding option mode 4: " + Hex(stream.Data));
        stream = new ByteStream(64);
        option.Write(stream, 3);
        Check(stream.WritePos == 27, "binding option mode 3 size");
        InstanceBindingOptionWithItem readOption = new();
        readOption.Read(stream, 3);
        Check(readOption.nItemDBID == 5 && readOption.bOptType == 2 && readOption.nSlot == 3 && readOption.nOptID == 0x12345 &&
              readOption.nOptLvl == 2 && readOption.nOptValue == 9 && readOption.nParam1 == 0x77 && readOption.nParam2 == 8 &&
              readOption.Dirty == 0 && stream.Remaining == 0, "binding option read back");

        InstanceRentItemInfo rent = new() { nRentType = 2, nCanDelete = 1, nCanRecharge = 1, nPackingState = 1, nPackingTime = 10 };
        stream = new ByteStream(64);
        rent.Write(stream, 1);
        Check(Hex(stream.Data) == "02000000" + "0100" + "0100" + "58020000", "packed rent mode 1: " + Hex(stream.Data));
        rent = new InstanceRentItemInfo { nRentType = 1, PeriodBeginTime = DBTimestamps.Of(2024, 1, 2, 3, 4, 5), PeriodEndTime = DBTimestamps.Of(2024, 2, 1) };
        stream = new ByteStream(64);
        rent.Write(stream, 3);
        uint tBegin = (uint)new DateTimeOffset(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Local)).ToUnixTimeSeconds();
        uint tEnd = (uint)new DateTimeOffset(new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Local)).ToUnixTimeSeconds();
        Check(stream.WritePos == 14 && BitConverter.ToUInt32(stream.Buffer, 6) == tBegin && BitConverter.ToUInt32(stream.Buffer, 10) == tEnd,
              "rent period mode 3");
        stream = new ByteStream(64);
        rent.Write(stream, 4);
        Check(stream.WritePos == 0 && asserts.Count == 1, "rent mode 4 asserts");
        asserts.Clear();

        InstanceItem item = new() { RefItemID = 0x10, OptLevel = 2, Variance = 3, Data = 4, CreaterName = "c", Serial64 = 5, MagParamNum = 2 };
        item.SetMagParam(0, 6);
        item.SetMagParam(1, 7);
        stream = new ByteStream(256);
        item.Write(stream, 3);
        Check(Hex(stream.Data) == "10000000" + "02" + "0300000000000000" + "04000000" + "010063" + "0500000000000000" + "02" +
              "0600000000000000" + "0700000000000000", "item mode 3: " + Hex(stream.Data));
        InstanceItem readItem = new();
        readItem.Read(stream, 3, new ReferenceData());
        Check(stream.Remaining == 0 && readItem.RefItemID == 0x10 && readItem.OptLevel == 2 && readItem.Variance == 3 && readItem.Data == 4 &&
              readItem.CreaterName == "c" && readItem.Serial64 == 5 && readItem.MagParamNum == 2 && readItem.GetMagParam(1) == 7 &&
              readItem.Dirty == 0, "item read back");
        bThrown = false;
        try
        {
            item.Write(new ByteStream(64), 1);
        }
        catch (ByteStreamException)
        {
            bThrown = true;
        }
        Check(bThrown && asserts.Count == 1, "item mode 1 without reference object");
        asserts.Clear();

        InstanceGuild guild = new() { ID = 2, Lvl = 3, Name = "g" };
        stream = new ByteStream(64);
        guild.Serialize(stream, 0x07);
        Check(Hex(stream.Data) == "02000000" + "010067" + "03", "guild serialize");
        Check(asserts.Count == 0, "no assert: " + string.Join(" | ", asserts));
    }
}
