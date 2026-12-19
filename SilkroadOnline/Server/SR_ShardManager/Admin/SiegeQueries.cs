using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_SiegeDataSelector (0x4010, AQSiegeJobs.cpp; 0x74 bytes): the data of a fortress for the
/// SMC (answer 0x8010): the owner guild, tax, introduction, the members with siege authority, the
/// structures, the NPC hire flag and the requesting guilds.
/// </summary>
public sealed class SiegeDataSelectorQuery : AdminQueryJob
{
    /// <summary>AQ_OPCODE_SIEGE_DATA_SELECT.</summary>
    public const ushort ResponseOpcode = 0x8010;
    /// <summary>AQ_SIEGE_TARGET_FORTRESS.</summary>
    public const byte TargetFortress = 1;

    /// <summary>+50 m_byQueryTarget: 1 a fortress, 0xFF none.</summary>
    public byte QueryTarget { get; set; } = 0xFF;
    /// <summary>+54 m_dwFortressID.</summary>
    public uint FortressID { get; set; }
    /// <summary>+58 m_strDesc.</summary>
    public string Desc { get; set; } = string.Empty;

    /// <summary>AQ_SiegeDataSelector::ReleaseId (0x47dd60): no description, no target.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Desc = string.Empty;
        QueryTarget = 0xFF;
    }

    /// <summary>
    /// AQ_SiegeDataSelector::ReadRequest (0x47dc40): {BYTE target, [DWORD fortress for target
    /// 1]}; the description "Siege Data (Fortress)" or " (INVALID!!!)". A short message logs
    /// "SiegeData Request Message is invalid!!" (result 5).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        Desc = string.Empty;
        try
        {
            QueryTarget = msg.ReadByte();
            if (QueryTarget == TargetFortress)
                FortressID = msg.ReadUInt32();
        }
        catch (MsgReadException)
        {
            Log.Printf(LogFlags.Warning, "SiegeData Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        Desc = BuildDescription(QueryTarget);
        return true;
    }

    /// <summary>The description of the target: "Siege Data (Fortress)" or "Siege Data (INVALID!!!)".</summary>
    public static string BuildDescription(byte byTarget) =>
        "Siege Data" + (byTarget == TargetFortress ? " (Fortress)" : " (INVALID!!!)");

    /// <summary>
    /// AQ_SiegeDataSelector::Execute (0x47dd80): the response {description}, then for target 1
    /// the fortress data ({1, target, <see cref="WriteFortressData"/>}); another target logs
    /// "Unknown QueryTarget is Request!!!" (result 11). The records go back to their tables (the
    /// original keeps them).
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        if (QueryTarget != TargetFortress)
        {
            Result = AdminQueryResults.UnknownTarget;
            Log.Printf(LogFlags.Warning, $"Unknown QueryTarget is Request!!! [{QueryTarget}]");
            return false;
        }
        FortressData data = new();
        Result = LoadFortressData(Services.Db, (int)FortressID, data);
        if (Result != AdminQueryResults.Ok)
        {
            data.Free(Services.Db);
            return false;
        }
        Response.WriteByte(1).WriteByte(QueryTarget);
        WriteFortressData(data, Services.Guilds, Response);
        data.Free(Services.Db);
        return true;
    }

    /// <summary>The records of a fortress (the four lists of AQ_DB_LoadFortressData).</summary>
    public sealed class FortressData
    {
        /// <summary>The fortress (one row).</summary>
        public List<InstanceSiegeFortress> Fortresses { get; } = [];
        /// <summary>The structures of the fortress.</summary>
        public List<InstanceSiegeFortressStruct> Structs { get; } = [];
        /// <summary>The members of the owner guild.</summary>
        public List<InstanceGuildMember> Members { get; } = [];
        /// <summary>The siege requests of the fortress.</summary>
        public List<InstanceSiegeFortressRequest> Requests { get; } = [];

        /// <summary>AQ_DB_FreeFortressData: every list back to its table (not in the original).</summary>
        public void Free(ShardDb db)
        {
            db.GetTable(ShardTableSlot.SiegeFortress)?.FreeRecords(Fortresses);
            db.GetTable(ShardTableSlot.SiegeFortressStruct)?.FreeRecords(Structs);
            db.GetTable(ShardTableSlot.GuildMember)?.FreeRecords(Members);
            db.GetTable(ShardTableSlot.SiegeFortressRequest)?.FreeRecords(Requests);
        }
    }

    /// <summary>
    /// AQ_DB_LoadFortressData (AQDBLoaders.cpp): the fortress (connection 4, NOLOCK), its
    /// structures, the members of its guild and its requests. 1, or 2 (fortress 0 / no table), 7
    /// (the fortress select failed), 3 (two or more fortresses, logged) or 4 (none, logged); the
    /// other selects only log a failure.
    /// </summary>
    public static byte LoadFortressData(ShardDb db, int nFortressID, FortressData data)
    {
        if (nFortressID == 0)
            return AdminQueryResults.Failed;
        DBTable? fortressTable = db.GetTable(ShardTableSlot.SiegeFortress);
        DBTable? structTable = db.GetTable(ShardTableSlot.SiegeFortressStruct);
        DBTable? memberTable = db.GetTable(ShardTableSlot.GuildMember);
        DBTable? requestTable = db.GetTable(ShardTableSlot.SiegeFortressRequest);
        if (fortressTable == null || structTable == null || memberTable == null || requestTable == null)
            return AdminQueryResults.Failed;
        if (fortressTable.SelectWhere($"WHERE FortressID = {nFortressID}", 4, data.Fortresses, 1) == 0)
        {
            fortressTable.FreeRecords(data.Fortresses);
            return AdminQueryResults.NoRow;
        }
        if (data.Fortresses.Count > 1)
        {
            Log.Printf(LogFlags.Fatal, $"There are 2 or more Fortress (match fortressID : {nFortressID})");
            return 3;
        }
        if (data.Fortresses.Count == 0)
        {
            Log.Printf(LogFlags.Notify, $"There are no Fortress. (match fortressID : {nFortressID})");
            return AdminQueryResults.NotFound;
        }
        int nRecordFortressID = data.Fortresses[0].FortressID;
        int nGuildID = data.Fortresses[0].GuildID;
        if (structTable.SelectWhere($"WHERE FortressID = {nRecordFortressID}", 4, data.Structs, 1) == 0)
        {
            structTable.FreeRecords(data.Structs);
            Log.Printf(LogFlags.Notify, $"There are no struct in this fortress. ( fortress id : {nFortressID})");
        }
        if (memberTable.SelectWhere($"WHERE GuildID = {nGuildID}", 4, data.Members, 1) == 0)
        {
            memberTable.FreeRecords(data.Members);
            Log.Printf(LogFlags.Notify, $"There are no guild member list. ( guild id : {nGuildID})");
        }
        if (requestTable.SelectWhere($"WHERE FortressID = {nRecordFortressID}", 4, data.Requests, 1) == 0)
        {
            requestTable.FreeRecords(data.Requests);
            Log.Printf(LogFlags.Notify, $"There are no request guild list. ( fortress id : {nRecordFortressID})");
        }
        return AdminQueryResults.Ok;
    }

    /// <summary>
    /// AQ_SiegeDataSelector::WriteFortressData (0x47dfd0): the owner guild name ("(Not occupied
    /// yet)"), tax ratio, tax, introduction and its permission (without fortress
    /// "(ERROR: !!!PATCH_WARNING!!!)" and zero tax, no introduction); the members with an authority
    /// {name, authority}; the structures' RefObjIDs; the NPC hire flag; the requests of known
    /// guilds {type, name}.
    /// </summary>
    public static void WriteFortressData(FortressData data, GuildMgrCommon guilds, MassiveMsg msg)
    {
        InstanceSiegeFortress? fortress = data.Fortresses.Count != 0 ? data.Fortresses[0] : null;
        if (fortress != null)
        {
            string guildName = string.Empty;
            if (fortress.GuildID != 0)
                guilds.FindGuild((uint)fortress.GuildID)?.GetName(ref guildName);
            AdminQueryText.WriteText(msg, guildName.Length != 0 ? guildName : "(Not occupied yet)");
            msg.WriteUInt16((ushort)fortress.TaxRatio);
            WriteInt64(msg, fortress.Tax);
            AdminQueryText.WriteText(msg, fortress.Introduction);
            msg.WriteByte(fortress.IntroductionModificationPermission);
        }
        else
        {
            // No intro text and permission in this case.
            AdminQueryText.WriteText(msg, "(ERROR: !!!PATCH_WARNING!!!)");
            msg.WriteUInt16(0);
            WriteInt64(msg, 0);
        }

        uint dwCount = 0;
        foreach (InstanceGuildMember member in data.Members)
        {
            if (member.SiegeAuthority > 0)
                ++dwCount;
        }
        msg.WriteUInt32(dwCount);
        foreach (InstanceGuildMember member in data.Members)
        {
            if (member.SiegeAuthority > 0)
            {
                msg.WriteString(member.CharName);
                msg.WriteByte(member.SiegeAuthority);
            }
        }

        msg.WriteUInt32((uint)data.Structs.Count);
        foreach (InstanceSiegeFortressStruct structure in data.Structs)
            msg.WriteInt32(structure.RefObjID);

        msg.WriteByte(fortress?.NPCHired ?? 0);

        // Count exactly the rows that will be written, in request order.
        List<(InstanceSiegeFortressRequest Request, GuildCommon Guild)> requests = [];
        foreach (InstanceSiegeFortressRequest request in data.Requests)
        {
            if (request.GuildID == 0)
                continue;
            GuildCommon? guild = guilds.FindGuild((uint)request.GuildID);
            if (guild != null)
                requests.Add((request, guild));
        }
        msg.WriteUInt32((uint)requests.Count);
        foreach ((InstanceSiegeFortressRequest request, GuildCommon guild) in requests)
        {
            string guildName = string.Empty;
            guild.GetName(ref guildName);
            msg.WriteByte(request.RequestType);
            AdminQueryText.WriteText(msg, guildName);
        }
    }

    private static void WriteInt64(MassiveMsg msg, long value) =>
        msg.WriteUInt32((uint)value).WriteUInt32((uint)((ulong)value >> 32));
}

