using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// A _Schedule row (0x913 bytes, packed): NewSchedule::SCHEDULE_DATA with the dates as
// TIMESTAMP_STRUCTs. The plugin writes the "Param" box into Name and the "Desc" box into Param.
public sealed class ScheduleRow
{
    public const int Size = 0x913;

    public uint ScheduleIdx, DefineIdx;
    public SqlTimestamp Begin, End;
    public int Type, Interval;
    public byte DayOfWeek, Day, Week, Month, Hour, Minute, Second;
    public int Duration, RepeatInterval, RepeatLength;
    public string Name = string.Empty;      // 256
    public string Param = string.Empty;     // 2000

    public byte[] ToBytes()
    {
        byte[] r = new byte[Size];
        Span<byte> s = r;
        BinaryPrimitives.WriteUInt32LittleEndian(s, ScheduleIdx);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], DefineIdx);
        Begin.Write(s[8..]);
        End.Write(s[0x18..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x28..], Type);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x2C..], Interval);
        r[0x30] = DayOfWeek;
        r[0x31] = Day;
        r[0x32] = Week;
        r[0x33] = Month;
        r[0x34] = Hour;
        r[0x35] = Minute;
        r[0x36] = Second;
        BinaryPrimitives.WriteInt32LittleEndian(s[0x37..], Duration);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x3B..], RepeatInterval);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x3F..], RepeatLength);
        Ansi.SetFixedString(s.Slice(0x43, 256), Name);
        Ansi.SetFixedString(s.Slice(0x143, 2000), Param);
        return r;
    }

    // 0x801A rows, field by field.
    public static ScheduleRow Read(MassiveMsg m) => new()
    {
        ScheduleIdx = m.ReadUInt32(),
        DefineIdx = m.ReadUInt32(),
        Begin = SqlTimestamp.Read(m),
        End = SqlTimestamp.Read(m),
        Type = m.ReadInt32(),
        Interval = m.ReadInt32(),
        DayOfWeek = m.ReadByte(),
        Day = m.ReadByte(),
        Week = m.ReadByte(),
        Month = m.ReadByte(),
        Hour = m.ReadByte(),
        Minute = m.ReadByte(),
        Second = m.ReadByte(),
        Duration = m.ReadInt32(),
        RepeatInterval = m.ReadInt32(),
        RepeatLength = m.ReadInt32(),
        Name = Ansi.GetFixedString(m.ReadBytes(256)),
        Param = Ansi.GetFixedString(m.ReadBytes(2000)),
    };

    public static string TypeName(int nType) => nType switch
    {
        1 => "Everyday, for (Duration) from (Start Time)",
        2 => "Every (Day Term), (Day)th day for (Duration) from (Start Time)",
        3 => "Every week, specific (DayOfWeek) for (Duration) from (Start Time)",
        4 => "Every (Week Term) week, (DayOfWeek) of (Week)th week for (Duration) from (Start Time)",
        5 => "Every month, (DayOfWeek) of (Week)th week for (Duration) from (Start Time)",
        6 => "Every month, (Day)th day for (Duration) from (Start Time)",
        7 => "Every (Month) month, (Month Term)th month & (DayOfWeek) in (Week)th week for (Duration) from (Start Time)",
        8 => "Every (Month) month, (Month Term)th month, (Day)th day for (Duration) from (Start Time)",
        9 => "Every (Repeat Min) minute, stay (Active Min) minutes for (Duration) from (Start Time)",
        10 => "At Once for (Duration) from (Start Time)",
        _ => string.Empty,
    };

    public static readonly string[] DayNames = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    public static string DayOfWeekName(int n) => n is >= 1 and <= 7 ? DayNames[n - 1] : string.Empty;

    public static byte DayOfWeekFromName(string name)
    {
        int n = Array.IndexOf(DayNames, name);
        return (byte)(n < 0 ? 0 : n + 1);
    }

    // The text of the schedule: validity, rule, daily start and end (today's start time plus
    // the duration), minutes.
    public string Describe()
    {
        DateTime now = DateTime.Now;
        DateTime start = new DateTime(now.Year, now.Month, now.Day).AddHours(Hour).AddMinutes(Minute).AddSeconds(Second);
        DateTime end = start.AddSeconds(Duration);
        string validity = $"[ {Begin.Year:D2}:{Begin.Month:D2}:{Begin.Day:D2} - {End.Year:D2}:{End.Month:D2}:{End.Day:D2} ]";
        string times = $"{Hour:D2}:{Minute:D2}:{Second:D2} ~ {end.Hour:D2}:{end.Minute:D2}:{end.Second:D2}";
        string dayOfWeek = DayOfWeekName(DayOfWeek);
        return Type switch
        {
            1 => $"{validity} Everydays, {times} ( {Duration / 60} min )",
            2 => $"{validity} Every {Interval} days, {times} ( {Duration / 60} min )",
            3 => $"{validity} Every Weeks, {dayOfWeek} {times} ( {Duration / 60} min )",
            4 => $"{validity} Every {Interval} weeks, {Week}th week {dayOfWeek} {times} ( {Duration / 60} min )",
            5 => $"{validity} Every months, {Week}th week {dayOfWeek} {times} ( {Duration / 60} min )",
            6 => $"{validity} Every months, {Day} day {times} ( {Duration / 60} min )",
            7 => $"{validity} Every {Interval} months, {Month}th months {Week}th week {dayOfWeek} {times} ( {Duration / 60} min )",
            8 => $"{validity} Every {Interval} months, {Month}th months {Day} day {times} ( {Duration / 60} min )",
            9 => $"{validity} for {times}, Every {RepeatInterval} Minute Repeaticion, Each Maintain {RepeatLength} Minute",
            10 => $"[ {Begin.Year:D2}-{Begin.Month:D2}-{Begin.Day:D2} {Begin.Hour:D2}:{Begin.Minute:D2}:{Begin.Second:D2} ~ " +
                  $"{End.Year:D2}-{End.Month:D2}-{End.Day:D2} {End.Hour:D2}:{End.Minute:D2}:{End.Second:D2}, at once",
            _ => string.Empty,
        };
    }

    // Clears the times of the validity dates (for "at once" sets them from the start time and
    // the duration plus 10 s) and checks the fields the type uses; logs the first wrong one.
    public bool Validate()
    {
        Begin = Begin with { Hour = 0, Minute = 0, Second = 0 };
        End = End with { Hour = 0, Minute = 0, Second = 0 };
        if (Duration <= 0)
            return Fail("^2Duration( 0 ) is wrong !! ");
        bool bCheckDay = false, bCheckWeek = false, bCheckDayOfWeek = false;
        switch (Type)
        {
            case 2:
                if (Interval <= 0)
                    return Fail("^2Type Term Value is wrong !! ");
                bCheckDay = true;
                break;
            case 3:
                bCheckDayOfWeek = true;
                break;
            case 4:
                if (Interval <= 0)
                    return Fail("^2Type Term Value is wrong !! ");
                bCheckWeek = true;
                break;
            case 5:
                bCheckWeek = true;
                break;
            case 6:
                bCheckDay = true;
                break;
            case 7:
            case 8:
                if (Interval <= 0)
                    return Fail("^2Type Term Value is wrong !! ");
                if (Month == 0)
                    return Fail("^2Month Value is wrong !! ");
                if (Type == 7)
                    bCheckWeek = true;
                else
                    bCheckDay = true;
                break;
            case 9:
                if (RepeatInterval <= 0)
                    return Fail("^2Repeat Minute Value is wrong !! ");
                if (RepeatLength <= 0)
                    return Fail("^2Active Minute Value is wrong !! ");
                return true;
            case 10:
            {
                Begin = Begin with { Hour = Hour, Minute = Minute, Second = Second };
                DateTime end = new DateTime(Begin.Year, Begin.Month, Begin.Day, Hour, Minute, Second).AddSeconds(Duration + 10);
                End = SqlTimestamp.FromDateTime(end);
                return true;
            }
            default:
                return true;
        }
        if (bCheckDay)
            return Day != 0 || Fail("^2Day Value is wrong !! ");
        if (bCheckWeek)
        {
            if (Week == 0)
                return Fail("^2Week Value is wrong !! ");
            bCheckDayOfWeek = true;
        }
        if (bCheckDayOfWeek && DayOfWeek == 0)
            return Fail("^2DayOfWeek Value is wrong !! ");
        return true;
    }

    private static bool Fail(string text)
    {
        SmcLog.Write(SmcLog.Fatal, text);
        return false;
    }
}

