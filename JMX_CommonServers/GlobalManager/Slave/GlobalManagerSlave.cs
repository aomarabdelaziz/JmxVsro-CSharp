using System.Diagnostics;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Slave;

/// <summary>
/// The slave task of the GlobalManager (one thread): slow database work the main process hands
/// over with 0x6319, and the silk purchase poll.
/// </summary>
/// <remarks>
/// <code>
/// 0x6319 {BYTE 0, BYTE detail ...}      detail 1: reload the IP country table; 16: IP statistics
///                                       (answers 0xA319 into the main task's queue)
/// 0x6319 {BYTE 1, WORD body, 14 bytes}  "exec _GetSilkHistory", 0xA31A relayed to the body
/// 0x6319 {BYTE 2, BYTE flag, string}    the last purchase number; flag 16 enables the poll
/// </code>
/// Once enabled, the poll sends 0x231B {division, silk of reason 0 and 1, last purchase number,
/// purchases} to the parent body every 5 minutes.
/// </remarks>
public sealed class GlobalManagerSlave : ServerProcessBase
{
    public const uint TaskSlave = 0x01000014;

    private const int SilkPollIntervalMs = 300000;
    private const int SilkHistoryEntrySize = 8;

    private readonly Func<ServerProcessBase?> _mainProcess;
    private readonly Dictionary<string, uint> _ipStatistics = new(StringComparer.Ordinal);
    private readonly IPCountryTable _ipCountries = new();
    private bool _silkPollEnabled;
    private bool _silkPollStarted;      // the first query found the start (the original's poll time != 0)
    private long _nextSilkPoll;         // Stopwatch timestamp; 0 = due
    private long _lastBuyNo;

    /// <param name="mainProcess">The main process, once it runs (relays and answers go through it).</param>
    public GlobalManagerSlave(Func<ServerProcessBase?> mainProcess)
    {
        _mainProcess = mainProcess;
    }

    protected override string RuntimeClassName => "CGlobalManagerSlave";

    /// <summary>Queues a job (0x6319) for the slave thread.</summary>
    public bool Post(Msg job) => Owner?.Queue.Push(job) ?? false;