/// <summary>
/// AQ_SiegeLogSelector (0x400E, AQSiegeJobs.cpp; 0xB0 bytes): the siege log
/// (_LOGEVENTSIEGEFORTRESS) of a fortress in a time range for the SMC (answer 0x800E).
/// </summary>
public sealed class SiegeLogSelectorQuery : AdminQueryJob
{
    /// <summary>AQ_OPCODE_SIEGE_LOG_SELECT.</summary>
    public const ushort ResponseOpcode = 0x800E;
    /// <summary>The rows of one answer (TOP 50).</summary>
    public const int MaxRows = 50;
    /// <summary>The event type of every event.</summary>
    public const byte EventTypeAll = 250;

    /// <summary>+50 m_byEventType: 250 all.</summary>
    public byte EventType { get; set; }
    /// <summary>+54 m_dwFortressID.</summary>
    public uint FortressID { get; set; }
    /// <summary>+58 m_strFrom: the EventTime range.</summary>
    public string From { get; set; } = string.Empty;
    /// <summary>+74 m_strTo.</summary>
    public string To { get; set; } = string.Empty;
    /// <summary>+94 m_strDesc.</summary>
    public string Desc { get; set; } = string.Empty;

    /// <summary>The reset of the pooled job: no description.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Desc = string.Empty;
    }

    /// <summary>
    /// AQ_SiegeLogSelector::ReadRequest (0x47f340): {DWORD fortress, BYTE event type, from, to};
    /// a short message logs "Siege Log Request Message is invalid!!" (result 5).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        try
        {
            FortressID = msg.ReadUInt32();
            EventType = msg.ReadByte();
            From = msg.ReadString();
            To = msg.ReadString();
        }
        catch (MsgReadException)
        {
            Log.Printf(LogFlags.Warning, "Siege Log Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        Desc += BuildDescription(EventType);
        return true;
    }

    /// <summary>AQ_SiegeLogSelector::BuildDescription (0x47f8d0): " [SiegeFortress] (&lt;event type&gt;)".</summary>
    public static string BuildDescription(byte byEventType)
    {
        string type = byEventType switch
        {
            0 => " (Start and End)",
            1 => " (Result Defense and Offense)",
            2 => " (Temp Result Change Owner)",
            3 => " (Struct)",
            4 => " (Request)",
            5 => " (Forge Item)",
            6 => " (Object)",
            7 => " (Success and Failed add Reward)",
            9 => " (Bless Buff)",
            10 => " (Create and Close Dungeon)",
            11 => " (Entry Dungeon)",
            12 => " (Success and Failed Quest Reward)",
            EventTypeAll => " (All)",
            _ => " (INVALID!!!)",
        };
        return " [SiegeFortress]" + type;
    }

    /// <summary>AQ_SiegeLogSelector::BuildEventFilter (0x47faf0): the EventID condition of the event type, " ORDER BY EVENTTIME" for the others.</summary>
    public static string BuildEventFilter(byte byEventType) => byEventType switch
    {
        0 => "AND EventID IN (1,2) ORDER BY EVENTTIME",
        1 => "AND EventID = 3 ORDER BY EVENTTIME",
        2 => "AND EventID = 4 ORDER BY EVENTTIME",
        3 => "AND EventID IN (5,6,7,8) ORDER BY EVENTTIME",
        4 => "AND EventID IN (9,16) ORDER BY EVENTTIME",
        5 => "AND EventID IN (17,18,19) ORDER BY EVENTTIME",
        6 => "AND EventID IN (20,21,22) ORDER BY EVENTTIME",
        7 => "AND EventID IN (23,24) ORDER BY EVENTTIME",
        9 => "AND EVENTID = 10 ORDER BY EVENTTIME",
        10 => "AND EVENTID IN (12,13) ORDER BY EVENTTIME",
        11 => "AND EVENTID = 14 ORDER BY EVENTTIME",
        12 => "AND EVENTID IN(26,27) ORDER BY EVENTTIME",
        _ => " ORDER BY EVENTTIME",
    };

    /// <summary>
    /// The statement of <see cref="Execute"/>: the TOP 50 rows of the fortress in the range (the
    /// dates with their quotes doubled; the original puts them in as they are), then the filter.
    /// </summary>
    public static string BuildQuery(uint dwFortressID, string from, string to, byte byEventType) =>
        $"SELECT TOP {MaxRows} FortressID, EventTime, EventID, CharID, Data1, Data2, strDesc FROM _LOGEVENTSIEGEFORTRESS WITH (NOLOCK) " +
        $"\t\t\t\t\t\t\t\t  WHERE FortressID = {(int)dwFortressID} AND EventTime >= '{AdminQueryText.EscapeSqlQuotes(from)}' " +
        $"AND EventTime <= '{AdminQueryText.EscapeSqlQuotes(to)}' " + BuildEventFilter(byEventType);

    /// <summary>
    /// AQ_SiegeLogSelector::Execute (0x47f430): the response {description}; the rows (connection
    /// 3, NOLOCK) as {1, event type, WORD count, rows}; a failed select gives result 7. The rows go
    /// back to the table.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        DBTable? table = Services.Db.GetLogTable(ShardLogTableSlot.LogSiegeFortress);
        string query = BuildQuery(FortressID, From, To, EventType);
        if (table == null)
        {
            Diagnostics.AssertFail("AQ_SiegeLogSelector::Execute: no table");
            Result = AdminQueryResults.Failed;
            return false;
        }
        List<InstanceLogSiegeFortress> rows = [];
        if (table.SelectCustom(query, 3, rows, 1) == 0)
        {
            Result = AdminQueryResults.NoRow;
            table.FreeRecords(rows);
            return false;
        }
        Response.WriteByte(1).WriteByte(EventType).WriteUInt16((ushort)rows.Count);
        WriteLogRows(Response, rows);
        table.FreeRecords(rows);
        return true;
    }

    /// <summary>
    /// AQ_SiegeLogSelector::WriteLogRows (0x47f730): per row {fortress, EventTime (16 bytes),
    /// BYTE event, CharID, Data1, Data2, description}, then the time of the last row as text.
    /// </summary>
    public static void WriteLogRows(MassiveMsg msg, IReadOnlyList<InstanceLogSiegeFortress> rows)
    {
        InstanceLogSiegeFortress? last = null;
        foreach (InstanceLogSiegeFortress row in rows)
        {
            last = row;
            msg.WriteInt32(row.FortressID);
            AdminQueryText.WriteTimestamp(msg, row.EventTime);
            msg.WriteByte((byte)row.EventID);
            msg.WriteInt32(row.CharID);
            msg.WriteInt32(row.Data1);
            msg.WriteInt32(row.Data2);
            msg.WriteString(row.strDesc);
        }
        if (rows.Count != 0 && last != null)
            AdminQueryText.WriteTimeText(msg, last.EventTime);
    }
}