// SR_Scheduler (SMPlugins\SR_Scheduler.dll): the schedules of a shard (_RefScheduleDefine,
// _Schedule, _LogSchedule of the shard DB), asked from the shard's SR_ShardManager through
// 0x7203: 0x4019 (defines, 0x8019), 0x401A (schedules of a define, 0x801A), 0x401B (insert or
// delete, 0x801B), 0x4020 (log, 0x8020). "All Delete", "Set All Shard Like Current Shard",
// "Execute" and the "Time Change" pickers have no handler in the original.
public sealed class SRScheduler : PluginPage
{
    public const ushort MsgScheduleInit = 0x4019;
    public const ushort MsgScheduleDefine = 0x401A;
    public const ushort MsgScheduleChange = 0x401B;
    public const ushort MsgScheduleLog = 0x4020;

    private static readonly Dlu s_d = new(new Font("Microsoft Sans Serif", 8f));

    // Schedule Controler
    private readonly ComboBox _shard, _type, _dayOfWeek, _durationHour, _durationMin, _durationSec;
    private readonly ListView _defineList, _scheduleList;
    private readonly DateTimePicker _beginDate, _endDate, _startTime, _currentDate, _currentTime;
    private readonly TextBox _typeData, _month, _week, _day, _repeatMin, _activeMin, _desc, _param, _durationDay;
    private readonly Label _typeDataLabel;
    // Schedule Log
    private readonly ComboBox _logShard;
    private readonly DateTimePicker _logBeginDate, _logBeginTime, _logEndDate, _logEndTime;
    private readonly ListView _logList;
    private readonly Button _logQuery;

