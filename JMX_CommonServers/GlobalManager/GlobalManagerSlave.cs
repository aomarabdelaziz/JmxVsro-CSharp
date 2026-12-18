using System.Diagnostics;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The job of the slave task of GlobalManager (one thread). It takes the 0x6319 jobs the main
// process puts into its queue and, once enabled, polls the silk purchases every five minutes:
//
//   0x6319 {BYTE 0, BYTE detail ...}        detail 1: load the IP country table from the RIR
//                                           files; 16: IP statistics (answers 0xA319 into the
//                                           main task's queue)
//   0x6319 {BYTE 1, WORD body, 14 bytes}    "exec _GetSilkHistory", 0xA31A relayed to the body
//   0x6319 {BYTE 2, BYTE flag, string}      the last purchase number; flag 16 enables the poll
//
// The poll sends 0x231B {division, the sums of silk_reason 0 and 1, the last purchase number,
// the number of purchases} to the parent body. Its two queries are stored XOR 0x90 (as in the
// original binary) and decoded before use.
public sealed class GlobalManagerSlave : ServerProcessBase
{
    public const uint TaskSlave = 0x01000014;

    private const int SilkPollInterval = 300000;
    private const int SilkHistoryEntrySize = 8;

    // The start of the poll: the highest purchase number from the last one on (one %I64d).
    private static readonly byte[] s_encodedFirstQuery =
    [
        0xe3, 0xf5, 0xfc, 0xf5, 0xf3, 0xe4, 0xb0, 0xfd, 0xf1, 0xe8, 0xb8, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb9, 0xb0, 0xf6, 0xe2, 0xff, 0xfd,
        0xb0, 0xe3, 0xfb, 0xcf, 0xe3, 0xf9, 0xfc, 0xfb, 0xf2, 0xe5, 0xe9, 0xfc, 0xf9, 0xe3, 0xe4, 0xb0, 0xe7, 0xf8, 0xf5, 0xe2, 0xf5, 0xb0,
        0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb0, 0xae, 0xad, 0xb0, 0xb5, 0xd9, 0xa6, 0xa4, 0xf4, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc,
        0xfb, 0xcf, 0xe4, 0xe9, 0xe0, 0xf5, 0xb0, 0xad, 0xb0, 0xa0, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xe2, 0xf5,
        0xf1, 0xe3, 0xff, 0xfe, 0xb0, 0xf9, 0xfe, 0xb0, 0xb8, 0xa0, 0xbc, 0xb0, 0xa1, 0xb9,
    ];