    /// <summary>
    /// Handles the queued jobs and runs the silk poll while it is enabled. The thread sleeps until
    /// a job arrives or the poll is due; the original woke up every millisecond.
    /// </summary>
    public override void Run(ProcessTask task, int index)
    {
        while (!task.IsStopping)
        {
            if (task.Queue.Pop(out Msg? msg, MillisecondsUntilPoll()) && msg is not null)
            {
                try
                {
                    Dispatch(msg, 0, 0, null);
                    CheckMsgFullyConsumed(msg);
                }
                catch (Exception e)
                {
                    Log.Warning($"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
                }
            }
            if (_silkPollEnabled && Stopwatch.GetTimestamp() >= _nextSilkPoll)
                PollSilkHistory();
        }
        Log.Printf(Log.FatalToFileFlags, "GlobalManagerSlave Thread Closed!");
    }

    private int MillisecondsUntilPoll()
    {
        if (!_silkPollEnabled)
            return Timeout.Infinite;
        long remaining = (long)Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), Math.Max(_nextSilkPoll, Stopwatch.GetTimestamp())).TotalMilliseconds;
        return (int)Math.Clamp(remaining, 0, SilkPollIntervalMs);
    }

    // 0x6319 only (not the framework handlers).
    protected override void InitMsgHandlers() => HandlePacket(GlobalOpcodes.SlaveJob, OnJob);

    protected override void OnUnhandledMsg(Msg? msg, uint relayId, uint context, MassiveMsg? massive)
    {
        Log.Warning($"CGlobalManagerSlave::Unhandled Msg: 0x{msg?.Opcode ?? massive?.Opcode:x}");
        msg?.SkipRemaining();
    }

    private void OnJob(Msg msg)
    {
        byte operation = msg.ReadByte();
        switch (operation)
        {
            case 0:
                byte detail = msg.ReadByte();
                if (detail == 1)
                    ReloadIPCountryTable(msg);
                else if (detail == 16)
                    SendIPStatistics(msg);
                else
                    Log.Printf(Log.FatalToFileFlags, $"Unhandled GlobalManager Slave Job Detected!!! ( DetailType : {detail:X}, 514 )");
                break;
            case 1:
                SendSilkHistory(msg);
                break;
            case 2:
                // {BYTE flag, string last purchase number}: flag 16 enables the poll.
                byte flag = msg.ReadByte();
                _lastBuyNo = GmUtil.Atol64(msg.ReadString());
                if (flag == 16)
                    _silkPollEnabled = true;
                break;
            default:
                Log.Printf(Log.FatalToFileFlags, $"Unhandled GlobalManager Slave Job Detected!!! ( OperationType : {operation:X} )");
                break;
        }
    }

    // 0xA319 answers go into the main task's queue (the service manager answers the SMC).
    private void PostToMainTask(Msg msg) => _mainProcess()?.Owner?.Queue.Push(msg);

    // ---------------------------------------------------------------------------------------
    // IP country table

    /// <summary>
    /// Detail 1 {DWORD request}: reloads Server.cfg and the IP country table from the RIR files,
    /// then 0xA319 {2, request, 3}.
    /// </summary>
    private void ReloadIPCountryTable(Msg msg)
    {
        uint request = msg.ReadUInt32();
        IPCountryTable table = _ipCountries;
        table.Clear();
        ServerGlobals.Extra.Clear();
        ServerConfig.Load(ServerGlobals.ServiceName);
        table.Reset();

        long start = Environment.TickCount64;
        Log.Notify("Load RIR Files Start");
        string directory = Directory.GetCurrentDirectory();
        if (ServerGlobals.FindExtraValue("CountryCodeFile") is { } countryFile)
        {
            string path = $"{directory}\\{countryFile}";
            if (!table.LoadCountryCodeFile(path))
                Log.Printf(Log.FatalToFileFlags, $"Loading IP Table is Failed ({path})");
        }
        int files = ServerGlobals.FindExtraValue("RIRFileNum") is { } count ? GmUtil.Atol(count) : 0;
        for (int i = 1; i <= files; i++)
        {
            if (ServerGlobals.FindExtraValue($"RIRFile{i}") is not { } file)
                continue;
            string path = $"{directory}\\{file}";
            if (!table.LoadRIRFileTimed(path))
                Log.Printf(Log.FatalToFileFlags, $"Loading IP Table is Failed ({path})");
        }
        Log.Notify($"Load RIR Files End ({Environment.TickCount64 - start} ticks)");
        table.CloseFile();

        PostToMainTask(new Msg(GlobalOpcodes.SlaveJobAck).WriteByte(2).WriteUInt32(request).WriteByte(3));
    }

    /// <summary>
    /// Detail 16 {string from, string to, DWORD request}: the logins of the period by country,
    /// 0xA319 {0x11, request, DWORD count, {country, DWORD logins}...} or {0x19, request, 0x1B}.
    /// </summary>
    private void SendIPStatistics(Msg msg)
    {
        _ipStatistics.Clear();
        string from = msg.ReadString();
        string to = msg.ReadString();
        uint request = msg.ReadUInt32();
        IPCountryTable table = _ipCountries;
        DBQuery query = new(GmDB.Default, 2, 8)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                row.ReadUInt32();
                string code = table.FindCountryCode(row.ReadUInt32());
                _ipStatistics[code] = _ipStatistics.GetValueOrDefault(code) + 1;
                return true;
            },
        };

        Msg answer = new(GlobalOpcodes.SlaveJobAck);
        if (query.ExecuteFormat($"exec _IPStatistics\t'{GmUtil.Sql(from)}', '{GmUtil.Sql(to)}'") < 0)
        {
            Log.Fatal($"CGlobalManagerSlave::OnUSER_IPRANGE_STATISTICS_RESULT_REQ ({query.Query})");
            PostToMainTask(answer.WriteByte(0x19).WriteUInt32(request).WriteByte(0x1B));
            return;
        }
        answer.WriteByte(0x11).WriteUInt32(request).WriteUInt32((uint)_ipStatistics.Count);
        foreach ((string code, uint logins) in _ipStatistics.OrderBy(s => s.Key, StringComparer.Ordinal))
            answer.WriteString(table.GetCountryName(code)).WriteUInt32(logins);
        PostToMainTask(answer);
    }

    // ---------------------------------------------------------------------------------------
    // Silk history

    /// <summary>
    /// Operation 1 {WORD body, 14 bytes}: "exec _GetSilkHistory"; 0xA31A {DWORD 1, the 14 bytes,
    /// BYTE 0, WORD n, n × {DWORD, packed time}} (or BYTE 0xF6 on failure) relayed to the body.
    /// </summary>
    private void SendSilkHistory(Msg msg)
    {
        ushort targetBody = msg.ReadUInt16();
        byte[] request = new byte[14];
        msg.ReadBytes(request);
        uint jid = BitConverter.ToUInt32(request, 4);

        Msg answer = new Msg(GlobalOpcodes.SilkHistoryAck).WriteUInt32(1);
        answer.WriteBytes(request);
        List<(uint Value, uint Time)> entries = [];
        DBQuery query = new(GmDB.Silk, 2, 20)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                uint value = row.ReadUInt32();
                entries.Add((value, PackTimestamp(row.ReadTimestamp())));
                return true;
            },
        };
        // Leave room for the relay prefix (8), the result byte and the WORD count.
        int maxRows = (Msg.InlineCapacity - answer.WritePos - 8 - 3) / SilkHistoryEntrySize;
        if (query.ExecuteFormat($"exec _GetSilkHistory {(int)jid}, {request[12]}, {request[13]}") < 0 || entries.Count > maxRows)
        {
            answer.WriteByte(0xF6);
        }
        else
        {
            answer.WriteByte(0).WriteUInt16((ushort)entries.Count);
            foreach ((uint value, uint time) in entries)
                answer.WriteUInt32(value).WriteUInt32(time);
        }
        _mainProcess()?.RelayMsgToBody(answer, targetBody, 0, 0, 0);
    }

    /// <summary>
    /// The time of a silk history entry in 32 bits: year - 2000 (6 bits), month (4), day (5),
    /// hour (5), minute (6), second (6).
    /// </summary>
    public static uint PackTimestamp(DBTimestamp ts) =>
        ((uint)(ts.Year - 2000) & 0x3F)
        | (((uint)ts.Month & 0xF) << 6)
        | (((uint)ts.Day & 0x1F) << 10)
        | (((uint)ts.Hour & 0x1F) << 15)
        | (((uint)ts.Minute & 0x3F) << 20)
        | (((uint)ts.Second & 0x3F) << 26);

    /// <summary>
    /// The silk poll on the silk DB. A failed query waits for the interval too (the original ran
    /// it again on every pass of its loop).
    /// </summary>
    private void PollSilkHistory()
    {
        _nextSilkPoll = Stopwatch.GetTimestamp() + SilkPollIntervalMs * Stopwatch.Frequency / 1000;
        ServerProcessBase? main = _mainProcess();
        if (main is null || GmDB.Silk is null || ServerArch.SelfBody is not { } self)
            return;

        DBQuery query = new(GmDB.Silk, 2, 16);
        if (!_silkPollStarted)
        {
            if (query.ExecuteFormat(SilkQueries.FirstPurchase(_lastBuyNo)) < 0)
            {
                Log.Fatal("You cannot support Silk History Function for User... (ErrCode:0xA8)");
                return;
            }
            _lastBuyNo = query.Row().ReadUInt32();
        }
        Array.Clear(query.Buffer);
        if (query.ExecuteFormat(SilkQueries.PurchasesSince(_lastBuyNo)) < 0)
        {
            Log.Fatal("You cannot support Silk History Function for User... (ErrCode:0x71)");
            return;
        }

        DBRowReader row = query.Row();
        uint reason0 = row.ReadUInt32();
        uint reason1 = row.ReadUInt32();
        uint lastBuyNo = row.ReadUInt32();
        uint purchases = row.ReadUInt32();
        if (lastBuyNo != 0)
            _lastBuyNo = lastBuyNo;
        _silkPollStarted = true;

        Msg summary = new Msg(GlobalOpcodes.SilkSummary).WriteByte(self.DivisionId).WriteUInt32(reason0)
                                                        .WriteUInt32(reason1).WriteUInt32((uint)_lastBuyNo).WriteUInt32(purchases);
        if (!main.RelayMsgToBody(summary, self.ParentId, 0, 0, 0))
            Log.Printf(Log.FatalToFileFlags, "RelayMsg Failed (346) / 100");
    }
}