    public override string Name => "SR_Scheduler";

    public SRScheduler(SmcContext context) : base(context)
    {
        RegisterMassiveHandler(0x8019, OnScheduleInitAck);
        RegisterMassiveHandler(0x801A, OnScheduleDefineAck);
        RegisterMassiveHandler(0x801B, OnScheduleChangeAck);
        RegisterMassiveHandler(0x8020, OnScheduleLogAck);
        Font = new Font("Microsoft Sans Serif", 8f);

        TabControl tabs = new() { Dock = DockStyle.Fill };
        Controls.Add(tabs);
        TabPage controler = new("Schedule Controler");
        TabPage log = new("Schedule Log");
        tabs.TabPages.Add(controler);
        tabs.TabPages.Add(log);

        // IDD_SCHEDULE_CONTROLER (675 x 346)
        Dlu d = s_d;
        _shard = d.Combo(controler, 42, 15, 511, 119);
        d.Label(controler, "Shard :", 9, 15, 24, 8);
        d.Label(controler, "Schedule Define Name : |", 9, 34, 90, 8);
        d.Label(controler, "Schedule :", 8, 212, 34, 8);
        d.Group(controler, "Schedule Setting", 7, 146, 661, 65);
        d.Button(controler, "Add", 534, 193, 39, 12, (_, _) => OnAdd()).BringToFront();
        _defineList = d.List(controler, 7, 46, 661, 97, ("Idx", 100), ("Schedule Define Name", 350), ("Desc", 500));
        _defineList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _scheduleList = PluginUtil.Anchor(d.List(controler, 7, 221, 661, 118, ("Idx", 100), ("Schedule Type", 500), ("Param", 100), ("Desc", 250)));
        _beginDate = d.Date(controler, 543, 159, 53, 12);
        _endDate = d.Date(controler, 607, 159, 53, 12);
        _startTime = d.Date(controler, 406, 177, 68, 12, bTime: true);
        _typeData = d.Edit(controler, 500, 159, 18, 12);
        d.Label(controler, "Type :", 19, 159, 22, 8);
        d.Label(controler, "Date :", 521, 160, 21, 8);
        d.Label(controler, "Start Time :", 365, 177, 40, 8);
        d.Label(controler, "~", 599, 158, 8, 8);
        _month = d.Edit(controler, 42, 177, 18, 12);
        _week = d.Edit(controler, 88, 177, 18, 12);
        _day = d.Edit(controler, 129, 177, 18, 12);
        _dayOfWeek = d.Combo(controler, 195, 177, 42, 90, bDropDownList: false);
        _repeatMin = d.Edit(controler, 283, 177, 18, 12);
        _activeMin = d.Edit(controler, 344, 177, 18, 12);
        d.Label(controler, "Month :", 15, 177, 26, 8);
        d.Label(controler, "Week :", 63, 177, 24, 8);
        d.Label(controler, "Day :", 110, 177, 18, 8);
        d.Label(controler, "DayOfWeek :", 150, 177, 44, 8);
        d.Label(controler, "Repeat Min :", 241, 177, 42, 8);
        d.Label(controler, "Active Min :", 305, 177, 38, 8);
        _typeDataLabel = d.Label(controler, "Type Data :", 458, 159, 41, 8);
        _currentTime = d.Date(controler, 283, 32, 70, 12, bTime: true);
        _currentDate = d.Date(controler, 176, 32, 101, 12);
        _currentDate.Format = DateTimePickerFormat.Long;
        _type = d.Combo(controler, 42, 159, 411, 119);
        d.Button(controler, "Delete", 579, 193, 35, 12, (_, _) => OnDelete()).BringToFront();
        _desc = d.Edit(controler, 284, 194, 243, 12);
        d.Label(controler, "Desc :", 260, 194, 21, 8);
        d.Label(controler, "Currnet Time :", 126, 34, 49, 8);
        d.Button(controler, "Refresh", 633, 32, 35, 11, (_, _) => OnShardChange());
        d.Label(controler, "Duration :", 478, 177, 33, 10);
        _durationDay = d.Edit(controler, 525, 177, 19, 12);
        _durationHour = d.Combo(controler, 559, 177, 25, 119);
        _durationMin = d.Combo(controler, 597, 177, 25, 119);
        _durationSec = d.Combo(controler, 634, 177, 25, 119);
        d.Label(controler, "(D)", 514, 177, 11, 8);
        d.Label(controler, "(H)", 547, 177, 11, 8);
        d.Label(controler, "(M)", 585, 177, 12, 8);
        d.Label(controler, "(S)", 623, 177, 10, 8);
        d.Label(controler, "Param : ( reserved )", 15, 194, 28, 8);
        _param = d.Edit(controler, 42, 194, 209, 12);
        d.Button(controler, "Set All Shard Like Current Shard", 559, 15, 109, 12);
        DateTimePicker changeDate = d.Date(controler, 410, 32, 101, 12);
        changeDate.Format = DateTimePickerFormat.Long;
        d.Date(controler, 518, 32, 68, 12, bTime: true);
        d.Button(controler, "Execute", 593, 32, 33, 11);
        d.Label(controler, "Time Change :", 360, 34, 49, 8);
        d.Button(controler, "All Delete", 619, 193, 41, 12).BringToFront();
        foreach (Control control in controler.Controls)
        {
            if (control is not GroupBox)
                control.BringToFront();
        }
        _currentDate.Enabled = false;
        _currentTime.Enabled = false;
        _scheduleList.Enabled = false;
        _defineList.Click += (_, _) => QuerySchedules();
        _type.SelectedIndexChanged += (_, _) =>
        {
            ShowTypeFields(SelectedData(_type) is int n ? n : 0);
            ClearRuleFields();
        };
        _shard.SelectedIndexChanged += (_, _) => OnShardChange();
        foreach (CertShard shard in Arch.Shards)
            AddComboItem(_shard, shard.Name, shard.Id);
        for (int nType = 1; nType <= 10; ++nType)
            AddComboItem(_type, $"{nType:D2} - {ScheduleRow.TypeName(nType)}", nType);
        _type.SelectedIndex = 0;
        EnableRuleFields(true, false, false, false, false, false, false, false);
        for (int n = 1; n < 8; ++n)
            AddComboItem(_dayOfWeek, ScheduleRow.DayOfWeekName(n), n);
        for (int n = 0; n <= 24; ++n)
            AddComboItem(_durationHour, $"{n:D2}", n);
        for (int n = 0; n <= 60; ++n)
        {
            AddComboItem(_durationMin, $"{n:D2}", n);
            AddComboItem(_durationSec, $"{n:D2}", n);
        }
        _durationDay.Text = "0";
        _durationHour.SelectedIndex = 0;
        _durationMin.SelectedIndex = 0;
        _durationSec.SelectedIndex = 0;

        // IDD_SCHEDULE_LOG (653 x 344)
        _logQuery = d.Button(log, "Query", 518, 14, 50, 13, (_, _) => OnLogQuery());
        _logShard = d.Combo(log, 37, 15, 203, 197);
        d.Label(log, "Shard :", 9, 15, 24, 8);
        _logBeginDate = d.Date(log, 246, 15, 55, 13);
        _logBeginTime = d.Date(log, 304, 15, 65, 13, bTime: true);
        _logEndDate = d.Date(log, 386, 15, 55, 13);
        _logEndTime = d.Date(log, 444, 15, 66, 13, bTime: true);
        d.Label(log, "~", 375, 17, 8, 8);
        _logList = PluginUtil.Anchor(d.List(log, 7, 47, 639, 290, ("Log Idx", 70), ("Server Type", 130), ("ServerBodyID", 100),
            ("Schedule Define Name", 300), ("Schedule Idx", 100), ("Occurrence Type", 120), ("Occurrence Time", 150)));
        d.Label(log, "Schedule Contetns Occure Log :", 10, 35, 110, 8);
        d.Button(log, "Copy To Clipboard", 571, 14, 68, 13, (_, _) =>
        {
            Lists.CopyAll(_logList);
            Warning("Data Copy is Successed !!");
        });
        foreach (CertShard shard in Arch.Shards)
            AddComboItem(_logShard, shard.Name, shard.Id);
    }