    // The four values of the poll row for the purchases after the last one (four %I64d).
    private static readonly byte[] s_encodedPollQuery =
    [
        0xe3, 0xf5, 0xfc, 0xf5, 0xf3, 0xe4, 0xb0, 0xb8, 0xe3, 0xf5, 0xfc, 0xf5, 0xf3, 0xe4, 0xb0, 0xe3, 0xe5, 0xfd, 0xb8, 0xe3, 0xf9, 0xfc,
        0xfb, 0xcf, 0xff, 0xf6, 0xf6, 0xe3, 0xf5, 0xe4, 0xb9, 0xb0, 0xf6, 0xe2, 0xff, 0xfd, 0xb0, 0xe3, 0xfb, 0xcf, 0xe3, 0xf9, 0xfc, 0xfb,
        0xf2, 0xe5, 0xe9, 0xfc, 0xf9, 0xe3, 0xe4, 0xb0, 0xe7, 0xf8, 0xf5, 0xe2, 0xf5, 0xb0, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb0, 0xae, 0xb0,
        0xb5, 0xd9, 0xa6, 0xa4, 0xf4, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xe4, 0xe9, 0xe0, 0xf5, 0xb0, 0xad, 0xb0,
        0xa0, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xe2, 0xf5, 0xf1, 0xe3, 0xff, 0xfe, 0xb0, 0xad, 0xb0, 0xa0, 0xb9,
        0xbc, 0xb0, 0xb8, 0xb0, 0xe3, 0xf5, 0xfc, 0xf5, 0xf3, 0xe4, 0xb0, 0xe3, 0xe5, 0xfd, 0xb8, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xff, 0xf6,
        0xf6, 0xe3, 0xf5, 0xe4, 0xb9, 0xb0, 0xf6, 0xe2, 0xff, 0xfd, 0xb0, 0xe3, 0xfb, 0xcf, 0xe3, 0xf9, 0xfc, 0xfb, 0xf2, 0xe5, 0xe9, 0xfc,
        0xf9, 0xe3, 0xe4, 0xb0, 0xe7, 0xf8, 0xf5, 0xe2, 0xf5, 0xb0, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb0, 0xae, 0xb0, 0xb5, 0xd9, 0xa6, 0xa4,
        0xf4, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xe4, 0xe9, 0xe0, 0xf5, 0xb0, 0xad, 0xb0, 0xa0, 0xb0, 0xf1, 0xfe,
        0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xe2, 0xf5, 0xf1, 0xe3, 0xff, 0xfe, 0xb0, 0xad, 0xb0, 0xa1, 0xb0, 0xb0, 0xb0, 0xb9, 0xbc,
        0xb0, 0xb8, 0xb0, 0xe3, 0xf5, 0xfc, 0xf5, 0xf3, 0xe4, 0xb0, 0xfd, 0xf1, 0xe8, 0xb8, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb9, 0xb0, 0xf6,
        0xe2, 0xff, 0xfd, 0xb0, 0xe3, 0xfb, 0xcf, 0xe3, 0xf9, 0xfc, 0xfb, 0xf2, 0xe5, 0xe9, 0xfc, 0xf9, 0xe3, 0xe4, 0xb0, 0xe7, 0xf8, 0xf5,
        0xe2, 0xf5, 0xb0, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb0, 0xae, 0xb0, 0xb5, 0xd9, 0xa6, 0xa4, 0xf4, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3,
        0xf9, 0xfc, 0xfb, 0xcf, 0xe4, 0xe9, 0xe0, 0xf5, 0xb0, 0xad, 0xb0, 0xa0, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb, 0xcf,
        0xe2, 0xf5, 0xf1, 0xe3, 0xff, 0xfe, 0xb0, 0xf9, 0xfe, 0xb0, 0xb8, 0xa0, 0xbc, 0xb0, 0xa1, 0xb9, 0xb0, 0xb0, 0xb0, 0xb9, 0xbc, 0xb0,
        0xb8, 0xb0, 0xe3, 0xf5, 0xfc, 0xf5, 0xf3, 0xe4, 0xb0, 0xf3, 0xff, 0xe5, 0xfe, 0xe4, 0xb8, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb9, 0xb0,
        0xf6, 0xe2, 0xff, 0xfd, 0xb0, 0xe3, 0xfb, 0xcf, 0xe3, 0xf9, 0xfc, 0xfb, 0xf2, 0xe5, 0xe9, 0xfc, 0xf9, 0xe3, 0xe4, 0xb0, 0xe7, 0xf8,
        0xf5, 0xe2, 0xf5, 0xb0, 0xd2, 0xe5, 0xe9, 0xde, 0xff, 0xb0, 0xae, 0xb0, 0xb5, 0xd9, 0xa6, 0xa4, 0xf4, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0,
        0xe3, 0xf9, 0xfc, 0xfb, 0xcf, 0xe4, 0xe9, 0xe0, 0xf5, 0xb0, 0xad, 0xb0, 0xa0, 0xb0, 0xf1, 0xfe, 0xf4, 0xb0, 0xe3, 0xf9, 0xfc, 0xfb,
        0xcf, 0xe2, 0xf5, 0xf1, 0xe3, 0xff, 0xfe, 0xb0, 0xf9, 0xfe, 0xb0, 0xb8, 0xa0, 0xbc, 0xb0, 0xa1, 0xb9, 0xb0, 0xb9,
    ];

    public static GlobalManagerSlave? Instance { get; private set; }

    private readonly SortedDictionary<string, uint> _ipStatistics = new(StringComparer.Ordinal);
    private long _lastFailTick;

