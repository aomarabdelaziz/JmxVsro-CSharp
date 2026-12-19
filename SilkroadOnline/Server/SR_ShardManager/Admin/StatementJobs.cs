using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The shared shape of the statement jobs of the SMC console (AQStatementJobs.cpp, the C++
/// macro AQ_STATEMENT_JOB_PARTS; 0x8C bytes): ReadRequest formats one SQL statement from the
/// request, Execute runs it with a row trigger that copies every result row as raw bytes into the
/// response ({BYTE 1, row} per row, a job specific header before the first row, BYTE 0 at the
/// end). The row sizes are the fixed column layouts the console expects.
/// </summary>
public abstract class StatementQueryJob : AdminQueryJob
{
    /// <summary>The connection of the statements (AQ_DBQuery::Setup(trigger, 4)).</summary>
    public const int Connection = 4;
    /// <summary>The size of the statement buffer (szQuery).</summary>
    public const int QuerySize = 0xC00;
    /// <summary>The request result of an unknown target.</summary>
    public const byte ResultUnknownTarget = 10;

    /// <summary>+50 m_byQueryTarget: 0xFF none.</summary>
    public byte QueryTarget { get; set; } = 0xFF;
    /// <summary>+51 m_bySubTarget (AQ_TrijobRanking).</summary>
    public byte SubTarget { get; set; }
    /// <summary>+54 m_strQuery: the statement.</summary>
    public string Query { get; set; } = string.Empty;
    /// <summary>+70 m_strDesc: the console description.</summary>
    public string Desc { get; set; } = string.Empty;

    /// <summary>The header of the rows, written before the first row (WriteRowHeader of the job class).</summary>
    public abstract void WriteRowHeader(MassiveMsg msg);

    /// <summary>
    /// RunStatement (AQ_STATEMENT_RUN_IMPLEMENT): <see cref="Query"/> on connection 4 with the row
    /// trigger (<see cref="StatementRowTrigger"/>) and a row buffer of <paramref name="nRowSize"/>
    /// bytes. The ExecuteFormat result; <paramref name="bNoRow"/> is the "no row yet" flag of the
    /// query (AQ_DBQuery::m_bNoRow) afterwards.
    /// </summary>
    protected int RunStatement(int nRowSize, out bool bNoRow)
    {
        StatementRowTrigger trigger = new(this, nRowSize);
        DBQuery query = new(Services.Db.Session, Connection, nRowSize) { Trigger = trigger.OnQueryRow };
        // "%s": the original passes the statement as the format string.
        int nResult = query.ExecuteFormat(Query);
        bNoRow = trigger.NoRow;
        return nResult;
    }

    /// <summary>
    /// The end of Execute of AQ_Statistics and AQ_TrijobRanking: a failed statement gives result 7,
    /// no row result 4; otherwise BYTE 0 ends the rows.
    /// </summary>
    protected bool RunRows(int nRowSize)
    {
        if (RunStatement(nRowSize, out bool bNoRow) < 0)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        if (bNoRow)
        {
            Result = AdminQueryResults.NotFound;
            return false;
        }
        Response!.WriteByte(0);
        return true;
    }

    /// <summary>StringCchPrintfA into the statement buffer succeeds: the ANSI text with its terminator fits in <paramref name="nSize"/> bytes.</summary>
    protected static bool Fits(string text, int nSize = QuerySize) => Ansi.Encoding.GetByteCount(text) < nSize;

    /// <summary>A console string as it goes into a '%s' of a statement: up to its terminator, the quotes doubled (the original puts it in as it is).</summary>
    protected static string SqlText(string text) => AdminQueryText.EscapeSqlQuotes(CText(text));

    /// <summary>The text up to its first NUL (the C++ formats the c_str of the text).</summary>
    protected static string CText(string text)
    {
        int nEnd = text.IndexOf('\0');
        return nEnd < 0 ? text : text[..nEnd];
    }
}

/// <summary>
/// The row trigger of the statement jobs (AQ_WriteQueryRow; AQ_Statistics_TriggerWriteRow and
/// the like): before a row the row buffer is cleared (ResetRowBuffer), before the first row the
/// job writes its header; after a row it goes to the response as {BYTE 1, row bytes}. Always
/// true (keep reading).
/// </summary>
public sealed class StatementRowTrigger
{
    private readonly StatementQueryJob _job;
    private readonly int _nRowSize;

    /// <summary>A trigger of the job for rows of <paramref name="nRowSize"/> bytes.</summary>
    public StatementRowTrigger(StatementQueryJob job, int nRowSize)
    {
        _job = job;
        _nRowSize = nRowSize;
    }

    /// <summary>AQ_DBQuery::m_bNoRow: no row yet (1 after Setup, cleared on the first row).</summary>
    public bool NoRow { get; private set; } = true;

    /// <summary>The trigger of the DBQuery (called with RowFetched false before and true after each row).</summary>
    public bool OnQueryRow(DBQuery query)
    {
        MassiveMsg msg = _job.Response!;
        if (query.RowFetched)
        {
            msg.WriteByte(1);
            msg.Write(query.Buffer.AsSpan(query.BufferOffset, _nRowSize));
            return true;
        }
        if (NoRow)
        {
            NoRow = false;
            _job.WriteRowHeader(msg);
        }
        query.BufferOffset = 0;
        query.Buffer.AsSpan(0, _nRowSize).Clear();
        return true;
    }
}

/// <summary>AQ_Statistics (0x4005, vftable 0x7881ec): the statistic statements of the console (answer 0x8005).</summary>
public sealed class StatisticsQuery : StatementQueryJob
{
    /// <summary>AQ_OPCODE_STATISTICS.</summary>
    public const ushort ResponseOpcode = 0x8005;

    /// <summary>AQ_Reset_ClearString54 (0x482820): no target, no statement (the description stays).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        QueryTarget = 0xFF;
        Query = string.Empty;
    }

    /// <summary>
    /// AQ_Statistics::ReadRequest (0x480a70): {BYTE target, the arguments of the target} and the
    /// statement of the target (<see cref="BuildQuery"/>); an unknown target skips the message
    /// (result 10). The console strings go in with their quotes doubled. A short message throws
    /// out of the handler, as in the C++ (no catch).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        Query = string.Empty;
        QueryTarget = msg.ReadByte();

        byte byValue = 0;
        string first = string.Empty;
        string second = string.Empty;
        switch (QueryTarget)
        {
            case 1:
            case 6:
            case 9:
            case 11:
            case 25:
                break;
            case 2:
            case 4:
            case 5:
            case 7:
            case 10:
                byValue = msg.ReadByte();
                break;
            case 3:
            case 38:
                first = msg.ReadString();
                byValue = msg.ReadByte();
                break;
            case 8:
            case 39:
                first = msg.ReadString();
                second = msg.ReadString();
                break;
            case 13:
                byValue = msg.ReadByte();
                first = msg.ReadString();
                second = msg.ReadString();
                break;
            default:
                msg.SkipRemaining();
                Result = ResultUnknownTarget;
                return false;
        }

        string query = BuildQuery(QueryTarget, byValue, first, second);
        if (!Fits(query))
        {
            if (QueryTarget == 25)
            {
                Log.Printf(LogFlags.Fatal, "Not exist procedure _TrainingCampRanking");
                return false;
            }
            Diagnostics.AssertFail("AQ_Statistics::ReadRequest: StringCchPrintfA");
            return false;
        }
        Query = query;
        Desc = BuildDescription(QueryTarget);
        return true;
    }

    /// <summary>The statement of a known target (the counts of 4, 7 and 10 at most 100; 10 reads its count but the procedure takes none); empty for another target.</summary>
    public static string BuildQuery(byte byTarget, byte byValue, string first, string second)
    {
        int nTop = byValue > 100 ? 100 : byValue;
        return byTarget switch
        {
            1 => "exec _QueryStatics_GoldAmount",
            2 => $"exec _QueryStatics_LevelDistribution {byValue}",
            3 => $"exec _QueryStatics_CharLastLogout '{SqlText(first)}',{byValue}",
            4 => $"select top {nTop} CharName16,CurLevel,MaxLevel,ExpOffset from _Char with(NOLOCK) order by MaxLevel desc",
            5 => $"exec _QueryStatics_GoldAmount_Level {byValue}",
            6 => "exec _QueryStatics_Guild",
            7 => $"select top {nTop} CharName16, RemainGold from _Char with(NOLOCK) where CharID <> 0 order by RemainGold desc",
            8 => $"exec _CASHITEM_STATISTIC '{SqlText(first)}', '{SqlText(second)}'",
            9 => "select RefObjID, count(RefObjID) from _char with (nolock) group by RefObjID order by count(RefObjID) desc",
            10 => "exec _QueryStatics_UserGoldRanking",
            11 => "select * from _TrijobRewards with (nolock) order by JobType desc",
            13 => $"exec _SMC_GOLD_INCREMENT_BY_TRADE {byValue}, '{SqlText(first)}', '{SqlText(second)}'",
            25 => "exec _TrainingCampRanking",
            38 => $"exec _Query_Statistics_RentItem '{SqlText(first)}', {byValue}",
            39 => $"exec _OPEN_MARKET_STATISTIC '{SqlText(first)}', '{SqlText(second)}'",
            _ => string.Empty,
        };
    }

    /// <summary>AQ_Statistics::BuildDescription (0x481470): "Querying Statistics (&lt;target&gt;)" (38 is " (INVALID!!!)").</summary>
    public static string BuildDescription(byte byTarget) => "Querying Statistics" + byTarget switch
    {
        1 => " (GoldAmount)",
        2 => " (LvDistribution)",
        3 => " (LastLogout)",
        4 => " (LvRanking)",
        5 => " (LvGoldAmount)",
        6 => " (Guild)",
        7 => " (CharGoldRanking)",
        8 => " (CashItemRanking)",
        9 => " (Character Distribution)",
        10 => " (AccountGoldRanking)",
        11 => " (Current Trijob Rewards)",
        13 => " (Gold Increment by Trade)",
        25 => " (HonorRanking)",
        39 => " (OpenMarketRanking)",
        _ => " (INVALID!!!)",
    };

    /// <summary>The row layouts of the console per target (bytes; 0 for another target: no row buffer).</summary>
    public static int GetRowSize(byte byTarget) => byTarget switch
    {
        1 => 16,
        2 => 14,
        3 => 42,
        4 => 75,
        5 => 22,
        6 => 68,
        7 => 72,
        8 => 8,
        9 => 8,
        10 => 136,
        11 => 9,
        13 => 56,
        25 => 69,
        38 => 149,
        39 => 8,
        _ => 0,
    };

    /// <summary>
    /// AQ_Statistics::Execute (0x481080): the response {description, rows of the target's size,
    /// 0}; a failed statement gives result 7, no row result 4.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        return RunRows(GetRowSize(QueryTarget));
    }

    /// <summary>AQ_Statistics::WriteRowHeader: {BYTE 1, BYTE target}.</summary>
    public override void WriteRowHeader(MassiveMsg msg) => msg.WriteByte(1).WriteByte(QueryTarget);
}