    // ---------------------------------------------------------------------------------------
    // Schedule Controler

    private ushort ManagerId(ComboBox shardCombo) =>
        SelectedData(shardCombo) is ushort wShard && Arch.FindShard(wShard) is CertShard shard ? shard.ManagerId : (ushort)0;

    private Msg Relay(ushort wManagerId, ushort wOpcode)
    {
        Msg msg = new(SmcNet.MsgRelayToBody);
        msg.WriteUInt16(wManagerId);
        msg.WriteUInt16(wOpcode);
        return msg;
    }

    // Enables the fields of a type; "Type Data" is emptied when enabled, else set to "1".
    private void EnableRuleFields(bool bEndDate, bool bMonth, bool bWeek, bool bDay, bool bDayOfWeek, bool bRepeatMin,
                                  bool bActiveMin, bool bTypeData)
    {
        _beginDate.Enabled = true;
        _endDate.Enabled = bEndDate;
        _month.Enabled = bMonth;
        _week.Enabled = bWeek;
        _day.Enabled = bDay;
        _dayOfWeek.Enabled = bDayOfWeek;
        _repeatMin.Enabled = bRepeatMin;
        _activeMin.Enabled = bActiveMin;
        _typeData.Enabled = bTypeData;
        _typeData.Text = bTypeData ? string.Empty : "1";
    }

