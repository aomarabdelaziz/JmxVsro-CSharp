using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_LogSelector (0x4001, AQLogSelector.cpp; 0xE4 bytes): the log queries of the SMC console
/// (answer 0x8001): the character log (_LOGEVENTCHAR), the item log (_LOGEVENTITEM), the quest
/// rows of the character log and the history of one item serial.
/// </summary>
public sealed class LogSelectorQuery : AdminQueryJob
{
    /// <summary>AQ_OPCODE_LOG_SELECT.</summary>
    public const ushort ResponseOpcode = 0x8001;
    /// <summary>AQ_LOG_CHAR: the character log.</summary>
    public const byte LogChar = 1;
    /// <summary>AQ_LOG_ITEM: the item log.</summary>
    public const byte LogItem = 2;
    /// <summary>AQ_LOG_QUEST: the quest rows of the character log.</summary>
    public const byte LogQuest = 3;
    /// <summary>AQ_LOG_ITEM_SERIAL: the history of one item serial.</summary>
    public const byte LogItemSerial = 4;
    /// <summary>The rows of one answer of the character, item and quest logs (TOP 50).</summary>
    public const int MaxRows = 50;
    /// <summary>The size of the statement buffer (szQuery).</summary>
    public const int QuerySize = 0xC00;
    /// <summary>The size of the time range buffer of the serial history (szTime).</summary>
    public const int SerialTimeSize = 0x80;
    /// <summary>The filter of a sub type without a condition of its own.</summary>
    public const string OrderByEventTime = " ORDER BY EVENTTIME";

    /// <summary>+50 m_byLogType: Log*, 0xFF none.</summary>
    public byte LogType { get; set; } = 0xFF;
    /// <summary>+51 m_bySubType: 0xFF all.</summary>
    public byte SubType { get; set; }
    /// <summary>+54 m_strCharName.</summary>
    public string CharName { get; set; } = string.Empty;
    /// <summary>+70 m_strFrom: the EventTime range.</summary>
    public string From { get; set; } = string.Empty;
    /// <summary>+8C m_strTo.</summary>
    public string To { get; set; } = string.Empty;
    /// <summary>+A8 m_strFilterText: the serial (type 4), the item code name (item sub type 16).</summary>
    public string FilterText { get; set; } = string.Empty;
    /// <summary>+C4 m_dwTop: the row limit of type 4, 0 all.</summary>
    public uint Top { get; set; }
    /// <summary>+C8 m_strDesc.</summary>
    public string Desc { get; set; } = string.Empty;

