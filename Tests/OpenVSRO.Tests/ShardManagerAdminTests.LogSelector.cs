using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerFramework;
using OpenVSRO.ShardManager.Admin;

namespace OpenVSRO.Tests;

// The log selector (AQ_LogSelector, 0x4001) and the statement jobs (AQ_Statistics 0x4005,
// AQ_UserDataSelector 0x4008, AQ_TrijobRanking 0x400C) of the SMC console.
internal static partial class ShardManagerAdminTests
{
    /// <summary>A log selector request after the header: {type, sub type, name, from, to, filter text}.</summary>
    private static Msg LselRequest(byte byType, byte bySub, string name = "Hero", string from = "2026-01-01", string to = "2026-02-01", string filter = "") =>
        AdmRequest(0x4001).WriteByte(byType).WriteByte(bySub).WriteString(name).WriteString(from).WriteString(to).WriteString(filter);

    /// <summary>The code names of the item filters (ITEM_MALL_PREMIUM_GOLDTIME 501, ITEM_PRE_GOLTAM_4W 502, ITEM_X 77).</summary>
    private static int? LselFindItem(string codeName) => codeName switch
    {
        "ITEM_MALL_PREMIUM_GOLDTIME" => 501,
        "ITEM_PRE_GOLTAM_4W" => 502,
        "ITEM_X" => 77,
        _ => null,
    };