    private void ShowTypeFields(int nType)
    {
        switch (nType)
        {
            case 1: _typeDataLabel.Text = "Day Term"; EnableRuleFields(true, false, false, false, false, false, false, false); break;
            case 2: _typeDataLabel.Text = "Day Term"; EnableRuleFields(true, false, false, true, false, false, false, true); break;
            case 3: _typeDataLabel.Text = "Week Term"; EnableRuleFields(true, false, false, false, true, false, false, false); break;
            case 4: _typeDataLabel.Text = "Week Term"; EnableRuleFields(true, false, true, false, true, false, false, true); break;
            case 5: _typeDataLabel.Text = "Month Term"; EnableRuleFields(true, false, true, false, true, false, false, false); break;
            case 6: _typeDataLabel.Text = "Month Term"; EnableRuleFields(true, false, false, true, false, false, false, false); break;
            case 7: _typeDataLabel.Text = "Month Term"; EnableRuleFields(true, true, true, false, true, false, false, true); break;
            case 8: _typeDataLabel.Text = "Month Term"; EnableRuleFields(true, true, false, true, false, false, false, true); break;
            case 9: _typeDataLabel.Text = "Day Term"; EnableRuleFields(true, false, false, false, false, true, true, false); break;
            case 10: _typeDataLabel.Text = "Day Term"; EnableRuleFields(false, false, false, false, false, false, false, false); break;
        }
    }

