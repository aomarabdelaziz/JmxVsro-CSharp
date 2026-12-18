using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// ConcurrentUserLog (SMPlugins\ConcurrentUserLog.dll): the concurrent user log of the division
// DB (_GetConcurrentUserLog) per shard or for all shards, per hour, day, week or month.
// 0x7412 {WORD shard (0 all), BYTE period, string begin, string end}; the answer is the massive
// 0xB412 {WORD shard, (BYTE 1, record)..., BYTE 0}, record {begin, end, WORD shard, DWORD users}.
public sealed class ConcurrentUserLog : PluginPage
{
    public const ushort MsgQueryLog = 0x7412;
    public const ushort MsgQueryLogAck = 0xB412;
    public const int RecordSize = 38;

    private readonly ListView _list;
    private readonly ComboBox _shard;
    private readonly ComboBox _period;
    private readonly DateTimePicker _beginDate;
    private readonly DateTimePicker _beginTime;
    private readonly DateTimePicker _endDate;
    private readonly DateTimePicker _endTime;
    private readonly List<Control> _controls = [];

    public override string Name => "ConcurrentUserLog";

    public ConcurrentUserLog(SmcContext context) : base(context)
    {
        RegisterMassiveHandler(MsgQueryLogAck, OnQueryLogAck);
        // IDD_CONCURRENTUSERLOG (555 x 280)
        D.Label(this, "Shard", 7, 15, 23, 9).TextAlign = ContentAlignment.TopRight;
        _shard = D.Combo(this, 35, 13, 125, 86);
        _beginDate = D.Date(this, 35, 29, 61, 13);
        _beginTime = D.Date(this, 99, 29, 61, 13, bTime: true);
        D.Label(this, "Begin", 15, 31, 19, 8);
        D.Label(this, "End", 179, 31, 13, 8);
        _endDate = D.Date(this, 194, 29, 61, 13);
        _endTime = D.Date(this, 258, 29, 61, 13, bTime: true);
        Button query = D.Button(this, "Query", 322, 29, 74, 13, (_, _) => OnQuery());
        D.Label(this, "Period", 166, 15, 23, 9).TextAlign = ContentAlignment.TopRight;
        _period = D.Combo(this, 194, 13, 124, 86);
        _list = PluginUtil.Anchor(D.List(this, 7, 49, 541, 224));
        Button copy = D.Button(this, "Copy To Clipboard", 322, 13, 73, 13, (_, _) => Lists.CopyAll(_list));
        // "Reload Statistics Data" has no handler in the original.
        Button reload = D.Button(this, "Reload Statistics Data", 400, 29, 148, 13);
        D.Edit(this, 400, 13, 148, 13, bReadOnly: true);
        _controls.AddRange([_shard, query, _beginDate, _beginTime, _endDate, _endTime, _period, _list, copy, reload]);

        AddComboItem(_shard, "All Shards", (ushort)0);
        foreach (CertShard shard in Arch.Shards)
            AddComboItem(_shard, shard.Name, shard.Id);
        _shard.SelectedIndex = 0;
        // No selection: "Query" sends "per hour" until one is chosen.
        AddComboItem(_period, "Per Hour", (byte)0);
        AddComboItem(_period, "Per Day", (byte)1);
        AddComboItem(_period, "Per Week", (byte)2);
        AddComboItem(_period, "Per Month", (byte)3);
    }

    private void EnableControls(bool bEnable)
    {
        foreach (Control control in _controls)
            control.Enabled = bEnable;
    }

    private void OnQuery()
    {
        Msg msg = new(MsgQueryLog);
        msg.WriteUInt16(SelectedData(_shard) is ushort wShard ? wShard : (ushort)0);
        msg.WriteByte(SelectedData(_period) is byte byPeriod ? byPeriod : (byte)0);
        msg.WriteString(PluginUtil.FormatDateTime(_beginDate, _beginTime));
        msg.WriteString(PluginUtil.FormatDateTime(_endDate, _endTime));
        Net.SendMsg(msg);
        EnableControls(false);
    }

    public sealed record LogRecord(SqlTimestamp Begin, SqlTimestamp End, ushort ShardId, uint UserCount)
    {
        public static LogRecord Read(ReadOnlySpan<byte> s) => new(SqlTimestamp.Read(s), SqlTimestamp.Read(s[16..]),
            BinaryPrimitives.ReadUInt16LittleEndian(s[32..]), BinaryPrimitives.ReadUInt32LittleEndian(s[34..]));
    }

    // One shard: a row per record (Begin Time, End Time, UserCount). All shards: a row per begin
    // time (Begin Time, End Time, a column per shard, Total), sorted by the text of the begin
    // time. The shard columns are those of the first row (a later row with other shards writes
    // its counts under the wrong headers, as in the original).
    private void OnQueryLogAck(MassiveMsg msg)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Columns.Clear();
        ushort wShardId = msg.ReadUInt16();
        if (wShardId != 0)
        {
            _list.Columns.Add("Begin Time", 150);
            _list.Columns.Add("End Time", 150);
            _list.Columns.Add("UserCount", 200);
            while (msg.ReadByte() != 0)
            {
                LogRecord record = LogRecord.Read(msg.ReadBytes(RecordSize));
                Lists.AddRow(_list, record, record.Begin, record.End, record.UserCount);
            }
            _list.EndUpdate();
            EnableControls(true);
            return;
        }
        SortedDictionary<string, (SqlTimestamp Begin, SqlTimestamp End, SortedDictionary<ushort, uint> Counts)> rows =
            new(StringComparer.Ordinal);
        while (msg.ReadByte() != 0)
        {
            LogRecord record = LogRecord.Read(msg.ReadBytes(RecordSize));
            string key = record.Begin.ToString();
            if (!rows.TryGetValue(key, out var row))
                rows.Add(key, row = (record.Begin, record.End, new SortedDictionary<ushort, uint>()));
            CertShard? shard = Arch.FindShard(record.ShardId);
            if (shard != null && shard.Id != 0)
                row.Counts.TryAdd(record.ShardId, record.UserCount);
        }
        _list.Columns.Add("Begin Time", 150);
        _list.Columns.Add("End Time", 150);
        bool bShardColumns = false;
        foreach (var row in rows.Values)
        {
            if (!bShardColumns)
            {
                foreach (ushort wId in row.Counts.Keys)
                    _list.Columns.Add(Arch.FindShard(wId)?.Name ?? string.Empty, 100);
                _list.Columns.Add("Total", 100);
                bShardColumns = true;
            }
            List<object?> texts = [row.Begin, row.End];
            uint dwTotal = 0;
            foreach (uint dwCount in row.Counts.Values)
            {
                dwTotal += dwCount;
                texts.Add(dwCount);
            }
            texts.Add(dwTotal);
            Lists.AddRow(_list, null, [.. texts]);
        }
        _list.EndUpdate();
        EnableControls(true);
    }
}