    public bool RIRLoaded;                  // set by LoadRIRFiles, never read
    public bool SilkHistoryEnabled;
    public long LastSilkPoll;               // ms of the performance counter
    public long LastBuyNo;
    public ServerProcessBase? MainProcess;  // set by GlobalManagerApp.OnLocalDataInitialized

    protected override string RuntimeClassName => "CGlobalManagerSlave";

    public GlobalManagerSlave()
    {
        Instance = this;
    }

    // XOR 0x90 of the stored text.
    public static string DecodeText(byte[] encoded)
    {
        byte[] text = new byte[encoded.Length];
        for (int i = 0; i < encoded.Length; ++i)
            text[i] = (byte)(encoded[i] ^ 0x90);
        return Ansi.Encoding.GetString(text);
    }

    // The %I64d of a decoded query, in order.
    private static string FormatI64(string format, params long[] values)
    {
        System.Text.StringBuilder sb = new();
        int nValue = 0;
        int nPos = 0;
        for (;;)
        {
            int i = format.IndexOf("%I64d", nPos, StringComparison.Ordinal);
            if (i < 0)
                break;
            sb.Append(format, nPos, i - nPos);
            sb.Append(nValue < values.Length ? values[nValue++] : 0);
            nPos = i + 5;
        }
        sb.Append(format, nPos, format.Length - nPos);
        return sb.ToString();
    }

    private static long PerfCounterMs() => (long)(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency * 1000.0);

    // The messages waiting in the queue (a 1 ms wait when there are none) and the silk poll
    // while it is enabled, until the task stops.
    public override void Run(ProcessTask task, int nIndex)
    {
        while (!task.IsStopping)
        {
            if (task.Queue.Pop(out Msg? msg, 1) && msg != null)
            {
                try
                {
                    Dispatch(msg, 0, 0, null);
                    CheckMsgFullyConsumed(msg);
                }
                catch (Exception e)
                {
                    Log.Printf(0x1000000, $"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
                }
            }
            if (SilkHistoryEnabled)
                PollSilkHistory();
        }
        Log.Printf(0x2000001, "GlobalManagerSlave Thread Closed!");
    }

    // 0x6319 only (not the framework handlers).
    protected override void InitMsgHandlers() => RegisterHandler(0x6319, OnMsg_6319);

    // Logs the opcode (the data stays unread).
    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Log.Printf(0x1000000, $"CGlobalManagerSlave::Unhandled Msg: 0x{msg?.Opcode ?? massive?.Opcode:x}");
        msg?.SkipRemaining();
    }

    private void OnMsg_6319(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byOperation = msg!.ReadByte();
        switch (byOperation)
        {
            case 0:
                OnDetailJob(msg);
                break;
            case 1:
                GetSilkHistory(msg);
                break;
            case 2:
                SetSilkHistoryParam(msg);
                break;
            default:
                Log.Printf(0x2000001, $"Unhandled GlobalManager Slave Job Detected!!! ( OperationType : {byOperation:X} )");
                break;
        }
    }

    private void OnDetailJob(Msg msg)
    {
        byte byDetail = msg.ReadByte();
        if (byDetail == 1)
            LoadRIRFiles(msg);
        else if (byDetail == 16)
            IPStatistics(msg);
        else
            Log.Printf(0x2000001, $"Unhandled GlobalManager Slave Job Detected!!! ( DetailType : {byDetail:X}, 514 )");
    }

    // The 0xA319 answers go into the main task's queue.
    private static void PostToMainTask(Msg msg) => GlobalManagerMainProcess.Instance?.Owner?.Queue.Push(msg);