/// <summary>AQ_TrijobRanking (0x400C, vftable 0x788328): the ranking tables of a trade job (answer 0x800C).</summary>
public sealed class TrijobRankingQuery : StatementQueryJob
{
    /// <summary>AQ_OPCODE_TRIJOB_RANKING.</summary>
    public const ushort ResponseOpcode = 0x800C;
    /// <summary>The row of the ranking tables: Rank, NickName, JobLevel, JobExp / Contribution.</summary>
    public const int RowSize = 23;

    /// <summary>AQ_Reset_ClearString54 (0x482820): no target, no statement (the description and the sub target stay).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        QueryTarget = 0xFF;
        Query = string.Empty;
    }

    /// <summary>
    /// AQ_TrijobRanking::ReadRequest (0x4824e0): {BYTE job (1 trader, 2 robber, 3 hunter), BYTE
    /// kind (0 activity, 1 contribution)}; another job or kind gives result 10. A short message
    /// throws out of the handler, as in the C++ (no catch).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        Query = string.Empty;
        QueryTarget = msg.ReadByte();
        SubTarget = msg.ReadByte();
        if (QueryTarget != 1 && QueryTarget != 3 && QueryTarget != 2)
        {
            Result = ResultUnknownTarget;
            return false;
        }
        if (SubTarget >= 2)
        {
            Result = ResultUnknownTarget;
            return false;
        }
        Query = BuildQuery(QueryTarget, SubTarget);
        Desc = BuildDescription(QueryTarget, SubTarget);
        return true;
    }

    /// <summary>The statement: "select Rank, NickName, JobLevel, &lt;JobExp|Contribution&gt; from Tab_RefRanking_&lt;job&gt;&lt;kind&gt; order by rank desc".</summary>
    public static string BuildQuery(byte byJob, byte byKind)
    {
        string job = byJob switch
        {
            1 => "Trader",
            2 => "Robber",
            3 => "Hunter",
            _ => string.Empty,
        };
        string kind = byKind switch
        {
            0 => "Activity",
            1 => "Contribution",
            _ => string.Empty,
        };
        string columns = "Rank, NickName, JobLevel, " + byKind switch
        {
            0 => "JobExp",
            1 => "Contribution",
            _ => string.Empty,
        };
        return $"select {columns} from Tab_RefRanking_{job}{kind} order by rank desc";
    }

    /// <summary>AQ_TrijobRanking::BuildDescription (0x482a70): "Querying Trijob Ranking (&lt;job&gt;) (&lt;kind&gt;)".</summary>
    public static string BuildDescription(byte byJob, byte byKind) =>
        "Querying Trijob Ranking" +
        byJob switch
        {
            1 => " (Trader)",
            2 => " (Robber)",
            3 => " (Hunter)",
            _ => " (INVALID!!!)",
        } +
        byKind switch
        {
            0 => " (Activity)",
            1 => " (Contribution)",
            _ => " (INVALID!!!)",
        };

    /// <summary>
    /// AQ_TrijobRanking::Execute (0x482840): the response {description, rows of 23 bytes, 0}; a
    /// failed statement gives result 7, no row result 4.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        return RunRows(RowSize);
    }

    /// <summary>AQ_TrijobRanking::WriteRowHeader: {BYTE 1, BYTE job, BYTE kind}.</summary>
    public override void WriteRowHeader(MassiveMsg msg) => msg.WriteByte(1).WriteByte(QueryTarget).WriteByte(SubTarget);
}