    private void ClearRuleFields()
    {
        foreach (Control control in new Control[] { _month, _week, _day, _dayOfWeek, _repeatMin, _activeMin, _desc, _param })
            control.Text = string.Empty;
    }

    private uint SelectedDefineIdx()
    {
        if (SelectedData(_shard) is not ushort wShard || Arch.FindShard(wShard) == null || _defineList.SelectedItems.Count == 0)
            return 0;
        return (uint)ServerConfig.Atol(_defineList.SelectedItems[0].SubItems[0].Text);
    }

    private uint SelectedScheduleIdx() =>
        _scheduleList.SelectedItems.Count == 0 ? 0 : (uint)ServerConfig.Atol(_scheduleList.SelectedItems[0].SubItems[0].Text);

    // 0x401A for the selected define; the schedule list stays disabled until the answer.
    private void QuerySchedules()
    {
        Msg msg = Relay(ManagerId(_shard), MsgScheduleDefine);
        msg.WriteUInt32(SelectedDefineIdx());
        Net.SendMsg(msg);
        _scheduleList.Enabled = false;
    }

    private void OnShardChange()
    {
        Net.SendMsg(Relay(ManagerId(_shard), MsgScheduleInit));
        _defineList.Items.Clear();
        _scheduleList.Items.Clear();
    }