    // Detail 1: reloads Server.cfg and the IP country table, then 0xA319 {2, request, 3} to the
    // main task.
    private void LoadRIRFiles(Msg msg)
    {
        uint dwRequest = msg.ReadUInt32();
        IPCountryTable table = IPCountryTable.GetInstance();
        table.Clear();
        ServerGlobals.Extra.Clear();
        ServerConfig.Load(ServerGlobals.ServiceName);
        table.Reset();
        long qwStart = Environment.TickCount64;
        Log.Printf(0, "Load RIR Files Start");
        string directory = Directory.GetCurrentDirectory();
        string? value = ServerGlobals.FindExtraValue("CountryCodeFile");
        if (value != null)
        {
            string path = $"{directory}\\{value}";
            if (!table.LoadCountryCodeFile(path))
                Log.Printf(0x2000001, $"Loading IP Table is Failed ({path})");
        }
        value = ServerGlobals.FindExtraValue("RIRFileNum");
        int nFiles = value != null ? GmUtil.Atol(value) : 0;
        for (int i = 1; i <= nFiles; ++i)
        {
            value = ServerGlobals.FindExtraValue($"RIRFile{i}");
            if (value == null)
                continue;
            string path = $"{directory}\\{value}";
            if (!table.LoadRIRFileTimed(path))
                Log.Printf(0x2000001, $"Loading IP Table is Failed ({path})");
        }
        Log.Printf(0, $"Load RIR Files End ({Environment.TickCount64 - qwStart} ticks)");
        table.CloseFile();
        Msg answer = new(0xA319);
        answer.WriteByte(2);
        answer.WriteUInt32(dwRequest);
        answer.WriteByte(3);
        PostToMainTask(answer);
        RIRLoaded = true;
    }