    /// <summary>AQ_LogSelector::ReleaseId (0x46ff80): sub type 0, no row limit, no log type, the request texts cleared (the description stays).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        SubType = 0;
        Top = 0;
        LogType = 0xFF;
        CharName = string.Empty;
        From = string.Empty;
        To = string.Empty;
        FilterText = string.Empty;
    }

    /// <summary>
    /// AQ_LogSelector::ReadRequest (0x46ffd0): {BYTE log type, BYTE sub type, char name, from,
    /// to, filter text, [DWORD top for type 4]}. A short message, or for type 4 a serial that is
    /// not a number (digits after an optional minus; it goes into the statement without quotes,
    /// the original takes any text), logs "Log Request Message is invalid!!" (result 5).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        try
        {
            LogType = msg.ReadByte();
            SubType = msg.ReadByte();
            CharName = msg.ReadString();
            From = msg.ReadString();
            To = msg.ReadString();
            FilterText = msg.ReadString();
            if (LogType == LogItemSerial)
                Top = msg.ReadUInt32();
        }
        catch (MsgReadException)
        {
            Log.Printf(LogFlags.Warning, "Log Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        if (LogType == LogItemSerial && !IsSerialNumber(FilterText))
        {
            Log.Printf(LogFlags.Warning, "Log Request Message is invalid!!");
            Result = AdminQueryResults.Injection;
            return false;
        }
        Desc = BuildDescription(LogType, SubType, CharName);
        return true;
    }

    /// <summary>The serial check of <see cref="ReadRequest"/>: digits after an optional minus up to the terminator (an empty text passes, as in the C++).</summary>
    public static bool IsSerialNumber(string text)
    {
        int i = text.Length != 0 && text[0] == '-' ? 1 : 0;
        for (; i < text.Length && text[i] != '\0'; ++i)
        {
            if (text[i] < '0' || text[i] > '9')
                return false;
        }
        return true;
    }

    /// <summary>
    /// AQ_LogSelector::IsCharIdNotRequired (0x470100): the server-wide sub types (character 9,
    /// item 17) and the serial history are selected without a character.
    /// </summary>
    public static bool IsCharIdNotRequired(byte byLogType, byte bySubType) =>
        (byLogType == LogChar && bySubType == 9) || (byLogType == LogItem && bySubType == 17) || byLogType == LogItemSerial;

    /// <summary>
    /// AQ_LogSelector::Execute (0x470130): the response {description}; the ID of the character
    /// (none: result 6) unless <see cref="IsCharIdNotRequired"/>; an unknown log type logs
    /// "Unknown LogType is Requested!! [type]" (result 10). The rows (connection 3) as {1, log
    /// type, sub type, WORD count, rows}; a failed select gives result 7. The selected records go
    /// back to their table (the original keeps them).
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);

        int nCharID = 0;
        if (!IsCharIdNotRequired(LogType, SubType))
        {
            nCharID = DBLoaders.GetCharIDByName(Services.Db, CharName);
            if (nCharID == 0)
            {
                Result = AdminQueryResults.NoChar;
                return false;
            }
        }

        ShardLogTableSlot slot;
        switch (LogType)
        {
            case LogChar:
            case LogQuest:
                slot = ShardLogTableSlot.LogChar;
                break;
            case LogItem:
            case LogItemSerial:
                slot = ShardLogTableSlot.LogItem;
                break;
            default:
                Result = AdminQueryResults.UnknownLog;
                Log.Printf(LogFlags.Warning, $"Unknown LogType is Requested!! [{LogType}]");
                return false;
        }
        DBTable? table = Services.Db.GetLogTable(slot);
        if (!BuildQuery(LogType, SubType, nCharID, From, To, FilterText, Top, FindRefObjID, out string query))
            return false;
        if (table == null)
        {
            Diagnostics.AssertFail("AQ_LogSelector::Execute: no table");
            Result = AdminQueryResults.Failed;
            return false;
        }

        if (slot == ShardLogTableSlot.LogChar)
        {
            List<InstanceLogChar> rows = [];
            if (table.SelectCustom(query, 3, rows, 1) == 0)
            {
                Result = AdminQueryResults.NoRow;
                table.FreeRecords(rows);
                return false;
            }
            Response.WriteByte(1).WriteByte(LogType).WriteByte(SubType).WriteUInt16((ushort)rows.Count);
            WriteLogRows(Response, LogType, rows);
            table.FreeRecords(rows);
        }
        else
        {
            List<InstanceLogItem> rows = [];
            if (table.SelectCustom(query, 3, rows, 1) == 0)
            {
                Result = AdminQueryResults.NoRow;
                table.FreeRecords(rows);
                return false;
            }
            Response.WriteByte(1).WriteByte(LogType).WriteByte(SubType).WriteUInt16((ushort)rows.Count);
            WriteLogRows(Response, LogType, rows);
            table.FreeRecords(rows);
        }
        return true;
    }

    /// <summary>The ID of an object of the reference data by its code name (CReferenceData::FindRefObjByCodeName), null when there is none.</summary>
    private int? FindRefObjID(string codeName) => Services.RefData.FindRefObjByCodeName(codeName)?.ID;

    /// <summary>
    /// The statement of <see cref="Execute"/> for a known log type: the TOP 50 rows of the
    /// character in the range (character 9 and item 17 with CharID 0) and the event filter; the
    /// quest rows with EventIDs 200 .. 204; the serial history "SELECT TOP n ... WHERE Serial64 =
    /// serial  AND EventTime ... ORDER by EVENTTIME" (without a row limit the time range is left
    /// out too). The dates go in with their quotes doubled (the original puts them in as they
    /// are). A text longer than its buffer (StringCchPrintfA fails) asserts and gives false; so
    /// does an unknown log type (no assert).
    /// </summary>
    public static bool BuildQuery(byte byLogType, byte bySubType, int nCharID, string from, string to, string filterText,
                                  uint dwTop, Func<string, int?> findRefObjID, out string query)
    {
        string strFrom = AdminQueryText.EscapeSqlQuotes(from);
        string strTo = AdminQueryText.EscapeSqlQuotes(to);
        string filter = string.Empty;
        switch (byLogType)
        {
            case LogChar:
                if (bySubType == 9)
                    nCharID = 0;
                query = BuildCharSelect(nCharID, strFrom, strTo);
                if (!Fits(query, QuerySize))
                    return Fail(out query);
                filter = BuildCharEventFilter(bySubType);
                break;

            case LogItem:
                if (bySubType == 17)
                    nCharID = 0;
                query = $"SELECT TOP {MaxRows} EventTime,ItemRefID,dwData,TargetStorage,Operation,Slot_From,Slot_To, EventPos, strDesc, Serial64, Gold " +
                        $"\t\t\t\t\t\t\t\t  FROM _LOGEVENTITEM WITH (NOLOCK) WHERE CharID = {nCharID} AND EventTime >= '{strFrom}' AND EventTime <= '{strTo}' ";
                if (!Fits(query, QuerySize))
                    return Fail(out query);
                filter = BuildItemEventFilter(bySubType, filterText, findRefObjID);
                break;

            case LogQuest:
                query = BuildCharSelect(nCharID, strFrom, strTo);
                if (!Fits(query, QuerySize))
                    return Fail(out query);
                filter = "AND EventID >= 200 AND EventID <= 204 ORDER BY EVENTTIME";
                break;

            case LogItemSerial:
            {
                string time = $" AND EventTime >= '{strFrom}' AND EventTime <= '{strTo}'";
                if (!Fits(time, SerialTimeSize))
                    return Fail(out query);
                // Without a row limit the time range is left out too.
                string top = dwTop != 0 ? $"TOP {(int)dwTop}" : string.Empty;
                if (dwTop == 0)
                    time = string.Empty;
                query = $"SELECT {top} EventTime,ItemRefID,dwData,TargetStorage,Operation,Slot_From,Slot_To, EventPos, strDesc, Serial64, Gold " +
                        $"\t\t\t\tFROM _LOGEVENTITEM WITH (NOLOCK) WHERE Serial64 = {CutAtNul(filterText)} {time} ORDER by EVENTTIME";
                if (!Fits(query, QuerySize))
                    return Fail(out query);
                break;
            }

            default:
                query = string.Empty;
                return false;
        }
        query += filter;
        return true;
    }

    /// <summary>The character log select of the types 1 and 3 (before the filter).</summary>
    private static string BuildCharSelect(int nCharID, string strFrom, string strTo) =>
        $"SELECT TOP {MaxRows} EventTime, EventID, Data1, Data2, EventPos, strDesc FROM _LOGEVENTCHAR WITH (NOLOCK) " +
        $"\t\t\t\t\t\t\t\t  WHERE CharID = {nCharID} AND EventTime >= '{strFrom}' AND EventTime <= '{strTo}' ";

    /// <summary>StringCchPrintfA into a buffer of <paramref name="nSize"/> bytes succeeds: the ANSI text with its terminator fits.</summary>
    private static bool Fits(string text, int nSize) => Ansi.Encoding.GetByteCount(text) < nSize;

    /// <summary>A failed StringCchPrintfA of <see cref="BuildQuery"/>: an assert and no statement.</summary>
    private static bool Fail(out string query)
    {
        Diagnostics.AssertFail("AQ_LogSelector::Execute: StringCchPrintfA");
        query = string.Empty;
        return false;
    }

    /// <summary>The text up to its first NUL (the C++ formats the c_str of the text).</summary>
    private static string CutAtNul(string text)
    {
        int nEnd = text.IndexOf('\0');
        return nEnd < 0 ? text : text[..nEnd];
    }

    /// <summary>AQ_LogSelector::BuildCharEventFilter (0x470680): the EventID condition of the sub type, <see cref="OrderByEventTime"/> for the others.</summary>
    public static string BuildCharEventFilter(byte bySubType) => bySubType switch
    {
        0 => "AND EventID IN (1,2,3) ORDER BY EVENTTIME",
        1 => "AND EventID IN (4,5,6,9,11) ORDER BY EVENTTIME",
        2 => "AND EventID IN (19,20,21) ORDER BY EVENTTIME",
        3 => "AND EventID IN (22,23) ORDER BY EVENTTIME",
        4 => "AND EventID IN (24,25) ORDER BY EVENTTIME",
        6 => "AND EventID IN (90,91,92) ORDER BY EVENTTIME",
        7 => "AND EventID >= 60 AND EventID <= 85 ORDER BY EVENTTIME",
        8 => "AND EventID >= 26 AND EventID <= 29 ORDER BY EVENTTIME",
        9 => "AND CharID = 0 AND EventID = 199 ORDER BY EVENTTIME",
        13 => "AND EventID >= 102 AND EventID <= 115 ORDER BY EVENTTIME",
        14 => "AND EventID IN (230,231,232,233,235,236,237) ORDER BY EVENTTIME",
        17 => "AND EventID = 239 ORDER BY EVENTTIME",
        18 => "AND EventID = 240 ORDER BY EVENTTIME",
        19 => "AND EventID = 243 ORDER BY EVENTTIME",
        _ => OrderByEventTime,
    };

    /// <summary>
    /// AQ_LogSelector::BuildItemEventFilter (0x470870): the Operation / TargetStorage condition
    /// of the sub type, <see cref="OrderByEventTime"/> for the others. Sub type 16 selects the
    /// ItemRefID of the code name in <paramref name="filterText"/> (an empty or unknown code name
    /// leaves the filter empty, no assert); sub type 19 needs ITEM_MALL_PREMIUM_GOLDTIME and
    /// ITEM_PRE_GOLTAM_4W (a missing one asserts and leaves the filter empty).
    /// <paramref name="findRefObjID"/> is CReferenceData::FindRefObjByCodeName (null: none).
    /// </summary>
    public static string BuildItemEventFilter(byte bySubType, string filterText, Func<string, int?> findRefObjID)
    {
        switch (bySubType)
        {
            case 0: return "AND ((Operation >= 10 AND Operation <= 15) OR Operation IN (40,41)) AND TargetStorage = 0 ORDER BY EVENTTIME";
            case 1: return "AND Operation IN (30,31,34) ORDER BY EVENTTIME";
            case 2: return "AND Operation IN (32,33) ORDER BY EVENTTIME";
            case 3: return "AND Operation >= 70 AND Operation <= 78 ORDER BY EVENTTIME";
            case 4: return "AND Operation >= 50 AND Operation <= 60 ORDER BY EVENTTIME";
            case 5: return "AND Operation = 80 ORDER BY EVENTTIME";
            case 6:
                return "AND ((Operation >= 10 AND Operation <= 15 AND TargetStorage = 3) OR (Operation >= 20 AND Operation <= 23)) ORDER BY EVENTTIME";
            case 7: return "AND TargetStorage = 2 ORDER BY EVENTTIME";
            case 8: return "AND Operation IN (90,91,130,131,132,133,134,135,136,137,138,139) ORDER BY EVENTTIME";
            case 9: return "AND Operation >= 100 AND Operation <= 102 ORDER BY EVENTTIME";
            case 12:
                return "AND ((Operation >= 10 AND Operation <= 15 AND TargetStorage = 4) OR (Operation >= 118 AND Operation <= 119)) ORDER BY EVENTTIME";
            case 13: return "AND Operation >= 141 AND Operation <= 144 ORDER BY EVENTTIME";
            case 15: return "AND Operation IN (163,164,165,166,167,168) ORDER BY EVENTTIME";
            case 16:
            {
                string codeName = CutAtNul(filterText);
                if (codeName.Length == 0)
                    return OrderByEventTime;
                int nRefItemID = findRefObjID(codeName) ?? 0;
                return nRefItemID != 0 ? $"AND ItemRefID = {nRefItemID} ORDER BY EVENTTIME" : OrderByEventTime;
            }
            case 17: return "AND Operation = 99 ORDER BY EVENTTIME";
            case 18: return "AND Operation IN (112,113) ORDER BY EVENTTIME";
            case 19:
            {
                int? nGoldTimeID = findRefObjID("ITEM_MALL_PREMIUM_GOLDTIME");
                if (nGoldTimeID == null)
                {
                    Diagnostics.AssertFail("AQ_LogSelector::BuildItemEventFilter: ITEM_MALL_PREMIUM_GOLDTIME");
                    return OrderByEventTime;
                }
                int? nGoltamID = findRefObjID("ITEM_PRE_GOLTAM_4W");
                if (nGoltamID == null)
                {
                    Diagnostics.AssertFail("AQ_LogSelector::BuildItemEventFilter: ITEM_PRE_GOLTAM_4W");
                    return OrderByEventTime;
                }
                return "and  ( Operation IN (121, 122, 123)  or ( Operation IN (100, 101, 102, 103, 104, 110, 111) AND ItemRefID IN " +
                       $"({nGoldTimeID.Value}, {nGoltamID.Value})) ) ORDER BY EVENTTIME";
            }
            case 20: return "AND Operation IN (42) ORDER BY EVENTTIME";
            case 21: return "AND Operation = 114 ORDER BY EVENTTIME";
            case 22: return "AND Operation = 35 ORDER BY EVENTTIME";
            // The original passes a sixth, unused argument (5).
            case 23: return "AND Operation IN (146, 147, 148) ORDER BY EVENTTIME";
            case 24: return "AND Operation IN (125, 126, 127) ORDER BY EVENTTIME";
            case 25: return "AND Operation IN (153, 151, 152) ORDER BY EVENTTIME";
            case 26: return "AND Operation IN (159) ORDER BY EVENTTIME";
            case 27: return "AND Operation IN (169,170) ORDER BY EVENTTIME";
            case 33: return "AND Operation IN (154, 155, 156, 157,158) ORDER BY EVENTTIME";
            default: return OrderByEventTime;
        }
    }

    /// <summary>
    /// AQ_LogSelector::WriteLogRows (0x470d30), character and quest log: per row {EventTime (16
    /// bytes), BYTE EventID, Data1, Data2, EventPos, strDesc}, then the time of the last row as
    /// text. Another log type asserts and writes nothing more.
    /// </summary>
    public static void WriteLogRows(MassiveMsg msg, byte byLogType, IReadOnlyList<InstanceLogChar> rows)
    {
        InstanceLogChar? last = null;
        foreach (InstanceLogChar row in rows)
        {
            last = row;
            if (byLogType != LogChar && byLogType != LogQuest)
            {
                Diagnostics.AssertFail("AQ_LogSelector::WriteLogRows: log type");
                return;
            }
            AdminQueryText.WriteTimestamp(msg, row.EventTime);
            msg.WriteByte((byte)row.EventID);
            msg.WriteInt32(row.Data1);
            msg.WriteInt32(row.Data2);
            msg.WriteString(row.EventPos);
            msg.WriteString(row.strDesc);
        }
        if (rows.Count != 0 && last != null)
            AdminQueryText.WriteTimeText(msg, last.EventTime);
    }

    /// <summary>
    /// AQ_LogSelector::WriteLogRows (0x470d30), item log and serial history: per row {Serial64,
    /// EventTime (16 bytes), ItemRefID, dwData, BYTE TargetStorage, BYTE Operation, BYTE
    /// Slot_From, BYTE Slot_To, EventPos, strDesc, Gold}, then the time of the last row as text.
    /// Another log type asserts and writes nothing more.
    /// </summary>
    public static void WriteLogRows(MassiveMsg msg, byte byLogType, IReadOnlyList<InstanceLogItem> rows)
    {
        InstanceLogItem? last = null;
        Span<byte> qword = stackalloc byte[8];
        foreach (InstanceLogItem row in rows)
        {
            last = row;
            if (byLogType != LogItem && byLogType != LogItemSerial)
            {
                Diagnostics.AssertFail("AQ_LogSelector::WriteLogRows: log type");
                return;
            }
            BinaryPrimitives.WriteInt64LittleEndian(qword, row.Serial64);
            msg.Write(qword);
            AdminQueryText.WriteTimestamp(msg, row.EventTime);
            msg.WriteInt32(row.ItemRefID);
            msg.WriteInt32(row.dwData);
            msg.WriteByte(row.TargetStorage).WriteByte(row.Operation).WriteByte(row.Slot_From).WriteByte(row.Slot_To);
            msg.WriteString(row.EventPos);
            msg.WriteString(row.strDesc);
            BinaryPrimitives.WriteInt64LittleEndian(qword, row.Gold);
            msg.Write(qword);
        }
        if (rows.Count != 0 && last != null)
            AdminQueryText.WriteTimeText(msg, last.EventTime);
    }

    /// <summary>
    /// AQ_LogSelector::BuildDescription (0x470f80): "Querying Log [&lt;type&gt;] (&lt;sub
    /// type&gt;) : [ CharName &lt;name&gt; ]"; an unknown log type replaces the whole head with
    /// " [INVALID!!!]".
    /// </summary>
    public static string BuildDescription(byte byLogType, byte bySubType, string charName)
    {
        string desc;
        switch (byLogType)
        {
            case LogChar:
                desc = "Querying Log [Character]" + bySubType switch
                {
                    0 => " (Create and Delete)",
                    1 => " (Login and Logout)",
                    2 => " (Dead or Alive)",
                    3 => " (Level or Exp)",
                    4 => " (Stat Change)",
                    5 => " (Item Exchange)",
                    6 => " (Tri-Job)",
                    7 => " (Guild)",
                    8 => " (Skill)",
                    9 => " (SMC Op.)",
                    13 => " (Training Camp)",
                    14 => " (SiegeFortress)",
                    17 => " (Battle Arena)",
                    18 => " (Event Skill Exp)",
                    0xFF => " (ALL)",
                    _ => " (INVALID!!!)",
                };
                break;
            case LogItem:
                desc = "Querying Log [Item]" + bySubType switch
                {
                    0 => " (Inventory)",
                    1 => " (Drop and Pick)",
                    2 => " (Shop)",
                    3 => " (Flea Market)",
                    4 => " (Exchange)",
                    5 => " (Gold)",
                    6 => " (Chest)",
                    7 => " (COS)",
                    8 => " (Alchemy)",
                    9 => " (Premium Exp)",
                    12 => " (Guild Chest)",
                    13 => " (Flea Market Network)",
                    15 => " (Open Market)",
                    16 => " (CodeName)",
                    17 => " (SMC Op.)",
                    21 => " (COS Pick)",
                    22 => " (Item Mall)",
                    23 => " (Avatar Inventory)",
                    25 => " (Avatar Special Item)",
                    26 => " (Socket)",
                    27 => " (Open Market Ticket)",
                    33 => " (Magic Cube)",
                    0xFF => " (ALL)",
                    _ => " (INVALID!!!)",
                };
                break;
            case LogQuest:
                desc = "Querying Log [Quest]";
                break;
            case LogItemSerial:
                desc = "Querying Log [Item Serial History]";
                break;
            default:
                // The whole text is replaced.
                desc = " [INVALID!!!]";
                break;
        }
        return desc + " : [ CharName " + charName + " ]";
    }
}