/// <summary>AQ_UserDataSelector (0x4008, vftable 0x788468): the characters of an account (answer 0x8008).</summary>
public sealed class UserDataSelectorQuery : StatementQueryJob
{
    /// <summary>AQ_OPCODE_USER_DATA_SELECT.</summary>
    public const ushort ResponseOpcode = 0x8008;
    /// <summary>The row of the _QueryUserChar* procedures.</summary>
    public const int RowSize = 192;
    /// <summary>The size of the description buffer (szDesc).</summary>
    public const int DescSize = 0xFF;

    /// <summary>Not in the original: the shard ID of the row header instead of the self body (tests).</summary>
    internal ushort? ShardIdOverride { get; set; }

    /// <summary>AQ_UserDataSelector::ReleaseId (0x483c70): no description, no target (the statement stays).</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Desc = string.Empty;
        QueryTarget = 0xFF;
    }

    /// <summary>
    /// AQ_UserDataSelector::ReadRequest (0x483a10): {BYTE target (1 user ID, 2 char name, 3 nick
    /// name), name}; another target skips the message (result 10). The name goes into the
    /// statement with its quotes doubled, into the description as it is. A short message throws
    /// out of the handler, as in the C++ (no catch).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        Desc = string.Empty;
        QueryTarget = msg.ReadByte();
        string name = msg.ReadString();

        string query = BuildQuery(QueryTarget, name);
        if (query.Length == 0)
        {
            msg.SkipRemaining();
            Result = ResultUnknownTarget;
            return false;
        }
        if (!Fits(query))
        {
            Diagnostics.AssertFail("AQ_UserDataSelector::ReadRequest: StringCchPrintfA");
            return false;
        }
        Query = query;

        string desc = BuildDescription(QueryTarget, name);
        if (!Fits(desc, DescSize))
        {
            Diagnostics.AssertFail("AQ_UserDataSelector::ReadRequest: StringCchPrintfA desc");
            return false;
        }
        Desc = desc;
        return true;
    }

    /// <summary>The statement of the target (_QueryUserCharByUserID / ByCharName / ByNickName 'name'); empty for another target.</summary>
    public static string BuildQuery(byte byTarget, string name) => byTarget switch
    {
        1 => $"_QueryUserCharByUserID '{SqlText(name)}'",
        2 => $"_QueryUserCharByCharName '{SqlText(name)}'",
        3 => $"_QueryUserCharByNickName '{SqlText(name)}'",
        _ => string.Empty,
    };

    /// <summary>The description of the target (the name as it is).</summary>
    public static string BuildDescription(byte byTarget, string name) => byTarget switch
    {
        1 => $"Querying Character List of User [UserID: {CText(name)}]",
        2 => $"Querying Character List of User [CharName: {CText(name)}]",
        _ => $"Querying User Info by [NickName: {CText(name)}]",
    };

    /// <summary>
    /// AQ_UserDataSelector::Execute (0x483c90): the response {description, rows of 192 bytes, 0};
    /// a failed statement or no row gives result 7.
    /// </summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        Response!.WriteString(Desc);
        if (RunStatement(RowSize, out bool bNoRow) < 0 || bNoRow)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        Response.WriteByte(0);
        return true;
    }

    /// <summary>AQ_UserDataSelector::WriteRowHeader: {BYTE 1, BYTE target, WORD shard ID of the self body (g_pSelfBody)}.</summary>
    public override void WriteRowHeader(MassiveMsg msg) =>
        msg.WriteByte(1).WriteByte(QueryTarget).WriteUInt16(ShardIdOverride ?? ShardMainProcess.ShardID);
}