    public static void LogSelectorRequests()
    {
        using AdmScope scope = new();
        List<MassiveMsg> sink = [];

        LogSelectorQuery job = scope.Job<LogSelectorQuery>(sink);
        Check(job.ReadRequest(LselRequest(1, 0), 9) && job.LogType == 1 && job.SubType == 0 && job.CharName == "Hero" &&
              job.From == "2026-01-01" && job.To == "2026-02-01" && job.Top == 0 && job.RequestID == 7 && job.Operator == "gm",
              "character log request");
        Check(job.Desc == "Querying Log [Character] (Create and Delete) : [ CharName Hero ]", "character log description");

        job = scope.Job<LogSelectorQuery>(sink);
        Check(job.ReadRequest(LselRequest(2, 16, filter: "ITEM_X"), 9) && job.FilterText == "ITEM_X" && job.Top == 0 &&
              job.Desc == "Querying Log [Item] (CodeName) : [ CharName Hero ]", "item log request (no top)");

        job = scope.Job<LogSelectorQuery>(sink);
        Check(job.ReadRequest(LselRequest(4, 0, filter: "-123").WriteUInt32(20), 9) && job.Top == 20 && job.FilterText == "-123" &&
              job.Desc == "Querying Log [Item Serial History] : [ CharName Hero ]", "serial request");
        job = scope.Job<LogSelectorQuery>(sink);
        Check(job.ReadRequest(LselRequest(4, 0, filter: "").WriteUInt32(0), 9), "an empty serial passes (as in the C++)");

        // A serial that is not a number, a missing top and a short message: result 5.
        job = scope.Job<LogSelectorQuery>(sink);
        Check(!job.ReadRequest(LselRequest(4, 0, filter: "1 OR 1=1").WriteUInt32(20), 9) && job.Result == AdminQueryResults.Injection,
              "serial injection refused");
        job = scope.Job<LogSelectorQuery>(sink);
        Check(!job.ReadRequest(LselRequest(4, 0, filter: "12--"), 9) && job.Result == AdminQueryResults.Injection, "minus inside a serial");
        job = scope.Job<LogSelectorQuery>(sink);
        Check(!job.ReadRequest(LselRequest(4, 0, filter: "12"), 9) && job.Result == AdminQueryResults.Injection, "serial without top");
        job = scope.Job<LogSelectorQuery>(sink);
        Check(!job.ReadRequest(AdmRequest(0x4001).WriteByte(1).WriteByte(0).WriteString("Hero"), 9) &&
              job.Result == AdminQueryResults.Injection && job.Desc.Length == 0, "short request");
        Check(LogSelectorQuery.IsSerialNumber("0123456789") && LogSelectorQuery.IsSerialNumber("-") && !LogSelectorQuery.IsSerialNumber("+1") &&
              !LogSelectorQuery.IsSerialNumber("1.5"), "serial check");

        // The session and the relay of the request.
        job = scope.Job<LogSelectorQuery>(sink);
        Check(!job.ReadRequest(AdmRequest(0x4001, dwSession: 0), 9) && job.Result == AdminQueryResults.NoSession, "no session");
        job = scope.Job<LogSelectorQuery>(sink);
        Check(!job.ReadRequest(LselRequest(1, 0), 0) && job.Result == AdminQueryResults.NoRelay, "no relay");

        // A refused request is answered with "Failed to Init" and its result.
        job = scope.Job<LogSelectorQuery>(sink);
        sink.Clear();
        Check(!job.ReadRequest(LselRequest(4, 0, filter: "x").WriteUInt32(1), 9), "refused");
        job.OnInitFailed(LogSelectorQuery.ResponseOpcode);
        MassiveMsg answer = AdmRead(sink[0]);
        Check(sink.Count == 1 && answer.Opcode == LogSelectorQuery.ResponseOpcode && AdmText(answer) == "Failed to Init" &&
              answer.ReadByte() == 2 && answer.ReadByte() == AdminQueryResults.Injection, "init failed answer");

        // ReleaseId: the request is reset, the description stays.
        job = scope.Job<LogSelectorQuery>(sink);
        Check(job.ReadRequest(LselRequest(4, 0, filter: "5").WriteUInt32(3), 9), "request before release");
        job.ReturnToPool();
        Check(job.LogType == 0xFF && job.SubType == 0 && job.Top == 0 && job.CharName.Length == 0 && job.From.Length == 0 &&
              job.To.Length == 0 && job.FilterText.Length == 0 && job.Result == AdminQueryResults.Failed && job.SessionID == 0 &&
              job.Desc == "Querying Log [Item Serial History] : [ CharName Hero ]", "release resets");

        // Descriptions.
        Check(LogSelectorQuery.BuildDescription(1, 0xFF, "A") == "Querying Log [Character] (ALL) : [ CharName A ]" &&
              LogSelectorQuery.BuildDescription(1, 5, "A") == "Querying Log [Character] (Item Exchange) : [ CharName A ]" &&
              LogSelectorQuery.BuildDescription(1, 10, "A") == "Querying Log [Character] (INVALID!!!) : [ CharName A ]" &&
              LogSelectorQuery.BuildDescription(1, 18, "A") == "Querying Log [Character] (Event Skill Exp) : [ CharName A ]", "character descriptions");
        Check(LogSelectorQuery.BuildDescription(2, 12, "") == "Querying Log [Item] (Guild Chest) : [ CharName  ]" &&
              LogSelectorQuery.BuildDescription(2, 33, "B") == "Querying Log [Item] (Magic Cube) : [ CharName B ]" &&
              LogSelectorQuery.BuildDescription(2, 19, "B") == "Querying Log [Item] (INVALID!!!) : [ CharName B ]" &&
              LogSelectorQuery.BuildDescription(2, 0xFF, "B") == "Querying Log [Item] (ALL) : [ CharName B ]", "item descriptions");
        Check(LogSelectorQuery.BuildDescription(3, 7, "C") == "Querying Log [Quest] : [ CharName C ]" &&
              LogSelectorQuery.BuildDescription(5, 0, "C") == " [INVALID!!!] : [ CharName C ]", "quest and invalid descriptions");
        job = scope.Job<LogSelectorQuery>(sink);
        Check(job.ReadRequest(LselRequest(9, 0), 9) && job.Desc == " [INVALID!!!] : [ CharName Hero ]", "unknown log type read (refused in Execute)");
        Check(scope.Asserts.Count == 0, "no asserts");
    }