    // DB_IPStatistics, detail 16 {string, string, DWORD request}: the logins of the period by
    // country, 0xA319 {0x11, request, DWORD count, {name, DWORD count}...} or {0x19, request,
    // 0x1B}. The two dates go in with their quotes doubled (the original puts them in as they
    // are).
    private void IPStatistics(Msg msg)
    {
        _ipStatistics.Clear();
        string from = msg.ReadString();
        string to = msg.ReadString();
        uint dwRequest = msg.ReadUInt32();
        DBQuery query = new(GmDB.Default, 2, 8);
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            DBRowReader row = q.Row();
            row.ReadUInt32();
            string code = IPCountryTable.GetInstance().FindCountryCode(row.ReadUInt32());
            _ipStatistics[code] = _ipStatistics.GetValueOrDefault(code) + 1;
            return true;
        };
        Msg answer = new(0xA319);
        if (query.ExecuteFormat($"exec _IPStatistics\t'{GmUtil.Sql(from)}', '{GmUtil.Sql(to)}'") < 0)
        {
            Log.Printf(0x2000000, $"CGlobalManagerSlave::OnUSER_IPRANGE_STATISTICS_RESULT_REQ ({query.Query})");
            answer.WriteByte(0x19);
            answer.WriteUInt32(dwRequest);
            answer.WriteByte(0x1B);
            PostToMainTask(answer);
            return;
        }
        answer.WriteByte(0x11);
        answer.WriteUInt32(dwRequest);
        answer.WriteUInt32((uint)_ipStatistics.Count);
        foreach ((string code, uint dwCount) in _ipStatistics)
        {
            answer.WriteString(IPCountryTable.GetInstance().GetCountryName(code));
            answer.WriteUInt32(dwCount);
        }
        PostToMainTask(answer);
    }

    // The time of a silk history entry packed into 32 bits: year - 2000 (6 bits), month (4),
    // day (5), hour (5), minute (6), second (6).
    public static uint PackTimestamp(DBTimestamp ts) =>
        ((uint)(ts.Year - 2000) & 0x3F)
        | (((uint)ts.Month & 0xF) << 6)
        | (((uint)ts.Day & 0x1F) << 10)
        | (((uint)ts.Hour & 0x1F) << 15)
        | (((uint)ts.Minute & 0x3F) << 20)
        | (((uint)ts.Second & 0x3F) << 26);

    // DB_GetSilkHistory, operation 1 {WORD body, 14 bytes}: 0xA31A {DWORD 1, the 14 bytes,
    // BYTE 0, WORD n, n * {DWORD, packed time}} (or BYTE 0xF6 on failure) relayed to the body.
    private void GetSilkHistory(Msg msg)
    {
        ushort wTargetBody = msg.ReadUInt16();
        byte[] req = new byte[14];
        msg.ReadBytes(req);
        uint dw4 = BitConverter.ToUInt32(req, 4);
        byte byC = req[12];
        byte byD = req[13];
        Msg answer = new(0xA31A);
        answer.WriteUInt32(1);
        answer.WriteBytes(req);
        List<(uint Value, uint Time)> entries = [];
        DBQuery query = new(GmDB.Silk, 2, 20);
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            DBRowReader row = q.Row();
            uint dw0 = row.ReadUInt32();
            entries.Add((dw0, PackTimestamp(row.ReadTimestamp())));
            return true;
        };
        // Leave room for the 6008 relay prefix, result byte and WORD entry count.
        int nMaxRows = (Msg.InlineCapacity - answer.WritePos - 8 - 3) / SilkHistoryEntrySize;
        if (query.ExecuteFormat($"exec _GetSilkHistory {(int)dw4}, {byC}, {byD}") < 0 || entries.Count > nMaxRows)
        {
            answer.WriteByte(0xF6);
        }
        else
        {
            answer.WriteByte(0);
            answer.WriteUInt16((ushort)entries.Count);
            foreach ((uint dwValue, uint dwTime) in entries)
            {
                answer.WriteUInt32(dwValue);
                answer.WriteUInt32(dwTime);
            }
        }
        MainProcess?.RelayMsgToBody(answer, wTargetBody, 0, 0, 0);
    }

    // Operation 2 {BYTE flag, string}: the last purchase number; flag 16 enables the poll.
    private void SetSilkHistoryParam(Msg msg)
    {
        byte byFlag = msg.ReadByte();
        string buyNo = msg.ReadString();
        LastBuyNo = GmUtil.Atol64(buyNo);
        if (byFlag == 16)
            SilkHistoryEnabled = true;
    }

    private bool IsSilkHistoryDue() => PerfCounterMs() - LastSilkPoll > SilkPollInterval;

    // The silk poll (every 300000 ms on the silk DB).
    private void PollSilkHistory()
    {
        if (MainProcess == null || !IsSilkHistoryDue() || GmDB.Silk == null)
            return;
        // A failed query waits for the poll interval too (the original ran it again on every
        // pass of the loop, because the poll time is set only after the queries).
        if (_lastFailTick != 0 && Environment.TickCount64 - _lastFailTick < SilkPollInterval)
            return;
        _lastFailTick = Environment.TickCount64;
        DBQuery query = new(GmDB.Silk, 2, 16);
        if (LastSilkPoll == 0)
        {
            if (query.ExecuteFormat(FormatI64(DecodeText(s_encodedFirstQuery), LastBuyNo)) < 0)
            {
                Log.Printf(0x2000000, "You cannot support Silk History Function for User... (ErrCode:0xA8)");
                return;
            }
            LastBuyNo = query.Row().ReadUInt32();
        }
        Array.Clear(query.Buffer);
        if (query.ExecuteFormat(FormatI64(DecodeText(s_encodedPollQuery), LastBuyNo, LastBuyNo, LastBuyNo, LastBuyNo)) < 0)
        {
            Log.Printf(0x2000000, "You cannot support Silk History Function for User... (ErrCode:0x71)");
            return;
        }
        DBRowReader row = query.Row();
        uint dwReason0 = row.ReadUInt32();
        uint dwReason1 = row.ReadUInt32();
        uint dwLastBuyNo = row.ReadUInt32();
        uint dwCount = row.ReadUInt32();
        if (dwLastBuyNo != 0)
            LastBuyNo = dwLastBuyNo;
        ServerBody self = ServerArch.SelfBody!;
        Msg msg = new(0x231B);
        msg.WriteByte(self.DivisionId);
        msg.WriteUInt32(dwReason0);
        msg.WriteUInt32(dwReason1);
        msg.WriteUInt32((uint)LastBuyNo);
        msg.WriteUInt32(dwCount);
        LastSilkPoll = PerfCounterMs();
        _lastFailTick = 0;
        if (!MainProcess.RelayMsgToBody(msg, self.ParentId, 0, 0, 0))
            Log.Printf(0x2000001, "RelayMsg Failed (346) / 100");
    }
}