    // A new schedule of the fields for the selected define (0x401B insert).
    private void OnAdd()
    {
        if (_defineList.SelectedItems.Count == 0)
        {
            MessageBox.Show("Please, Choose the Shard or Schedule Define !!", "error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        int nDays = ServerConfig.Atol(_durationDay.Text);
        int nHours = ServerConfig.Atol(_durationHour.Text);
        int nMinutes = ServerConfig.Atol(_durationMin.Text);
        int nSeconds = ServerConfig.Atol(_durationSec.Text);
        ScheduleRow row = new()
        {
            DefineIdx = SelectedDefineIdx(),
            Type = SelectedData(_type) is int nType ? nType : 0,
            Interval = ServerConfig.Atol(_typeData.Text),
            Begin = SqlTimestamp.FromDateTime(_beginDate.Value.Date),
            End = SqlTimestamp.FromDateTime(_endDate.Value.Date),
            Month = (byte)ServerConfig.Atol(_month.Text),
            Week = (byte)ServerConfig.Atol(_week.Text),
            Day = (byte)ServerConfig.Atol(_day.Text),
            DayOfWeek = ScheduleRow.DayOfWeekFromName(_dayOfWeek.Text),
            RepeatInterval = ServerConfig.Atol(_repeatMin.Text),
            RepeatLength = ServerConfig.Atol(_activeMin.Text),
            Hour = (byte)_startTime.Value.Hour,
            Minute = (byte)_startTime.Value.Minute,
            Second = (byte)_startTime.Value.Second,
            Duration = ((nDays * 24 + nHours) * 60 + nMinutes) * 60 + nSeconds,
            Name = _param.Text,
            Param = _desc.Text,
        };
        if (!row.Validate())
            return;
        Msg msg = Relay(ManagerId(_shard), MsgScheduleChange);
        msg.WriteByte(0);
        msg.WriteUInt32(SelectedDefineIdx());
        msg.WriteUInt32(0);
        msg.WriteBytes(row.ToBytes());
        Net.SendMsg(msg);
    }

    private void OnDelete()
    {
        if (MessageBox.Show("This Schedule Data will be delete, Are you sure?", "warnnig", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        Msg msg = Relay(ManagerId(_shard), MsgScheduleChange);
        msg.WriteByte(1);
        msg.WriteUInt32(SelectedDefineIdx());
        msg.WriteUInt32(SelectedScheduleIdx());
        msg.WriteBytes(new byte[ScheduleRow.Size]);
        Net.SendMsg(msg);
    }

    // {BYTE, DWORD time_t of the shard, (BYTE 1, DWORD index, char[0x7C] name, char[0x7D0]
    // description)..., BYTE 0}.
    private void OnScheduleInitAck(MassiveMsg msg)
    {
        _defineList.Items.Clear();
        msg.ReadByte();
        uint dwTime = msg.ReadUInt32();
        while (msg.ReadByte() != 0)
        {
            uint dwIdx = msg.ReadUInt32();
            string name = Ansi.GetFixedString(msg.ReadBytes(0x7C));
            string desc = Ansi.GetFixedString(msg.ReadBytes(0x7D0));
            Lists.AddRow(_defineList, null, (int)dwIdx, name, desc);
        }
        DateTime shardTime = DateTimeOffset.FromUnixTimeSeconds((int)dwTime).LocalDateTime;
        _currentDate.Value = shardTime;
        _currentTime.Value = shardTime;
    }

    private void OnScheduleDefineAck(MassiveMsg msg)
    {
        _scheduleList.Enabled = true;
        _scheduleList.Items.Clear();
        msg.ReadByte();
        _scheduleList.BeginUpdate();
        while (msg.ReadByte() != 0)
        {
            ScheduleRow row = ScheduleRow.Read(msg);
            Lists.AddRow(_scheduleList, row, (int)row.ScheduleIdx, row.Describe(), row.Name, row.Param);
        }
        _scheduleList.EndUpdate();
    }

    // A change was made: the schedules again.
    private void OnScheduleChangeAck(MassiveMsg msg)
    {
        msg.ReadByte();
        msg.ReadByte();
        msg.ReadUInt32();
        msg.ReadUInt32();
        msg.ReadBytes(ScheduleRow.Size);
        QuerySchedules();
    }

    // ---------------------------------------------------------------------------------------
    // Schedule Log

    // "%02d-%02d-%02d %02d:%02d:%02d".
    private static string FormatRangeTime(DateTime t) =>
        $"{t.Year:D2}-{t.Month:D2}-{t.Day:D2} {t.Hour:D2}:{t.Minute:D2}:{t.Second:D2}";

    private void OnLogQuery()
    {
        ushort wManagerId = ManagerId(_logShard);
        if (wManagerId == 0)
        {
            Fatal("^2Shard is not clicked !!");
            return;
        }
        ServerBody? body = Arch.FindServerBody(wManagerId);
        if (body == null)
        {
            Log(SmcLog.Fatal | 1, "Not found Shard");
            return;
        }
        if (body.State < 4)
        {
            Fatal("^2Shard do not ready, Wait for some minutes and Retry !! ");
            return;
        }
        Msg msg = Relay(wManagerId, MsgScheduleLog);
        msg.WriteString(FormatRangeTime(_logBeginDate.Value.Date + _logBeginTime.Value.TimeOfDay));
        msg.WriteString(FormatRangeTime(_logEndDate.Value.Date + _logEndTime.Value.TimeOfDay));
        Net.SendMsg(msg);
        _logQuery.Enabled = false;
    }

    private void OnScheduleLogAck(MassiveMsg msg)
    {
        byte byResult = msg.ReadByte();
        byte byMore = msg.ReadByte();
        if (byResult != 1)
        {
            Fatal("^2Result is Failed !! ");
            _logQuery.Enabled = true;
            return;
        }
        _logList.BeginUpdate();
        _logList.Items.Clear();
        while (byMore != 0)
        {
            uint dwLogIdx = msg.ReadUInt32();
            string serverType = PluginUtil.ReadString(msg);
            uint dwBodyId = msg.ReadUInt32();
            string defineName = PluginUtil.ReadString(msg);
            uint dwScheduleIdx = msg.ReadUInt32();
            string occurrenceType = PluginUtil.ReadString(msg);
            SqlTimestamp time = SqlTimestamp.Read(msg);
            Lists.AddRow(_logList, null, (int)dwLogIdx, serverType, (int)dwBodyId, defineName, (int)dwScheduleIdx, occurrenceType, time);
            byMore = msg.ReadByte();
        }
        _logList.EndUpdate();
        _logQuery.Enabled = true;
    }
}