    public static void LogSelectorQueries()
    {
        using AdmScope scope = new();

        Check(LogSelectorQuery.IsCharIdNotRequired(1, 9) && LogSelectorQuery.IsCharIdNotRequired(2, 17) && LogSelectorQuery.IsCharIdNotRequired(4, 0) &&
              !LogSelectorQuery.IsCharIdNotRequired(1, 17) && !LogSelectorQuery.IsCharIdNotRequired(2, 9) && !LogSelectorQuery.IsCharIdNotRequired(3, 9),
              "char ID not required");

        // The character event filters.
        string[] charFilters =
        [
            "AND EventID IN (1,2,3) ORDER BY EVENTTIME", "AND EventID IN (4,5,6,9,11) ORDER BY EVENTTIME",
            "AND EventID IN (19,20,21) ORDER BY EVENTTIME", "AND EventID IN (22,23) ORDER BY EVENTTIME",
            "AND EventID IN (24,25) ORDER BY EVENTTIME", " ORDER BY EVENTTIME", "AND EventID IN (90,91,92) ORDER BY EVENTTIME",
            "AND EventID >= 60 AND EventID <= 85 ORDER BY EVENTTIME", "AND EventID >= 26 AND EventID <= 29 ORDER BY EVENTTIME",
            "AND CharID = 0 AND EventID = 199 ORDER BY EVENTTIME",
        ];
        for (int i = 0; i < charFilters.Length; ++i)
            Check(LogSelectorQuery.BuildCharEventFilter((byte)i) == charFilters[i], "character filter " + i);
        Check(LogSelectorQuery.BuildCharEventFilter(13) == "AND EventID >= 102 AND EventID <= 115 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildCharEventFilter(14) == "AND EventID IN (230,231,232,233,235,236,237) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildCharEventFilter(17) == "AND EventID = 239 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildCharEventFilter(18) == "AND EventID = 240 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildCharEventFilter(19) == "AND EventID = 243 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildCharEventFilter(0xFF) == " ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildCharEventFilter(12) == " ORDER BY EVENTTIME", "character filters 13 .. 0xFF");

        // The item event filters.
        Func<string, int?> find = LselFindItem;
        Check(LogSelectorQuery.BuildItemEventFilter(0, "", find) ==
              "AND ((Operation >= 10 AND Operation <= 15) OR Operation IN (40,41)) AND TargetStorage = 0 ORDER BY EVENTTIME", "item filter 0");
        Check(LogSelectorQuery.BuildItemEventFilter(6, "", find) ==
              "AND ((Operation >= 10 AND Operation <= 15 AND TargetStorage = 3) OR (Operation >= 20 AND Operation <= 23)) ORDER BY EVENTTIME", "item filter 6");
        Check(LogSelectorQuery.BuildItemEventFilter(8, "", find) ==
              "AND Operation IN (90,91,130,131,132,133,134,135,136,137,138,139) ORDER BY EVENTTIME", "item filter 8");
        Check(LogSelectorQuery.BuildItemEventFilter(12, "", find) ==
              "AND ((Operation >= 10 AND Operation <= 15 AND TargetStorage = 4) OR (Operation >= 118 AND Operation <= 119)) ORDER BY EVENTTIME",
              "guild chest filter");
        Check(LogSelectorQuery.BuildItemEventFilter(16, "ITEM_X", find) == "AND ItemRefID = 77 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(16, "ITEM_NONE", find) == " ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(16, "", find) == " ORDER BY EVENTTIME", "code name filter");
        Check(LogSelectorQuery.BuildItemEventFilter(19, "", find) ==
              "and  ( Operation IN (121, 122, 123)  or ( Operation IN (100, 101, 102, 103, 104, 110, 111) AND ItemRefID IN (501, 502)) ) ORDER BY EVENTTIME",
              "premium filter");
        Check(scope.Asserts.Count == 0, "no asserts yet");
        Check(LogSelectorQuery.BuildItemEventFilter(19, "", _ => null) == " ORDER BY EVENTTIME" && scope.Asserts.Count == 1, "premium filter without items asserts");
        Check(LogSelectorQuery.BuildItemEventFilter(1, "", find) == "AND Operation IN (30,31,34) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(5, "", find) == "AND Operation = 80 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(7, "", find) == "AND TargetStorage = 2 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(17, "", find) == "AND Operation = 99 ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(20, "", find) == "AND Operation IN (42) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(23, "", find) == "AND Operation IN (146, 147, 148) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(25, "", find) == "AND Operation IN (153, 151, 152) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(27, "", find) == "AND Operation IN (169,170) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(33, "", find) == "AND Operation IN (154, 155, 156, 157,158) ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(10, "", find) == " ORDER BY EVENTTIME" &&
              LogSelectorQuery.BuildItemEventFilter(0xFF, "", find) == " ORDER BY EVENTTIME", "item filters");

        // The statements.
        Check(LogSelectorQuery.BuildQuery(1, 0, 42, "2026-01-01", "x'y", "", 0, find, out string query) &&
              query == "SELECT TOP 50 EventTime, EventID, Data1, Data2, EventPos, strDesc FROM _LOGEVENTCHAR WITH (NOLOCK) \t\t\t\t\t\t\t\t  " +
                       "WHERE CharID = 42 AND EventTime >= '2026-01-01' AND EventTime <= 'x''y' AND EventID IN (1,2,3) ORDER BY EVENTTIME",
              "character statement");
        Check(LogSelectorQuery.BuildQuery(1, 9, 42, "a", "b", "", 0, find, out query) &&
              query == "SELECT TOP 50 EventTime, EventID, Data1, Data2, EventPos, strDesc FROM _LOGEVENTCHAR WITH (NOLOCK) \t\t\t\t\t\t\t\t  " +
                       "WHERE CharID = 0 AND EventTime >= 'a' AND EventTime <= 'b' AND CharID = 0 AND EventID = 199 ORDER BY EVENTTIME",
              "SMC op statement");
        Check(LogSelectorQuery.BuildQuery(2, 17, 42, "a", "b", "", 0, find, out query) &&
              query == "SELECT TOP 50 EventTime,ItemRefID,dwData,TargetStorage,Operation,Slot_From,Slot_To, EventPos, strDesc, Serial64, Gold " +
                       "\t\t\t\t\t\t\t\t  FROM _LOGEVENTITEM WITH (NOLOCK) WHERE CharID = 0 AND EventTime >= 'a' AND EventTime <= 'b' " +
                       "AND Operation = 99 ORDER BY EVENTTIME",
              "item statement");
        Check(LogSelectorQuery.BuildQuery(2, 0xFF, 42, "a", "b", "", 0, find, out query) && query.EndsWith("WHERE CharID = 42 AND EventTime >= 'a' AND EventTime <= 'b'  ORDER BY EVENTTIME"),
              "all item events");
        Check(LogSelectorQuery.BuildQuery(3, 0, 42, "a", "b", "", 0, find, out query) &&
              query == "SELECT TOP 50 EventTime, EventID, Data1, Data2, EventPos, strDesc FROM _LOGEVENTCHAR WITH (NOLOCK) \t\t\t\t\t\t\t\t  " +
                       "WHERE CharID = 42 AND EventTime >= 'a' AND EventTime <= 'b' AND EventID >= 200 AND EventID <= 204 ORDER BY EVENTTIME",
              "quest statement");
        Check(LogSelectorQuery.BuildQuery(4, 0, 0, "a", "b", "-123", 20, find, out query) &&
              query == "SELECT TOP 20 EventTime,ItemRefID,dwData,TargetStorage,Operation,Slot_From,Slot_To, EventPos, strDesc, Serial64, Gold " +
                       "\t\t\t\tFROM _LOGEVENTITEM WITH (NOLOCK) WHERE Serial64 = -123  AND EventTime >= 'a' AND EventTime <= 'b' ORDER by EVENTTIME",
              "serial statement");
        Check(LogSelectorQuery.BuildQuery(4, 0, 0, "a", "b", "5", 0, find, out query) &&
              query == "SELECT  EventTime,ItemRefID,dwData,TargetStorage,Operation,Slot_From,Slot_To, EventPos, strDesc, Serial64, Gold " +
                       "\t\t\t\tFROM _LOGEVENTITEM WITH (NOLOCK) WHERE Serial64 = 5  ORDER by EVENTTIME",
              "serial statement without a limit");
        Check(!LogSelectorQuery.BuildQuery(7, 0, 0, "a", "b", "", 0, find, out query) && query.Length == 0 && scope.Asserts.Count == 1,
              "unknown log type");
        Check(!LogSelectorQuery.BuildQuery(4, 0, 0, new string('1', 90), "b", "5", 1, find, out query) && scope.Asserts.Count == 2,
              "serial time range too long");
        Check(!LogSelectorQuery.BuildQuery(1, 0, 1, new string('1', 0xC00), "b", "", 0, find, out query) && scope.Asserts.Count == 3,
              "statement too long");

        // The character and quest rows.
        DBTimestamp t1 = new(2026, 1, 2, 3, 4, 5, 6000000);
        DBTimestamp t2 = new(2026, 12, 31, 23, 59, 58, 999000000);
        InstanceLogChar c1 = new() { EventTime = t1, EventID = 0x104, Data1 = -1, Data2 = 7, EventPos = "pos", strDesc = "desc" };
        InstanceLogChar c2 = new() { EventTime = t2, EventID = 200, Data1 = 1, Data2 = 2 };
        MassiveMsg rows = new(MassiveMode.Write);
        LogSelectorQuery.WriteLogRows(rows, LogSelectorQuery.LogQuest, [c1, c2]);
        rows.BeginRead();
        Check(rows.ReadUInt16() == 2026 && rows.ReadUInt16() == 1 && rows.ReadUInt16() == 2 && rows.ReadUInt16() == 3 && rows.ReadUInt16() == 4 &&
              rows.ReadUInt16() == 5 && rows.ReadUInt32() == 6000000 && rows.ReadByte() == 4 && rows.ReadUInt32() == 0xFFFFFFFF &&
              rows.ReadUInt32() == 7 && AdmText(rows) == "pos" && AdmText(rows) == "desc", "first character row");
        Check(rows.ReadBytes(16).Length == 16 && rows.ReadByte() == 200 && rows.ReadUInt32() == 1 && rows.ReadUInt32() == 2 &&
              AdmText(rows) == "" && AdmText(rows) == "" && AdmText(rows) == "2026-12-31 23:59:58.999", "second row and last time");

        MassiveMsg none = new(MassiveMode.Write);
        LogSelectorQuery.WriteLogRows(none, LogSelectorQuery.LogChar, (IReadOnlyList<InstanceLogChar>)[]);
        none.BeginRead();
        Check(none.UnreadSize == 0, "no rows, no time");
        MassiveMsg wrong = new(MassiveMode.Write);
        LogSelectorQuery.WriteLogRows(wrong, LogSelectorQuery.LogItem, [c1]);
        wrong.BeginRead();
        Check(wrong.UnreadSize == 0 && scope.Asserts.Count == 4, "character rows of an item log assert");

        // The item and serial rows.
        InstanceLogItem i1 = new()
        {
            EventTime = t1, ItemRefID = 77, dwData = 3, TargetStorage = 1, Operation = 99, Slot_From = 13, Slot_To = 14,
            EventPos = "p", strDesc = "d", Serial64 = 0x0102030405060708, Gold = -2,
        };
        MassiveMsg items = new(MassiveMode.Write);
        LogSelectorQuery.WriteLogRows(items, LogSelectorQuery.LogItemSerial, [i1]);
        items.BeginRead();
        Check(items.ReadUInt32() == 0x05060708 && items.ReadUInt32() == 0x01020304 && items.ReadUInt16() == 2026 && items.ReadBytes(14).Length == 14 &&
              items.ReadUInt32() == 77 && items.ReadUInt32() == 3 && items.ReadByte() == 1 && items.ReadByte() == 99 && items.ReadByte() == 13 &&
              items.ReadByte() == 14 && AdmText(items) == "p" && AdmText(items) == "d" && items.ReadUInt32() == 0xFFFFFFFE &&
              items.ReadUInt32() == 0xFFFFFFFF && AdmText(items) == "2026-1-2 3:4:5.6" && items.UnreadSize == 0, "item row");
        Check(scope.Asserts.Count == 4, "asserts counted");
    }

    public static void StatementJobs()
    {
        using AdmScope scope = new();
        List<MassiveMsg> sink = [];

        // AQ_Statistics requests and statements.
        StatisticsQuery stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(2).WriteByte(30), 9) && stat.QueryTarget == 2 &&
              stat.Query == "exec _QueryStatics_LevelDistribution 30" && stat.Desc == "Querying Statistics (LvDistribution)", "level distribution");
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(3).WriteString("2026-01-01'").WriteByte(5), 9) &&
              stat.Query == "exec _QueryStatics_CharLastLogout '2026-01-01''',5" && stat.Desc == "Querying Statistics (LastLogout)", "last logout quotes doubled");
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(4).WriteByte(200), 9) &&
              stat.Query == "select top 100 CharName16,CurLevel,MaxLevel,ExpOffset from _Char with(NOLOCK) order by MaxLevel desc", "level ranking limit");
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(7).WriteByte(9), 9) &&
              stat.Query == "select top 9 CharName16, RemainGold from _Char with(NOLOCK) where CharID <> 0 order by RemainGold desc", "gold ranking");
        stat = scope.Job<StatisticsQuery>(sink);
        Msg request = AdmRequest(0x4005).WriteByte(10).WriteByte(9);
        Check(stat.ReadRequest(request, 9) && stat.Query == "exec _QueryStatics_UserGoldRanking" && request.ReadPos == request.WritePos &&
              stat.Desc == "Querying Statistics (AccountGoldRanking)", "account gold ranking reads its unused count");
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(13).WriteByte(3).WriteString("a").WriteString("b'"), 9) &&
              stat.Query == "exec _SMC_GOLD_INCREMENT_BY_TRADE 3, 'a', 'b'''" && stat.Desc == "Querying Statistics (Gold Increment by Trade)", "trade gold");
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(38).WriteString("x").WriteByte(1), 9) &&
              stat.Query == "exec _Query_Statistics_RentItem 'x', 1" && stat.Desc == "Querying Statistics (INVALID!!!)", "rent item");
        Check(StatisticsQuery.BuildQuery(1, 0, "", "") == "exec _QueryStatics_GoldAmount" &&
              StatisticsQuery.BuildQuery(5, 60, "", "") == "exec _QueryStatics_GoldAmount_Level 60" &&
              StatisticsQuery.BuildQuery(6, 0, "", "") == "exec _QueryStatics_Guild" &&
              StatisticsQuery.BuildQuery(8, 0, "a", "b") == "exec _CASHITEM_STATISTIC 'a', 'b'" &&
              StatisticsQuery.BuildQuery(9, 0, "", "") == "select RefObjID, count(RefObjID) from _char with (nolock) group by RefObjID order by count(RefObjID) desc" &&
              StatisticsQuery.BuildQuery(11, 0, "", "") == "select * from _TrijobRewards with (nolock) order by JobType desc" &&
              StatisticsQuery.BuildQuery(25, 0, "", "") == "exec _TrainingCampRanking" &&
              StatisticsQuery.BuildQuery(39, 0, "a", "b") == "exec _OPEN_MARKET_STATISTIC 'a', 'b'", "statistics statements");
        Check(StatisticsQuery.BuildDescription(1) == "Querying Statistics (GoldAmount)" && StatisticsQuery.BuildDescription(9) == "Querying Statistics (Character Distribution)" &&
              StatisticsQuery.BuildDescription(25) == "Querying Statistics (HonorRanking)" && StatisticsQuery.BuildDescription(39) == "Querying Statistics (OpenMarketRanking)" &&
              StatisticsQuery.BuildDescription(12) == "Querying Statistics (INVALID!!!)", "statistics descriptions");
        Check(StatisticsQuery.GetRowSize(1) == 16 && StatisticsQuery.GetRowSize(4) == 75 && StatisticsQuery.GetRowSize(10) == 136 &&
              StatisticsQuery.GetRowSize(25) == 69 && StatisticsQuery.GetRowSize(38) == 149 && StatisticsQuery.GetRowSize(39) == 8 &&
              StatisticsQuery.GetRowSize(12) == 0, "statistics row sizes");

        stat = scope.Job<StatisticsQuery>(sink);
        request = AdmRequest(0x4005).WriteByte(12).WriteByte(1).WriteByte(2);
        Check(!stat.ReadRequest(request, 9) && stat.Result == 10 && request.ReadPos == request.WritePos && stat.Query.Length == 0, "unknown statistics target");
        stat = scope.Job<StatisticsQuery>(sink);
        bool bThrown = false;
        try
        {
            stat.ReadRequest(AdmRequest(0x4005).WriteByte(3).WriteString("a"), 9);
        }
        catch (MsgReadException)
        {
            bThrown = true;
        }
        Check(bThrown, "a short statistics request throws (no catch in the C++)");
        stat = scope.Job<StatisticsQuery>(sink);
        Check(!stat.ReadRequest(AdmRequest(0x4005).WriteByte(3).WriteString(new string('a', 0xC00)).WriteByte(1), 9) &&
              stat.Result == AdminQueryResults.Failed && scope.Asserts.Count == 1, "statement too long");

        // The row trigger: the header before the first row, {1, row} per row, 0 at the end.
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(2).WriteByte(30), 9), "statistics request");
        stat.BeginResponse(StatisticsQuery.ResponseOpcode);
        stat.Response!.WriteString(stat.Desc);
        StatementRowTrigger trigger = new(stat, 14);
        DBQuery query = new(null, StatementQueryJob.Connection, 14);
        query.Buffer.AsSpan().Fill(0xEE);
        query.BufferOffset = 3;
        Check(trigger.NoRow, "no row yet");
        query.RowFetched = false;
        Check(trigger.OnQueryRow(query) && !trigger.NoRow && query.BufferOffset == 0 && query.Buffer.All(b => b == 0), "before the first row");
        for (int i = 0; i < 14; ++i)
            query.Buffer[i] = (byte)(i + 1);
        query.RowFetched = true;
        Check(trigger.OnQueryRow(query), "first row");
        query.RowFetched = false;
        Check(trigger.OnQueryRow(query) && query.Buffer.All(b => b == 0), "before the second row");
        query.Buffer[13] = 0x99;
        query.RowFetched = true;
        Check(trigger.OnQueryRow(query), "second row");
        stat.Response.WriteByte(0);
        sink.Clear();
        stat.OnComplete();
        MassiveMsg answer = AdmRead(sink[0]);
        Check(sink.Count == 1 && answer.Opcode == StatisticsQuery.ResponseOpcode && AdmText(answer) == "Querying Statistics (LvDistribution)" &&
              answer.ReadByte() == 1 && answer.ReadByte() == 2, "statistics header");
        byte[] row1 = answer.ReadBytes(15);
        byte[] row2 = answer.ReadBytes(15);
        Check(Convert.ToHexString(row1) == "010102030405060708090A0B0C0D0E" && Convert.ToHexString(row2) == "0100000000000000000000000000" + "99" &&
              answer.ReadByte() == 0 && answer.UnreadSize == 0, "statistics rows");

        // A failed statement answers {2, result}.
        stat = scope.Job<StatisticsQuery>(sink);
        stat.BeginResponse(StatisticsQuery.ResponseOpcode);
        stat.Response!.WriteString("Querying Statistics (GoldAmount)");
        stat.Result = AdminQueryResults.NotFound;
        sink.Clear();
        stat.OnFail();
        answer = AdmRead(sink[0]);
        Check(AdmText(answer) == "Querying Statistics (GoldAmount)" && answer.ReadByte() == 2 && answer.ReadByte() == AdminQueryResults.NotFound &&
              answer.UnreadSize == 0, "statistics failed answer");

        // ReleaseId of AQ_Statistics: no target, no statement; the description stays.
        stat = scope.Job<StatisticsQuery>(sink);
        Check(stat.ReadRequest(AdmRequest(0x4005).WriteByte(1), 9), "gold amount");
        stat.ReturnToPool();
        Check(stat.QueryTarget == 0xFF && stat.Query.Length == 0 && stat.Desc == "Querying Statistics (GoldAmount)", "statistics release");

        // AQ_TrijobRanking.
        TrijobRankingQuery rank = scope.Job<TrijobRankingQuery>(sink);
        Check(rank.ReadRequest(AdmRequest(0x400C).WriteByte(3).WriteByte(1), 9) && rank.QueryTarget == 3 && rank.SubTarget == 1 &&
              rank.Query == "select Rank, NickName, JobLevel, Contribution from Tab_RefRanking_HunterContribution order by rank desc" &&
              rank.Desc == "Querying Trijob Ranking (Hunter) (Contribution)", "hunter contribution");
        rank = scope.Job<TrijobRankingQuery>(sink);
        Check(rank.ReadRequest(AdmRequest(0x400C).WriteByte(1).WriteByte(0), 9) &&
              rank.Query == "select Rank, NickName, JobLevel, JobExp from Tab_RefRanking_TraderActivity order by rank desc" &&
              rank.Desc == "Querying Trijob Ranking (Trader) (Activity)", "trader activity");
        Check(TrijobRankingQuery.BuildQuery(2, 0) == "select Rank, NickName, JobLevel, JobExp from Tab_RefRanking_RobberActivity order by rank desc" &&
              TrijobRankingQuery.BuildDescription(0, 5) == "Querying Trijob Ranking (INVALID!!!) (INVALID!!!)", "robber and invalid");
        rank = scope.Job<TrijobRankingQuery>(sink);
        Check(!rank.ReadRequest(AdmRequest(0x400C).WriteByte(4).WriteByte(0), 9) && rank.Result == 10 && rank.Query.Length == 0, "unknown job");
        rank = scope.Job<TrijobRankingQuery>(sink);
        Check(!rank.ReadRequest(AdmRequest(0x400C).WriteByte(1).WriteByte(2), 9) && rank.Result == 10, "unknown kind");
        rank = scope.Job<TrijobRankingQuery>(sink);
        Check(rank.ReadRequest(AdmRequest(0x400C).WriteByte(2).WriteByte(1), 9), "robber contribution");
        MassiveMsg header = new(MassiveMode.Write);
        rank.WriteRowHeader(header);
        header.BeginRead();
        Check(header.ReadByte() == 1 && header.ReadByte() == 2 && header.ReadByte() == 1 && header.UnreadSize == 0 && TrijobRankingQuery.RowSize == 23,
              "ranking header");
        rank.ReturnToPool();
        Check(rank.QueryTarget == 0xFF && rank.Query.Length == 0 && rank.SubTarget == 1 && rank.Desc.Length != 0, "ranking release");

        // AQ_UserDataSelector.
        UserDataSelectorQuery user = scope.Job<UserDataSelectorQuery>(sink);
        Check(user.ReadRequest(AdmRequest(0x4008).WriteByte(1).WriteString("O'Neil"), 9) && user.QueryTarget == 1 &&
              user.Query == "_QueryUserCharByUserID 'O''Neil'" && user.Desc == "Querying Character List of User [UserID: O'Neil]", "by user ID");
        user = scope.Job<UserDataSelectorQuery>(sink);
        Check(user.ReadRequest(AdmRequest(0x4008).WriteByte(2).WriteString("Hero"), 9) && user.Query == "_QueryUserCharByCharName 'Hero'" &&
              user.Desc == "Querying Character List of User [CharName: Hero]", "by char name");
        user = scope.Job<UserDataSelectorQuery>(sink);
        Check(user.ReadRequest(AdmRequest(0x4008).WriteByte(3).WriteString("Nick"), 9) && user.Query == "_QueryUserCharByNickName 'Nick'" &&
              user.Desc == "Querying User Info by [NickName: Nick]", "by nick name");
        user = scope.Job<UserDataSelectorQuery>(sink);
        request = AdmRequest(0x4008).WriteByte(4).WriteString("x").WriteByte(1);
        Check(!user.ReadRequest(request, 9) && user.Result == 10 && request.ReadPos == request.WritePos, "unknown user target");
        user = scope.Job<UserDataSelectorQuery>(sink);
        Check(!user.ReadRequest(AdmRequest(0x4008).WriteByte(1).WriteString(new string('n', 0xE0)), 9) && user.Result == AdminQueryResults.Failed &&
              user.Query.Length != 0 && user.Desc.Length == 0 && scope.Asserts.Count == 2, "description too long");

        user = scope.Job<UserDataSelectorQuery>(sink);
        user.ShardIdOverride = 0x0203;
        Check(user.ReadRequest(AdmRequest(0x4008).WriteByte(2).WriteString("Hero"), 9), "user request");
        user.BeginResponse(UserDataSelectorQuery.ResponseOpcode);
        StatementRowTrigger userTrigger = new(user, UserDataSelectorQuery.RowSize);
        DBQuery userQuery = new(null, StatementQueryJob.Connection, UserDataSelectorQuery.RowSize);
        userQuery.RowFetched = false;
        userTrigger.OnQueryRow(userQuery);
        userQuery.Buffer[0] = 0x41;
        userQuery.Buffer[191] = 0x42;
        userQuery.RowFetched = true;
        userTrigger.OnQueryRow(userQuery);
        user.Response!.WriteByte(0);
        MassiveMsg userRows = user.Response;
        user.Response = null;
        userRows.BeginRead();
        Check(userRows.ReadByte() == 1 && userRows.ReadByte() == 2 && userRows.ReadUInt16() == 0x0203 && userRows.ReadByte() == 1, "user header and row mark");
        byte[] userRow = userRows.ReadBytes(192);
        Check(userRow[0] == 0x41 && userRow[191] == 0x42 && userRows.ReadByte() == 0 && userRows.UnreadSize == 0, "user row of 192 bytes");
        user.ReturnToPool();
        Check(user.QueryTarget == 0xFF && user.Desc.Length == 0 && user.Query == "_QueryUserCharByCharName 'Hero'", "user release keeps the statement");
        Check(scope.Asserts.Count == 2, "asserts counted");
    }
}
