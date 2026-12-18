using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// The "CAS" plugin (Customer Assistance Service): the GM calls the users raise in the game.
// Its pages: "CAS Process" (the waiting list, taking charge of an item and processing it),
// "Direct GM Call", "Search Previous", "GMCall Search" and, with "CAS_Statistics",
// "Statistics". A GM call opens a chat dialog per session; its log is saved when it ends.
public sealed class CAS : PluginPage
{
    public const ushort MsgQueryWaitListReq = 0x7413;
    public const ushort MsgQueryWaitListAck = 0xB413;
    public const ushort MsgUpdateItemReq = 0x3414;        // massive
    public const ushort MsgUpdateItemNotify = 0x3415;     // massive
    public const ushort MsgGMCallReq = 0x7416;
    public const ushort MsgGMCallAck = 0xB416;
    public const ushort MsgGMCallNotify = 0x3417;
    public const ushort MsgSaveChatLogReq = 0x7418;       // massive
    public const ushort MsgSaveChatLogAck = 0xB418;       // massive
    public const ushort MsgSearchReq = 0x7419;
    public const ushort MsgSearchAck = 0xB419;            // massive
    public const ushort MsgStatisticsReq = 0x741A;
    public const ushort MsgStatisticsAck = 0xB41A;        // massive
    public const ushort MsgGMCallSearchReq = 0x741B;
    public const ushort MsgGMCallSearchAck = 0xB41B;      // massive
    // Of the shard manager, through 0x7203; the console passes on their massive answers.
    public const ushort MsgCharOnlineStatusReq = 0x4009;
    public const ushort MsgCharOnlineStatusAck = 0x8009;
    public const ushort MsgOnlineCharJIDReq = 0x400A;
    public const ushort MsgOnlineCharJIDAck = 0x800A;

    public const byte JidForProcess = 1;
    public const byte JidForDirectCall = 2;

    private readonly CasProcessPage _process;
    private readonly CasDirectGMCallPage _directGMCall;
    private readonly CasSearchPage _search;
    private readonly CasGMCallSearchPage _gmCallSearch;
    private readonly CasStatisticsPage? _statistics;
    private readonly GMCallManager _gmCalls;

    public override string Name => "CAS";

    public CAS(SmcContext context) : base(context)
    {
        AutoScroll = false;
        _gmCalls = new GMCallManager(this);
        _process = new CasProcessPage(this);
        _directGMCall = new CasDirectGMCallPage(this);
        _search = new CasSearchPage(this);
        _gmCallSearch = new CasGMCallSearchPage(this);
        TabControl tabs = new() { Dock = DockStyle.Fill };
        AddTab(tabs, "CAS Process", _process);
        AddTab(tabs, "Direct GM Call", _directGMCall);
        AddTab(tabs, "Search Previous", _search);
        AddTab(tabs, "GMCall Search", _gmCallSearch);
        if (Arch.HasPermission("CAS_Statistics"))
        {
            _statistics = new CasStatisticsPage(this);
            AddTab(tabs, "Statistics", _statistics);
        }
        Controls.Add(tabs);

        RegisterMassiveHandler(MsgQueryWaitListAck, _process.OnQueryWaitListAck);
        RegisterMassiveHandler(MsgUpdateItemNotify, _process.OnUpdateItemNotify);
        RegisterHandler(MsgGMCallAck, _gmCalls.OnGMCallAck);
        RegisterHandler(MsgGMCallNotify, _gmCalls.OnGMCallNotify);
        RegisterMassiveHandler(MsgSaveChatLogAck, _gmCalls.OnSaveChatLogAck);
        RegisterMassiveHandler(MsgSearchAck, _search.OnSearchAck);
        RegisterMassiveHandler(MsgStatisticsAck, massive => _statistics?.OnStatisticsAck(massive));
        RegisterMassiveHandler(MsgGMCallSearchAck, _gmCallSearch.OnSearchAck);
        RegisterMassiveHandler(MsgCharOnlineStatusAck, _process.OnCharOnlineStatusAck);
        RegisterMassiveHandler(MsgOnlineCharJIDAck, massive =>
        {
            byte byFor = massive.ReadByte();
            if (byFor == JidForProcess)
                _process.OnOnlineCharJIDAck(massive);
            else if (byFor == JidForDirectCall)
                _directGMCall.OnOnlineCharJIDAck(massive);
        });
        // The relayed messages (0xB203) are skipped.
        RegisterHandler(0xB203, msg => msg.SkipRemaining());
    }

    private static void AddTab(TabControl tabs, string text, Control page)
    {
        TabPage tab = new(text) { AutoScroll = true };
        page.Dock = DockStyle.Fill;
        tab.Controls.Add(page);
        tabs.TabPages.Add(tab);
    }

    internal SmcArchitecture Architecture => Arch;
    internal SmcNet Network => Net;
    internal SmcSetting Settings => Setting;
    internal GMCallManager GMCalls => _gmCalls;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _process.ClearItems();
            _search.ClearItems();
            _gmCallSearch.ClearRows();
            _gmCalls.Clear();
        }
        base.Dispose(disposing);
    }
}

// The state of a CAS item.
public enum CasStatus : byte
{
    Issued = 0,
    Processing = 1,
    Completed = 2,
    Unable = 3,
}

// A CAS item of the lists (CAS_ITEM; the texts are cut to the original's fields).
public sealed class CasItem
{
    public const int CharNameLen = 64;
    public const int AccountLen = 40;
    public const int StatementLen = 512;
    public const int GMNameLen = 20;
    public const int MemoLen = 128;
    public const int AnswerLen = 1024;
    public const int ChatLogLen = 4000;

    public uint Serial;
    public byte Category;
    public SqlTimestamp TimeIssued;
    public ushort ShardId;
    public uint Dw23;               // read, never used
    public string Reporter = string.Empty;
    public string Target = string.Empty;
    public string Account = string.Empty;
    public string Statement = string.Empty;
    public byte Status;
    public SqlTimestamp TimeCharge;
    public string GM = string.Empty;
    public string Memo = string.Empty;
    public string Answer = string.Empty;
    public byte UserDeleted;
    public string ChatLog = string.Empty;

    // The item's fields of a massive message.
    public static CasItem Read(MassiveMsg msg)
    {
        CasItem item = new()
        {
            Serial = msg.ReadUInt32(),
            Category = msg.ReadByte(),
            TimeIssued = SqlTimestamp.Read(msg),
            ShardId = msg.ReadUInt16(),
            Dw23 = msg.ReadUInt32(),
        };
        item.Reporter = CasUtil.Fit(PluginUtil.ReadString(msg), CharNameLen);
        item.Target = CasUtil.Fit(PluginUtil.ReadString(msg), CharNameLen);
        item.Account = CasUtil.Fit(PluginUtil.ReadString(msg), AccountLen);
        item.Statement = CasUtil.Fit(PluginUtil.ReadString(msg), StatementLen);
        item.Status = msg.ReadByte();
        item.TimeCharge = SqlTimestamp.Read(msg);
        item.GM = CasUtil.Fit(PluginUtil.ReadString(msg), GMNameLen);
        item.Memo = CasUtil.Fit(PluginUtil.ReadString(msg), MemoLen);
        item.Answer = CasUtil.Fit(PluginUtil.ReadString(msg), AnswerLen);
        item.UserDeleted = msg.ReadByte();
        item.ChatLog = CasUtil.Fit(PluginUtil.ReadString(msg), ChatLogLen);
        return item;
    }

    // The delay: issued, from its issue to now; in process, from the charge to now; completed
    // or unable, from its issue to the charge; another state, "-".
    public string FormatDelay() => (CasStatus)Status switch
    {
        CasStatus.Issued => CasUtil.FormatDelay(TimeIssued, SqlTimestamp.FromDateTime(DateTime.Now)),
        CasStatus.Processing => CasUtil.FormatDelay(TimeCharge, SqlTimestamp.FromDateTime(DateTime.Now)),
        CasStatus.Completed or CasStatus.Unable => CasUtil.FormatDelay(TimeIssued, TimeCharge),
        _ => "-",
    };
}

// What the pages share (CASUtil).
public static class CasUtil
{
    private static readonly Color s_cellSelected = Color.FromArgb(0xFF, 0xFF, 0xC8);

    public static string CategoryName(byte byCategory) => byCategory switch
    {
        0 => "UnableToMove",
        1 => "Bad-Mannered",
        2 => "Advertising",
        3 => "Account-Related",
        4 => "Bug",
        5 => "Bot/Hack Program",
        6 => "Others",
        _ => "Unknown",
    };

    public static string StatusName(byte byStatus) => (CasStatus)byStatus switch
    {
        CasStatus.Issued => "^2Issued^0",
        CasStatus.Processing => "^1Processing^0",
        CasStatus.Completed => "^4Completed^0",
        CasStatus.Unable => "^8UnableToProcess^0",
        _ => "Unknown",
    };

    public static string ShardName(SmcArchitecture arch, ushort wShardId) => arch.FindShard(wShardId)?.Name ?? "Unknown";

    public static ushort ShardManagerId(SmcArchitecture arch, ushort wShardId) => arch.FindShard(wShardId)?.ManagerId ?? 0;

    // The text cut to a field of nLen bytes (terminator included).
    public static string Fit(string text, int nLen)
    {
        if (Ansi.Encoding.GetByteCount(text) < nLen)
            return text;
        byte[] bytes = Ansi.Encoding.GetBytes(text);
        return Ansi.Encoding.GetString(bytes, 0, nLen - 1);
    }

    // The minutes from begin to end (0 when negative), "%d", "^1%d^0" from 60 and "^2%d^0" from 120.
    public static string FormatDelay(SqlTimestamp begin, SqlTimestamp end)
    {
        int nMinutes = (int)Math.Max(0, (end.ToDateTime() - begin.ToDateTime()).TotalMinutes);
        return FormatMinutes(nMinutes);
    }

    public static string FormatMinutes(int nMinutes) =>
        nMinutes < 60 ? $"{nMinutes}" : nMinutes < 120 ? $"^1{nMinutes}^0" : $"^2{nMinutes}^0";

    // The decimal number of the text. Not numeric: false and the log line "%s - Not Numeric!";
    // "0" gives 0 and true; any other text atol and whether it is not 0.
    public static bool StringToNumber(string text, out uint dwValue)
    {
        dwValue = 0;
        if (text.Any(c => c is < '0' or > '9'))
        {
            SmcLog.Write(SmcLog.Warning, $"{text} - Not Numeric!");
            return false;
        }
        if (text == "0")
            return true;
        dwValue = unchecked((uint)ServerConfig.Atol(text));
        return dwValue != 0;
    }

    public static void SetPickers(DateTimePicker date, DateTimePicker time, DateTime value)
    {
        date.Value = value.Date;
        time.Value = value;
    }

    public static DateTime GetPickers(DateTimePicker date, DateTimePicker time) => date.Value.Date + time.Value.TimeOfDay;

    // The lists' drawing: every cell white (light yellow when selected), its text drawn with the
    // colour codes; but the cells of the columns other than 1 start in the colour of the high
    // byte of the row's data (the serial).
    public static void SetupList(ListView list)
    {
        list.OwnerDraw = true;
        list.DrawColumnHeader += (_, e) => e.DrawDefault = true;
        list.DrawItem += (_, _) => { };
        list.DrawSubItem += (_, e) =>
        {
            using (SolidBrush brush = new(e.Item!.Selected ? s_cellSelected : Color.White))
                e.Graphics.FillRectangle(brush, e.Bounds);
            string text = e.SubItem?.Text ?? string.Empty;
            int nColor = e.ColumnIndex == 1 ? 0 : (int)(((e.Item.Tag as uint?) ?? 0) >> 24) % 10;
            ColorText.Draw(e.Graphics, list.Font, text, new Point(e.Bounds.Left + 5, e.Bounds.Top + 1), nColor);
        };
    }

    // ListView_CopyAllToClipboard with the log lines of the pages.
    public static void CopyToClipboard(ListView list)
    {
        if (list.Columns.Count != 0 && list.Items.Count != 0)
        {
            Lists.CopyAll(list);
            SmcLog.Write(SmcLog.Notify, "result data copyed to clipboard");
        }
        else
        {
            SmcLog.Write(SmcLog.Warning, "there is no data at result");
        }
    }

    public static void AddShards(SmcArchitecture arch, ComboBox combo)
    {
        foreach (CertShard shard in arch.Shards)
            combo.Items.Add(new PluginPage.ComboItem(shard.Name, shard.Id));
    }

    public static T? Selected<T>(ComboBox combo) where T : struct =>
        (combo.SelectedItem as PluginPage.ComboItem)?.Data is T value ? value : null;
}

// The page "CAS Process" (dialog 101).
public sealed class CasProcessPage : System.Windows.Forms.UserControl
{
    private const int ActionCompleted = 0;
    private const int ActionUnable = 1;
    private const int ActionWaitList = 2;

    private readonly CAS _cas;
    private readonly SortedDictionary<uint, CasItem> _items = [];
    private readonly ListView _list;
    private readonly ComboBox _category;
    private readonly ComboBox _action;
    private readonly Button _updateCategory;
    private readonly Button _talkReporter;
    private readonly Button _talkTarget;
    private readonly Button _confirm;
    private readonly Button _refreshStatus;
    private readonly TextBox _serial;
    private readonly TextBox _shard;
    private readonly TextBox _reporter;
    private readonly TextBox _reporterStatus;
    private readonly TextBox _target;
    private readonly TextBox _targetStatus;
    private readonly TextBox _statement;
    private readonly TextBox _conversation;
    private readonly TextBox _memo;
    private readonly TextBox _answer;
    private readonly Label _remained;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60000 };
    private uint _dwSerial;         // the item in "Process"
    private bool _bListed;          // the waiting list has arrived: notifications apply

    public CasProcessPage(CAS cas)
    {
        _cas = cas;
        Font = Dlu.DefaultFont;
        Dlu d = Dlu.Default;
        d.Button(this, "Refresh Wait List", 338, 17, 71, 13, (_, _) => OnRefreshWaitList());
        _category = d.Combo(this, 51, 53, 100, 59);
        _updateCategory = d.Button(this, "Update Category", 155, 52, 68, 13, (_, _) => OnUpdateCategory());
        _talkReporter = d.Button(this, "Talk", 240, 68, 34, 12, (_, _) => TalkTo(false));
        _talkTarget = d.Button(this, "Talk", 240, 83, 34, 12, (_, _) => TalkTo(true));
        _action = d.Combo(this, 189, 33, 84, 65);
        _confirm = d.Button(this, "Confirm", 277, 33, 38, 13, (_, _) => OnConfirm());
        _memo = d.Edit(this, 19, 253, 296, 39, bMultiline: true);
        _answer = d.Edit(this, 20, 314, 294, 61, bMultiline: true);
        d.Label(this, "Serial", 17, 25, 32, 9).TextAlign = ContentAlignment.TopRight;
        _serial = d.Edit(this, 51, 23, 100, 12, bReadOnly: true);
        d.Label(this, "Catagory", 17, 55, 32, 9).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Shard", 17, 40, 32, 9).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Reporter", 17, 69, 32, 9).TextAlign = ContentAlignment.TopRight;
        _shard = d.Edit(this, 51, 38, 100, 12, bReadOnly: true);
        _reporter = d.Edit(this, 52, 68, 100, 12, bReadOnly: true);
        _reporterStatus = d.Edit(this, 187, 68, 49, 12, bReadOnly: true);
        _statement = d.Edit(this, 19, 114, 296, 43, bReadOnly: true, bMultiline: true);
        _conversation = d.Edit(this, 19, 173, 296, 65, bReadOnly: true, bMultiline: true);
        d.Label(this, "Statement Content", 19, 103, 60, 9);
        d.Label(this, "Conversation Log", 19, 162, 60, 9);
        d.Label(this, "Target", 17, 84, 32, 9).TextAlign = ContentAlignment.TopRight;
        _target = d.Edit(this, 52, 83, 100, 12, bReadOnly: true);
        _targetStatus = d.Edit(this, 187, 83, 49, 12, bReadOnly: true);
        _list = d.List(this, 338, 32, 419, 350, ("Serial", 60), ("Category", 100), ("Shard", 80), ("ReportChar", 90),
                       ("IssuedTime", 120), ("Delayed(Min)", 90), ("GM", 80));
        CasUtil.SetupList(_list);
        _list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                OnListRClick();
        };
        d.Label(this, "Remained Count", 633, 18, 54, 8).TextAlign = ContentAlignment.TopRight;
        _remained = d.Label(this, string.Empty, 689, 17, 67, 11);
        _remained.BorderStyle = BorderStyle.Fixed3D;
        _remained.TextAlign = ContentAlignment.MiddleCenter;
        d.Label(this, "Memo", 21, 243, 32, 8);
        d.Label(this, "Action", 189, 23, 57, 8);
        d.Label(this, "Status", 156, 68, 28, 12).TextAlign = ContentAlignment.MiddleRight;
        d.Label(this, "Status", 156, 83, 28, 9).TextAlign = ContentAlignment.MiddleRight;
        _refreshStatus = d.Button(this, "Refresh Status!", 283, 68, 31, 27, (_, _) => OnRefreshStatus());
        d.Group(this, "Answer", 13, 303, 307, 80);
        d.Group(this, string.Empty, 13, 13, 307, 285);
        d.Group(this, "Process", 7, 7, 319, 383);
        d.Group(this, "Waiting List", 331, 7, 432, 383);

        for (byte byCategory = 0; byCategory <= 6; ++byCategory)
            _category.Items.Add(new PluginPage.ComboItem(CasUtil.CategoryName(byCategory), byCategory));
        _action.Items.Add(new PluginPage.ComboItem("Set Completed", ActionCompleted));
        if (cas.Architecture.HasPermission("CAS_SetItemUnable"))
            _action.Items.Add(new PluginPage.ComboItem("Set UnableToProcess", ActionUnable));
        _action.Items.Add(new PluginPage.ComboItem("Move To Wait List", ActionWaitList));
        // Off in the template until an item is processed.
        foreach (Control control in new Control[] { _category, _updateCategory, _talkReporter, _talkTarget, _action, _confirm,
                                                    _memo, _answer, _refreshStatus })
            control.Enabled = false;
        _timer.Tick += (_, _) => OnTimer();
        _timer.Start();
    }

    private SmcArchitecture Arch => _cas.Architecture;
    private SmcNet Net => _cas.Network;

    public void ClearItems()
    {
        _items.Clear();
        _list.Items.Clear();
    }

    // "Process" empty and off.
    private void ClearForm()
    {
        _action.SelectedIndex = -1;
        _category.SelectedIndex = -1;
        foreach (TextBox box in new[] { _serial, _shard, _memo, _answer, _reporter, _reporterStatus, _target, _targetStatus,
                                        _statement, _conversation })
            box.Text = string.Empty;
        _memo.Enabled = false;
        _answer.Enabled = false;
        _talkReporter.Enabled = false;
        _talkTarget.Enabled = false;
        _refreshStatus.Enabled = false;
    }

    private void EnableForm()
    {
        foreach (Control control in new Control[] { _category, _memo, _action, _updateCategory, _talkReporter, _talkTarget,
                                                    _answer, _confirm, _refreshStatus })
            control.Enabled = true;
    }

    private void UpdateCount() => _remained.Text = _items.Count.ToString();

    private void SetRow(ListViewItem row, CasItem item)
    {
        Lists.SetText(row, 0, item.Serial.ToString());
        Lists.SetText(row, 1, CasUtil.CategoryName(item.Category));
        Lists.SetText(row, 2, CasUtil.ShardName(Arch, item.ShardId));
        Lists.SetText(row, 3, item.Reporter);
        Lists.SetText(row, 4, item.TimeIssued.ToString());
        Lists.SetText(row, 5, CasUtil.FormatDelay(item.TimeIssued, SqlTimestamp.FromDateTime(DateTime.Now)));
        Lists.SetText(row, 6, item.GM);
    }

    private void AddRow(CasItem item)
    {
        ListViewItem row = new(string.Empty) { Tag = item.Serial };
        SetRow(row, item);
        _list.Items.Add(row);
    }

    private ListViewItem? FindRow(uint dwSerial) =>
        _list.Items.Cast<ListViewItem>().FirstOrDefault(r => r.Tag is uint serial && serial == dwSerial);

    private void UpdateRow(CasItem item)
    {
        ListViewItem? row = FindRow(item.Serial);
        if (row != null)
            SetRow(row, item);
    }

    private void DeleteRow(CasItem item) => FindRow(item.Serial)?.Remove();

    // Every row's delay one minute more.
    private void OnTimer()
    {
        foreach (ListViewItem row in _list.Items)
        {
            if (row.SubItems.Count <= 5)
                continue;
            if (CasUtil.StringToNumber(ColorText.Strip(row.SubItems[5].Text), out uint dwMinutes))
                row.SubItems[5].Text = CasUtil.FormatMinutes((int)dwMinutes + 1);
        }
        _list.Invalidate();
    }

    private uint FormSerial()
    {
        CasUtil.StringToNumber(_serial.Text, out uint dwSerial);
        return dwSerial;
    }

    private void OnRefreshStatus()
    {
        uint dwSerial = FormSerial();
        if (!_items.TryGetValue(dwSerial, out CasItem? item))
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot Find CAS Data [ErrCode : ORS {dwSerial}]");
            return;
        }
        QueryOnlineStatus(item.ShardId);
    }

    // 0x7413 {BYTE 0}.
    private void OnRefreshWaitList()
    {
        ClearItems();
        ClearForm();
        Msg msg = new(CAS.MsgQueryWaitListReq);
        msg.WriteByte(0);
        Net.SendMsg(msg);
    }

    // 0x3414 {BYTE 1, DWORD serial, BYTE category}.
    private void OnUpdateCategory()
    {
        uint dwSerial = FormSerial();
        byte byCategory = CasUtil.Selected<byte>(_category) ?? 0xFF;
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = CAS.MsgUpdateItemReq };
        msg.WriteByte(1);
        msg.WriteUInt32(dwSerial);
        msg.WriteByte(byCategory);
        Net.SendMassive(msg);
    }

    // 0x7203 {WORD the shard's manager, WORD 0x400A, BYTE 1, string character}.
    private void TalkTo(bool bTarget)
    {
        if (!_items.TryGetValue(_dwSerial, out CasItem? item))
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot Find CAS Data [ErrCode : {(bTarget ? "OTT" : "OTR")} {_dwSerial}]");
            return;
        }
        Msg msg = new(CAS.MsgOnlineCharJIDReq);
        msg.WriteByte(CAS.JidForProcess);
        msg.WriteString(bTarget ? item.Target : item.Reporter);
        Net.SendMsgToBody(CasUtil.ShardManagerId(Arch, item.ShardId), msg);
    }

    // 0x3414 {5, serial, GM, memo, answer}, {4, serial, GM, memo} or {3, serial, GM, memo}.
    private void OnConfirm()
    {
        uint dwSerial = FormSerial();
        if (!_items.TryGetValue(dwSerial, out CasItem? item))
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot Find CAS Data [ErrCode : OC {dwSerial}]");
            return;
        }
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = CAS.MsgUpdateItemReq };
        switch (CasUtil.Selected<int>(_action))
        {
            case ActionCompleted:
                if (_answer.Text.Length == 0)
                {
                    SmcLog.Write(SmcLog.Warning, "You must fill answer to complete item!");
                    return;
                }
                msg.WriteByte(5);
                msg.WriteUInt32(dwSerial);
                msg.WriteString(item.GM);
                msg.WriteString(_memo.Text);
                msg.WriteString(_answer.Text);
                break;
            case ActionUnable:
                msg.WriteByte(4);
                msg.WriteUInt32(dwSerial);
                msg.WriteString(item.GM);
                msg.WriteString(_memo.Text);
                break;
            case ActionWaitList:
                msg.WriteByte(3);
                msg.WriteUInt32(dwSerial);
                msg.WriteString(item.GM);
                msg.WriteString(_memo.Text);
                break;
            default:
                SmcLog.Write(SmcLog.Warning, "Invalid Action!");
                return;
        }
        Net.SendMassive(msg);
        _action.Enabled = false;
        _confirm.Enabled = false;
        _category.Enabled = false;
        _updateCategory.Enabled = false;
        _refreshStatus.Enabled = false;
    }

    // 0x3414 {2, serial}.
    private void TakeCharge(uint dwSerial)
    {
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = CAS.MsgUpdateItemReq };
        msg.WriteByte(2);
        msg.WriteUInt32(dwSerial);
        Net.SendMassive(msg);
    }

    // 0x7203 {WORD the shard's manager, WORD 0x4009, string character} for the reporter and,
    // if any, the target.
    private void QueryOnlineStatus(ushort wShardId)
    {
        CertShard? shard = Arch.FindShard(wShardId);
        if (shard == null)
        {
            SmcLog.Write(SmcLog.Warning, $"cannot find shard information: {wShardId}");
            return;
        }
        Msg msg = new(CAS.MsgCharOnlineStatusReq);
        msg.WriteString(_reporter.Text);
        Net.SendMsgToBody(shard.ManagerId, msg);
        if (_target.Text.Length != 0)
        {
            msg = new Msg(CAS.MsgCharOnlineStatusReq);
            msg.WriteString(_target.Text);
            Net.SendMsgToBody(shard.ManagerId, msg);
        }
    }

    // The item in "Process".
    private void ShowItem(uint dwSerial)
    {
        _dwSerial = dwSerial;
        ClearForm();
        if (!_items.TryGetValue(dwSerial, out CasItem? item))
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot Find CAS Data [ErrCode : OPI {dwSerial}]");
            return;
        }
        _serial.Text = item.Serial.ToString();
        _shard.Text = CasUtil.ShardName(Arch, item.ShardId);
        string category = CasUtil.CategoryName(item.Category);
        _category.SelectedIndex = _category.Items.Cast<object>().ToList().FindIndex(i => i.ToString() == category);
        _memo.Text = item.Memo;
        _action.SelectedIndex = -1;
        _reporter.Text = item.Reporter;
        _reporterStatus.Text = "UNKNOWN";
        _target.Text = item.Target;
        _targetStatus.Text = "UNKNOWN";
        _statement.Text = item.Statement;
        _conversation.Text = item.ChatLog;
        EnableForm();
        _talkReporter.Enabled = false;
        _talkTarget.Enabled = false;
        QueryOnlineStatus(item.ShardId);
    }

    // The popup menu of the list: "Take Charge Of This Item" for an issued item, "Process This
    // Item" for one the logged-in GM has in charge.
    private void OnListRClick()
    {
        if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not uint dwSerial)
            return;
        if (!_items.TryGetValue(dwSerial, out CasItem? item))
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot Find CAS Data [ErrCode : ORC {dwSerial}]");
            return;
        }
        ContextMenuStrip menu = new();
        if (item.Status != 0)
        {
            if (!string.Equals(_cas.Settings.UserId, item.GM, StringComparison.Ordinal))
                return;
            menu.Items.Add("Process This Item", null, (_, _) => ShowItem(dwSerial));
        }
        else
        {
            menu.Items.Add("Take Charge Of This Item", null, (_, _) => TakeCharge(dwSerial));
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(Cursor.Position);
    }

    // 0x800A {1, string character, DWORD JID or -1}: the GM call for the item.
    public void OnOnlineCharJIDAck(MassiveMsg msg)
    {
        string charName = PluginUtil.ReadString(msg);
        uint dwJID = msg.ReadUInt32();
        if (dwJID == uint.MaxValue)
        {
            SmcLog.Write(SmcLog.Warning, $"Character [{charName}] is not exists or offline.");
            return;
        }
        if (!_items.TryGetValue(_dwSerial, out CasItem? item))
        {
            SmcLog.Write(SmcLog.Fatal, $"Cannot Find CAS Data [ErrCode : OCJA {_dwSerial}]");
            return;
        }
        if (charName != item.Reporter && charName != item.Target)
        {
            SmcLog.Write(SmcLog.Warning, "Character name is not match for current CAS item");
            return;
        }
        _cas.GMCalls.Invite(charName, item.ShardId, item.Serial, dwJID);
    }

    // 0x8009 {string character, BYTE online}.
    public void OnCharOnlineStatusAck(MassiveMsg msg)
    {
        string charName = PluginUtil.ReadString(msg);
        bool bOnline = msg.ReadByte() == 1;
        if (charName == _reporter.Text)
        {
            _reporterStatus.Text = bOnline ? "Online" : "Offline";
            _talkReporter.Enabled = bOnline;
        }
        else if (charName == _target.Text)
        {
            _targetStatus.Text = bOnline ? "Online" : "Offline";
            _talkTarget.Enabled = bOnline;
        }
    }

    // 0xB413 {(BYTE 1, the item)..., BYTE 0}: the waiting list.
    public void OnQueryWaitListAck(MassiveMsg msg)
    {
        _bListed = true;
        uint dwCount = 0;
        _list.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                CasItem item = CasItem.Read(msg);
                AddRow(item);
                _items.TryAdd(item.Serial, item);
                ++dwCount;
            }
        }
        finally
        {
            _list.EndUpdate();
        }
        UpdateCount();
        SmcLog.Write(SmcLog.Notify, $"{dwCount} Cas Items were listed");
    }

    // 0x3415 {BYTE update, BYTE result}, then for a success the update's fields. Only after
    // the waiting list has arrived.
    public void OnUpdateItemNotify(MassiveMsg msg)
    {
        byte byUpdate = msg.ReadByte();
        byte byResult = msg.ReadByte();
        if (byResult == 2)
        {
            SmcLog.Write(SmcLog.Warning, byUpdate switch
            {
                0 => "Failed To Update [Add Item]",
                1 => "Failed To Update [Category]",
                2 => "Failed To Update [Take Charge]",
                3 => "Failed To Update [Drop Charge]",
                4 => "Failed To Update [Unable]",
                5 => "Failed To Update [Processed]",
                _ => "Failed!, Unknown Update Code!",
            });
            return;
        }
        if (!_bListed)
        {
            UpdateCount();
            return;
        }
        switch (byUpdate)
        {
            case 0:
            {
                CasItem item = CasItem.Read(msg);
                AddRow(item);
                _items.TryAdd(item.Serial, item);
                SmcLog.Write(SmcLog.Notify, $"A new CasItem[{item.Serial}] issued!");
                break;
            }
            case 1:
            {
                uint dwSerial = msg.ReadUInt32();
                byte byCategory = msg.ReadByte();
                if (!_items.TryGetValue(dwSerial, out CasItem? item))
                {
                    SmcLog.Write(SmcLog.Fatal, $"Cannot find CAS DATA (1, {dwSerial}, {byCategory})");
                    break;
                }
                item.Category = byCategory;
                UpdateRow(item);
                SmcLog.Write(SmcLog.Notify, $"Category of CasItem[{dwSerial}] was changed!");
                break;
            }
            case 2:
            {
                uint dwSerial = msg.ReadUInt32();
                string gm = PluginUtil.ReadString(msg);
                string second = PluginUtil.ReadString(msg);
                if (!_items.TryGetValue(dwSerial, out CasItem? item))
                {
                    SmcLog.Write(SmcLog.Fatal, $"Cannot find CAS DATA (2, {dwSerial}, {gm}, {second})");
                    break;
                }
                item.GM = CasUtil.Fit(gm, CasItem.GMNameLen);
                item.Status = (byte)CasStatus.Processing;
                item.TimeCharge = SqlTimestamp.FromDateTime(DateTime.Now);
                UpdateRow(item);
                SmcLog.Write(SmcLog.Notify, $"GM[{gm}] took charge of CasItem[{dwSerial}]!");
                break;
            }
            case 3:
            {
                uint dwSerial = msg.ReadUInt32();
                string gm = PluginUtil.ReadString(msg);
                string memo = PluginUtil.ReadString(msg);
                if (!_items.TryGetValue(dwSerial, out CasItem? item))
                {
                    SmcLog.Write(SmcLog.Fatal, $"Cannot find CAS DATA (3, {dwSerial}, {gm}, {memo})");
                    break;
                }
                item.Status = (byte)CasStatus.Issued;
                // The GM name is compared before it is cleared (the original compares the
                // cleared name, so the form of the GM who dropped the item is never cleared).
                bool bOwnItem = string.Equals(_cas.Settings.UserId, item.GM, StringComparison.Ordinal);
                item.Memo = CasUtil.Fit(memo, CasItem.MemoLen);
                item.GM = string.Empty;
                item.TimeCharge = default;
                UpdateRow(item);
                if (bOwnItem)
                    ClearForm();
                SmcLog.Write(SmcLog.Notify, $"GM[{gm}] dropped charge of CasItem[{dwSerial}]!");
                break;
            }
            case 4:
            {
                uint dwSerial = msg.ReadUInt32();
                string gm = PluginUtil.ReadString(msg);
                string second = PluginUtil.ReadString(msg);
                if (!_items.TryGetValue(dwSerial, out CasItem? item))
                {
                    SmcLog.Write(SmcLog.Fatal, $"Cannot find CAS DATA (4, {dwSerial}, {gm}, {second})");
                    break;
                }
                if (string.Equals(_cas.Settings.UserId, item.GM, StringComparison.Ordinal))
                    ClearForm();
                DeleteRow(item);
                _items.Remove(dwSerial);
                SmcLog.Write(SmcLog.Notify, $"CasItem[{dwSerial}] was set to unable by GM[{gm}]");
                break;
            }
            case 5:
            {
                uint dwSerial = msg.ReadUInt32();
                if (!_items.TryGetValue(dwSerial, out CasItem? item))
                {
                    SmcLog.Write(SmcLog.Fatal, $"Cannot find CAS DATA (5, {dwSerial})");
                    break;
                }
                if (string.Equals(_cas.Settings.UserId, item.GM, StringComparison.Ordinal))
                    ClearForm();
                DeleteRow(item);
                _items.Remove(dwSerial);
                SmcLog.Write(SmcLog.Notify, $"CasItem[{dwSerial}] was processed!");
                break;
            }
        }
        UpdateCount();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _timer.Dispose();
        base.Dispose(disposing);
    }
}

// The page "Direct GM Call" (dialog 109): a GM call to any online character of a shard.
public sealed class CasDirectGMCallPage : System.Windows.Forms.UserControl
{
    private readonly CAS _cas;
    private readonly ComboBox _shard;
    private readonly TextBox _charName;
    // 0x800A echoes the exact name but no shard: one pending lookup per name.
    private readonly Dictionary<string, ushort> _pending = new(StringComparer.Ordinal);

    public CasDirectGMCallPage(CAS cas)
    {
        _cas = cas;
        Font = Dlu.DefaultFont;
        Dlu d = Dlu.Default;
        _shard = d.Combo(this, 61, 19, 106, 93);
        _charName = d.Edit(this, 61, 35, 106, 14);
        d.Button(this, "Create GM Call", 172, 35, 54, 14, (_, _) => OnCreateGMCall());
        d.Label(this, "CharName", 21, 37, 36, 8);
        d.Label(this, "Shard", 17, 23, 36, 8).TextAlign = ContentAlignment.TopRight;
        d.Group(this, "Create Direct GM Call", 7, 7, 225, 50);
        CasUtil.AddShards(cas.Architecture, _shard);
        if (_shard.Items.Count != 0)
            _shard.SelectedIndex = 0;
    }

    // 0x7203 {WORD the shard's manager, WORD 0x400A, BYTE 2, string character}.
    private void OnCreateGMCall()
    {
        ushort wShardId = CasUtil.Selected<ushort>(_shard) ?? 0;
        ushort wManagerId = CasUtil.ShardManagerId(_cas.Architecture, wShardId);
        string charName = _charName.Text;
        if (charName.Length == 0)
        {
            SmcLog.Write(SmcLog.Warning, "Type Character Name Plz..");
            return;
        }
        if (wManagerId == 0 || _pending.ContainsKey(charName))
        {
            SmcLog.Write(SmcLog.Warning, $"Shard unavailable or lookup already pending for [{charName}].");
            return;
        }
        Msg msg = new(CAS.MsgOnlineCharJIDReq);
        msg.WriteByte(CAS.JidForDirectCall);
        msg.WriteString(charName);
        _pending[charName] = wShardId;
        if (!_cas.Network.SendMsgToBody(wManagerId, msg))
        {
            _pending.Remove(charName);
            return;
        }
        _charName.Text = string.Empty;
    }

    public void OnOnlineCharJIDAck(MassiveMsg msg)
    {
        string charName = PluginUtil.ReadString(msg);
        uint dwJID = msg.ReadUInt32();
        if (!_pending.Remove(charName, out ushort wShardId))
            return;
        if (dwJID == uint.MaxValue)
        {
            SmcLog.Write(SmcLog.Warning, $"Character [{charName}] is not exists or offline.");
            return;
        }
        _cas.GMCalls.Invite(charName, wShardId, 0, dwJID);
    }
}

// The page "Search Previous" (dialog 108): the CAS items of a period (0x7419 / 0xB419).
public sealed class CasSearchPage : System.Windows.Forms.UserControl
{
    private const int AccountMax = 0x80;
    private const int CharNameMax = 0x11;

    private readonly CAS _cas;
    private readonly SortedDictionary<uint, CasItem> _items = [];
    private readonly ListView _list;
    private readonly ComboBox _shard;
    private readonly ComboBox _category;
    private readonly ComboBox _status;
    private readonly DateTimePicker _beginDate;
    private readonly DateTimePicker _beginTime;
    private readonly DateTimePicker _endDate;
    private readonly DateTimePicker _endTime;
    private readonly TextBox _serial;
    private readonly TextBox _reportUser;
    private readonly TextBox _reportChar;
    private readonly TextBox _targetChar;
    private readonly TextBox _memo;
    private readonly TextBox _answer;
    private readonly TextBox _statement;
    private readonly TextBox _conversation;
    private readonly Button _search;

    public CasSearchPage(CAS cas)
    {
        _cas = cas;
        Font = Dlu.DefaultFont;
        Dlu d = Dlu.Default;
        _beginDate = d.Date(this, 60, 7, 61, 12);
        _beginTime = d.Date(this, 121, 7, 61, 12, bTime: true);
        _endDate = d.Date(this, 200, 7, 61, 12);
        _endTime = d.Date(this, 262, 7, 61, 12, bTime: true);
        _category = d.Combo(this, 60, 24, 97, 89);
        _shard = d.Combo(this, 204, 24, 97, 81);
        _status = d.Combo(this, 60, 38, 97, 81);
        _reportUser = d.Edit(this, 363, 24, 97, 12);
        _serial = d.Edit(this, 204, 38, 97, 12);
        _reportChar = d.Edit(this, 363, 37, 97, 12);
        _targetChar = d.Edit(this, 509, 25, 97, 12);
        d.Button(this, "Clear", 329, 7, 56, 14, (_, _) => OnClear());
        _search = d.Button(this, "Search", 389, 7, 56, 14, (_, _) => OnSearch());
        d.Button(this, "CopyToClipboard", 449, 7, 75, 14, (_, _) => CasUtil.CopyToClipboard(_list!));
        _list = PluginUtil.Anchor(d.List(this, 308, 64, 315, 281, ("Serial", 70), ("Status", 95), ("Category", 100),
                                         ("Shard", 100), ("Report Char", 100), ("Target Char", 100), ("IssuedTime", 120),
                                         ("DelayedTime(Min)", 95), ("GM", 90), ("UserDeleted", 80)));
        CasUtil.SetupList(_list);
        _list.MouseClick += (_, e) =>
        {
            ListViewItem? row = _list.GetItemAt(e.X, e.Y);
            if (row?.Tag is uint dwSerial)
                ShowItem(dwSerial);
        };
        d.Label(this, "Category", 15, 25, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Type of Fin", 15, 39, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Report Char", 317, 38, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Report User", 317, 25, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Period", 15, 9, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "---", 185, 8, 12, 9).TextAlign = ContentAlignment.TopCenter;
        d.Label(this, "Serial", 159, 40, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Target Char", 463, 26, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Shard", 159, 25, 39, 8).TextAlign = ContentAlignment.TopRight;
        _memo = d.Edit(this, 7, 228, 296, 39, bReadOnly: true, bMultiline: true);
        _answer = PluginUtil.Anchor(d.Edit(this, 7, 278, 296, 67, bReadOnly: true, bMultiline: true),
                                    AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom);
        _statement = d.Edit(this, 7, 65, 296, 43, bReadOnly: true, bMultiline: true);
        _conversation = d.Edit(this, 7, 122, 296, 93, bReadOnly: true, bMultiline: true);
        d.Label(this, "Statement Content", 7, 55, 60, 8);
        d.Label(this, "Conversation Log", 7, 113, 60, 8);
        d.Label(this, "Memo", 7, 219, 32, 8);
        d.Label(this, "Answer", 7, 270, 32, 8);
        CasUtil.AddShards(cas.Architecture, _shard);
        for (byte byCategory = 0; byCategory <= 6; ++byCategory)
            _category.Items.Add(new PluginPage.ComboItem(CasUtil.CategoryName(byCategory), byCategory));
        _status.Items.Add(new PluginPage.ComboItem("Issued", (byte)CasStatus.Issued));
        _status.Items.Add(new PluginPage.ComboItem("Processing", (byte)CasStatus.Processing));
        _status.Items.Add(new PluginPage.ComboItem("Completed", (byte)CasStatus.Completed));
        _status.Items.Add(new PluginPage.ComboItem("UnableToProcess", (byte)CasStatus.Unable));
        OnClear();
    }

    public void ClearItems()
    {
        _items.Clear();
        _list.Items.Clear();
    }

    // The fields empty, the period from a day ago to now, "Search" on.
    private void OnClear()
    {
        ClearItems();
        _shard.SelectedIndex = -1;
        _category.SelectedIndex = -1;
        _status.SelectedIndex = -1;
        foreach (TextBox box in new[] { _serial, _reportUser, _reportChar, _targetChar, _answer, _conversation, _memo, _statement })
            box.Text = string.Empty;
        DateTime now = DateTime.Now;
        CasUtil.SetPickers(_beginDate, _beginTime, now.AddDays(-1));
        CasUtil.SetPickers(_endDate, _endTime, now);
        _search.Enabled = true;
    }

    // 0x7419 {string begin, string end, BYTE category, BYTE state, WORD shard (0xFF / 0xFFFF:
    // any), DWORD serial (-1: any), string account, string reporter, string target}.
    private void OnSearch()
    {
        string begin = PluginUtil.FormatDateTime(_beginDate, _beginTime);
        string end = PluginUtil.FormatDateTime(_endDate, _endTime);
        byte byCategory = CasUtil.Selected<byte>(_category) ?? 0xFF;
        byte byStatus = CasUtil.Selected<byte>(_status) ?? 0xFF;
        ushort wShardId = CasUtil.Selected<ushort>(_shard) ?? 0xFFFF;
        uint dwSerial = uint.MaxValue;
        if (_serial.Text.Length != 0)
            CasUtil.StringToNumber(_serial.Text, out dwSerial);
        string account = _reportUser.Text;
        string reporter = _reportChar.Text;
        string target = _targetChar.Text;
        if (Ansi.Encoding.GetByteCount(account) > AccountMax)
        {
            SmcLog.Write(SmcLog.Warning, "The length of User Account must be less than 128");
            return;
        }
        if (Ansi.Encoding.GetByteCount(reporter) > CharNameMax || Ansi.Encoding.GetByteCount(target) > CharNameMax)
        {
            SmcLog.Write(SmcLog.Warning, "The length of character name must be less than 16");
            return;
        }
        Msg msg = new(CAS.MsgSearchReq);
        msg.WriteString(begin);
        msg.WriteString(end);
        msg.WriteByte(byCategory);
        msg.WriteByte(byStatus);
        msg.WriteUInt16(wShardId);
        msg.WriteUInt32(dwSerial);
        msg.WriteString(account);
        msg.WriteString(reporter);
        msg.WriteString(target);
        _cas.Network.SendMsg(msg);
        _search.Enabled = false;
    }

    private void ShowItem(uint dwSerial)
    {
        if (!_items.TryGetValue(dwSerial, out CasItem? item))
            return;
        _answer.Text = item.Answer;
        _conversation.Text = item.ChatLog;
        _memo.Text = item.Memo;
        _statement.Text = item.Statement;
    }

    public void OnSearchAck(MassiveMsg msg)
    {
        ClearItems();
        _list.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                CasItem item = CasItem.Read(msg);
                Lists.AddRow(_list, item.Serial, item.Serial, CasUtil.StatusName(item.Status), CasUtil.CategoryName(item.Category),
                             CasUtil.ShardName(_cas.Architecture, item.ShardId), item.Reporter, item.Target,
                             item.TimeIssued.ToString(), item.FormatDelay(), item.GM, item.UserDeleted != 0 ? "Yes" : "No");
                _items.TryAdd(item.Serial, item);
            }
        }
        finally
        {
            _list.EndUpdate();
        }
        SmcLog.Write(SmcLog.Notify, "CAS Search result received");
    }
}

// The page "GMCall Search" (dialog 112): the saved GM call chats of a period (0x741B / 0xB41B).
public sealed class CasGMCallSearchPage : System.Windows.Forms.UserControl
{
    private const int QueryMax = 0x14;

    private sealed record LogRow(uint Serial, string GM, ushort ShardId, string CharName, uint CASSerial, string ChatLog,
                                 SqlTimestamp TimeIssued);

    private readonly CAS _cas;
    private readonly SortedDictionary<uint, LogRow> _rows = [];
    private readonly ListView _list;
    private readonly ComboBox _shard;
    private readonly ComboBox _queryBy;
    private readonly TextBox _query;
    private readonly TextBox _chatLog;
    private readonly DateTimePicker _beginDate;
    private readonly DateTimePicker _beginTime;
    private readonly DateTimePicker _endDate;
    private readonly DateTimePicker _endTime;
    private readonly Button _search;

    public CasGMCallSearchPage(CAS cas)
    {
        _cas = cas;
        Font = Dlu.DefaultFont;
        Dlu d = Dlu.Default;
        _beginDate = d.Date(this, 60, 9, 61, 12);
        _beginTime = d.Date(this, 121, 9, 61, 12, bTime: true);
        _endDate = d.Date(this, 200, 9, 61, 12);
        _endTime = d.Date(this, 262, 9, 61, 12, bTime: true);
        _queryBy = d.Combo(this, 172, 24, 70, 81);
        _query = d.Edit(this, 290, 24, 97, 12);
        d.Button(this, "Clear", 391, 23, 56, 14, (_, _) => OnClear());
        _search = d.Button(this, "Search", 451, 23, 56, 14, (_, _) => OnSearch());
        _list = PluginUtil.Anchor(d.List(this, 290, 42, 261, 245, ("Serial", 70), ("GM", 95), ("Shard", 100), ("Character", 100),
                                         ("CasSerial", 100), ("IssuedTime", 120)));
        CasUtil.SetupList(_list);
        _list.MouseClick += (_, e) =>
        {
            ListViewItem? row = _list.GetItemAt(e.X, e.Y);
            if (row?.Tag is uint dwSerial && _rows.TryGetValue(dwSerial, out LogRow? log))
                _chatLog!.Text = log.ChatLog;
        };
        d.Label(this, "Period", 15, 11, 39, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "---", 185, 10, 12, 9).TextAlign = ContentAlignment.TopCenter;
        d.Label(this, "QueryString", 244, 26, 44, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Query By", 136, 26, 34, 8).TextAlign = ContentAlignment.TopRight;
        _shard = d.Combo(this, 60, 24, 74, 81);
        d.Label(this, "Shard", 14, 25, 39, 8).TextAlign = ContentAlignment.TopRight;
        _chatLog = PluginUtil.Anchor(d.Edit(this, 7, 42, 277, 245, bReadOnly: true, bMultiline: true),
                                     AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom);
        CasUtil.AddShards(cas.Architecture, _shard);
        _queryBy.Items.Add(new PluginPage.ComboItem("GM", (byte)0));
        _queryBy.Items.Add(new PluginPage.ComboItem("Character", (byte)1));
        _queryBy.Items.Add(new PluginPage.ComboItem("Cas Serial", (byte)2));
        OnClear();
    }

    public void ClearRows()
    {
        _rows.Clear();
        _list.Items.Clear();
    }

    // The fields empty (the first shard and "GM"), the period from a day ago to now, "Search"
    // on and the list off.
    private void OnClear()
    {
        ClearRows();
        _shard.SelectedIndex = _shard.Items.Count != 0 ? 0 : -1;
        _queryBy.SelectedIndex = 0;
        _query.Text = string.Empty;
        _chatLog.Text = string.Empty;
        DateTime now = DateTime.Now;
        CasUtil.SetPickers(_beginDate, _beginTime, now.AddDays(-1));
        CasUtil.SetPickers(_endDate, _endTime, now);
        _search.Enabled = true;
        _list.Enabled = false;
    }

    // 0x741B {WORD shard, BYTE kind of query, string query, string begin, string end}.
    private void OnSearch()
    {
        string begin = PluginUtil.FormatDateTime(_beginDate, _beginTime);
        string end = PluginUtil.FormatDateTime(_endDate, _endTime);
        byte? byQueryBy = CasUtil.Selected<byte>(_queryBy);
        if (byQueryBy == null)
        {
            SmcLog.Write(SmcLog.Warning, "Select Category plz");
            return;
        }
        ushort? wShardId = CasUtil.Selected<ushort>(_shard);
        if (wShardId == null)
        {
            SmcLog.Write(SmcLog.Warning, "Select Shard plz");
            return;
        }
        if (Ansi.Encoding.GetByteCount(_query.Text) > QueryMax)
        {
            SmcLog.Write(SmcLog.Warning, "Too long query string!");
            return;
        }
        Msg msg = new(CAS.MsgGMCallSearchReq);
        msg.WriteUInt16(wShardId.Value);
        msg.WriteByte(byQueryBy.Value);
        msg.WriteString(_query.Text);
        msg.WriteString(begin);
        msg.WriteString(end);
        _cas.Network.SendMsg(msg);
        _search.Enabled = false;
    }

    public void OnSearchAck(MassiveMsg msg)
    {
        ClearRows();
        _list.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                uint dwSerial = msg.ReadUInt32();
                string gm = CasUtil.Fit(PluginUtil.ReadString(msg), 20);
                ushort wShardId = msg.ReadUInt16();
                string charName = CasUtil.Fit(PluginUtil.ReadString(msg), 64);
                uint dwCASSerial = msg.ReadUInt32();
                string chatLog = CasUtil.Fit(PluginUtil.ReadString(msg), 4000);
                SqlTimestamp timeIssued = SqlTimestamp.Read(msg);
                LogRow row = new(dwSerial, gm, wShardId, charName, dwCASSerial, chatLog, timeIssued);
                Lists.AddRow(_list, dwSerial, dwSerial, gm, CasUtil.ShardName(_cas.Architecture, wShardId), charName, dwCASSerial,
                             timeIssued.ToString());
                _rows.TryAdd(dwSerial, row);
            }
        }
        finally
        {
            _list.EndUpdate();
        }
        SmcLog.Write(SmcLog.Notify, "CAS Search result received");
        _list.Enabled = true;
    }
}

// The page "Statistics" (dialog 111), with "CAS_Statistics": 0x741A / 0xB41A.
public sealed class CasStatisticsPage : System.Windows.Forms.UserControl
{
    private const byte KindYesterday = 0;
    private const byte KindLast7Days = 1;
    private const byte KindByHour = 2;
    private const byte KindByShard = 3;
    private const byte KindByCategory = 4;
    private const byte KindByGM = 5;
    private const byte KindByGMProcess = 6;
    private const int ByHourMaxHours = 168;

    private static readonly string[] s_kinds =
        ["Yesterday", "Last 7 Days", "By Hour", "By Shard", "By Category", "By GM", "By GM Process"];

    private readonly CAS _cas;
    private readonly ComboBox _kind;
    private readonly ListView _list;
    private readonly DateTimePicker _beginDate;
    private readonly DateTimePicker _beginTime;
    private readonly DateTimePicker _endDate;
    private readonly DateTimePicker _endTime;

    public CasStatisticsPage(CAS cas)
    {
        _cas = cas;
        Font = Dlu.DefaultFont;
        Dlu d = Dlu.Default;
        _kind = d.Combo(this, 40, 7, 80, 89);
        _beginDate = d.Date(this, 154, 7, 61, 12);
        _beginTime = d.Date(this, 215, 7, 61, 12, bTime: true);
        _endDate = d.Date(this, 296, 7, 61, 12);
        _endTime = d.Date(this, 358, 7, 61, 12, bTime: true);
        d.Button(this, "Query", 425, 7, 43, 13, (_, _) => OnQuery());
        d.Button(this, "Clear", 473, 7, 43, 13, (_, _) => OnClear());
        d.Button(this, "CopyToClipboard", 519, 7, 63, 13, (_, _) => CasUtil.CopyToClipboard(_list!));
        d.Label(this, "Category", 7, 8, 30, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "Period", 127, 9, 23, 8).TextAlign = ContentAlignment.TopRight;
        d.Label(this, "---", 281, 7, 12, 9).TextAlign = ContentAlignment.TopCenter;
        _list = PluginUtil.Anchor(d.List(this, 7, 27, 577, 240));
        CasUtil.SetupList(_list);
        for (int i = 0; i < s_kinds.Length; ++i)
            _kind.Items.Add(new PluginPage.ComboItem(s_kinds[i], (byte)i));
        // Selected before the handler is attached, as the original's programmatic selection.
        _kind.SelectedIndex = 0;
        _kind.SelectedIndexChanged += (_, _) => OnKindChange();
    }

    private void OnClear()
    {
        _list.Items.Clear();
        _list.Columns.Clear();
    }

    private void SetPeriod(int nDays, bool bToNow)
    {
        DateTime end = DateTime.Now;
        if (!bToNow)
            end = end.Date.AddSeconds(-1);      // the end of yesterday
        CasUtil.SetPickers(_beginDate, _beginTime, end.AddDays(-nDays));
        CasUtil.SetPickers(_endDate, _endTime, end);
    }

    // "Yesterday" and "Last 7 Days" fix the period, the others let it be chosen (from a day
    // ago to now).
    private void OnKindChange()
    {
        bool bEnable;
        switch (CasUtil.Selected<byte>(_kind))
        {
            case KindYesterday:
                SetPeriod(1, false);
                bEnable = false;
                break;
            case KindLast7Days:
                SetPeriod(7, false);
                bEnable = false;
                break;
            default:
                SetPeriod(1, true);
                bEnable = true;
                break;
        }
        _beginDate.Enabled = bEnable;
        _beginTime.Enabled = bEnable;
        _endDate.Enabled = bEnable;
        _endTime.Enabled = bEnable;
    }

    // 0x741A {BYTE kind, string begin, string end}.
    private void OnQuery()
    {
        if (MessageBox.Show(this,
                            "Statistics may take huge load for account database,\nand in that case users hardly can login game.\n\nProceed?",
                            "Warning", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
            return;
        byte byKind = CasUtil.Selected<byte>(_kind) ?? 0xFF;
        string begin = PluginUtil.FormatDateTime(_beginDate, _beginTime);
        string end = PluginUtil.FormatDateTime(_endDate, _endTime);
        if (byKind == KindByHour &&
            (CasUtil.GetPickers(_endDate, _endTime) - CasUtil.GetPickers(_beginDate, _beginTime)).TotalHours > ByHourMaxHours)
        {
            MessageBox.Show(this, "Too long period for [Statistics for hour]!\nMaximum period of [Statistics for hour] is 1 week!",
                            "Limitation of Period", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Msg msg = new(CAS.MsgStatisticsReq);
        msg.WriteByte(byKind);
        msg.WriteString(begin);
        msg.WriteString(end);
        _cas.Network.SendMsg(msg);
    }

    private void SetColumns(byte byKind)
    {
        switch (byKind)
        {
            case KindYesterday or KindLast7Days or KindByCategory or KindByShard:
                _list.Columns.Add(byKind == KindByShard ? "Shard" : "Category", 100);
                break;
            case KindByHour:
                _list.Columns.Add("Begin", 200);
                _list.Columns.Add("End", 200);
                break;
            case KindByGM or KindByGMProcess:
                foreach (string column in new[] { "ProcessedGM", "Total Processed", "Processed", "UnableToProcess", "Over 2Hours", "Over 1Hour" })
                    _list.Columns.Add(column, 100);
                return;
            default:
                return;
        }
        foreach (string column in new[] { "Total Issued", "Processed", "UnableToProcess", "Processing", "NOT Processed" })
            _list.Columns.Add(column, 100);
    }

    private static uint U32(byte[] row, int nOffset) => BinaryPrimitives.ReadUInt32LittleEndian(row.AsSpan(nOffset));

    public void OnStatisticsAck(MassiveMsg msg)
    {
        OnClear();
        byte byKind = msg.ReadByte();
        SetColumns(byKind);
        int nCount = 0;
        SmcArchitecture arch = _cas.Architecture;
        _list.BeginUpdate();
        try
        {
            switch (byKind)
            {
                case KindYesterday or KindLast7Days or KindByCategory:
                    // {BYTE category, DWORD total, not processed, processing, processed, unable}
                    while (msg.ReadByte() != 0)
                    {
                        byte[] row = msg.ReadBytes(21);
                        ++nCount;
                        Lists.AddRow(_list, 0u, CasUtil.CategoryName(row[0]), U32(row, 1), U32(row, 13), U32(row, 17), U32(row, 9),
                                     $"^2{U32(row, 5)}^0");
                    }
                    break;
                case KindByHour:
                    // {TIMESTAMP begin, end, DWORD total, not processed, processing, processed, unable}
                    while (msg.ReadByte() != 0)
                    {
                        byte[] row = msg.ReadBytes(52);
                        ++nCount;
                        Lists.AddRow(_list, 0u, SqlTimestamp.Read(row).ToString(), SqlTimestamp.Read(row.AsSpan(16)).ToString(),
                                     U32(row, 32), U32(row, 44), U32(row, 48), U32(row, 40), $"^1{U32(row, 36)}^0");
                    }
                    break;
                case KindByShard:
                    // {WORD shard, DWORD total, not processed, processing, processed, unable}
                    while (msg.ReadByte() != 0)
                    {
                        byte[] row = msg.ReadBytes(22);
                        ++nCount;
                        Lists.AddRow(_list, 0u, CasUtil.ShardName(arch, BinaryPrimitives.ReadUInt16LittleEndian(row)), U32(row, 2),
                                     U32(row, 14), U32(row, 18), U32(row, 10), $"^1{U32(row, 6)}^0");
                    }
                    break;
                case KindByGM or KindByGMProcess:
                    // {char GM[20], DWORD total, processed, unable, over 2 hours, over 1 hour}
                    while (msg.ReadByte() != 0)
                    {
                        byte[] row = msg.ReadBytes(40);
                        ++nCount;
                        Lists.AddRow(_list, 0u, PluginUtil.FixedString(row.AsSpan(0, 20)), U32(row, 20), U32(row, 24), U32(row, 28),
                                     $"^1{U32(row, 32)}^0", $"^2{U32(row, 36)}^0");
                    }
                    break;
                default:
                    SmcLog.Write(SmcLog.Warning, "Unknown statistics category!");
                    return;
            }
        }
        finally
        {
            _list.EndUpdate();
        }
        SmcLog.Write(SmcLog.Notify, $"{nCount} statistics data received");
    }
}

// The GM calls of the console: their chat dialogs, waiting for the user's answer (by the
// character's JID) and registered (by the session). Invite sends 0x7416 {0}; the answers 0xB416
// and the notifications 0x3417 open, feed and close the dialogs; when a session ends its chat is
// saved (0x7418).
public sealed class GMCallManager(CAS cas)
{
    private const byte OpInvite = 0;
    private const byte OpClose = 1;
    private const byte OpChat = 2;

    private readonly Dictionary<uint, GMCallForm> _sessions = [];
    private readonly Dictionary<uint, GMCallForm> _waiting = [];

    internal CAS Cas => cas;

    public void Clear()
    {
        foreach (GMCallForm form in _waiting.Values.Concat(_sessions.Values).ToList())
            form.Dispose();
        _waiting.Clear();
        _sessions.Clear();
    }

    private GMCallForm? Find(uint dwSessionId) => _sessions.GetValueOrDefault(dwSessionId);

    // The dialog of the session, if any, says that the session has ended and closes.
    private void Close(uint dwSessionId) => Find(dwSessionId)?.OnSessionClosed();

    // The dialog of the session has been closed.
    internal void Remove(uint dwSessionId)
    {
        if (_sessions.Remove(dwSessionId, out GMCallForm? form))
            form.Dispose();
    }

    // A new waiting dialog for the character and the invitation 0x7416 {0, JID}.
    public bool Invite(string charName, ushort wShardId, uint dwCASSerial, uint dwJID)
    {
        if (_waiting.ContainsKey(dwJID))
        {
            SmcLog.Write(SmcLog.Warning, "Session already exists in waiting list");
            return false;
        }
        _waiting[dwJID] = new GMCallForm(this, dwCASSerial, wShardId, charName, dwJID);
        Msg msg = new(CAS.MsgGMCallReq);
        msg.WriteByte(OpInvite);
        msg.WriteUInt32(dwJID);
        cas.Network.SendMsg(msg);
        return true;
    }

    internal void SendClose(uint dwSessionId)
    {
        Msg msg = new(CAS.MsgGMCallReq);
        msg.WriteByte(OpClose);
        msg.WriteUInt32(dwSessionId);
        cas.Network.SendMsg(msg);
    }

    internal void SendChat(uint dwSessionId, string text)
    {
        Msg msg = new(CAS.MsgGMCallReq);
        msg.WriteByte(OpChat);
        msg.WriteUInt32(dwSessionId);
        msg.WriteString(text);
        cas.Network.SendMsg(msg);
    }

    private static void LogFailure(byte byOperation) => SmcLog.Write(SmcLog.Fatal, byOperation switch
    {
        OpInvite => "CAS- Failed to invite user",
        OpClose => "CAS- Failed to close session",
        OpChat => "CAS- Failed to send chatting message",
        _ => "CAS- Unknown Operation!",
    });

    // The chat of the dialog (its lines, 4000 characters at most) to the division manager: the
    // massive 0x7418 {DWORD CAS serial, WORD shard, string character, string chat}.
    private void SaveChatLog(GMCallForm form)
    {
        System.Text.StringBuilder chat = new();
        int nBytes = 0;
        foreach (string line in form.ChatLines)
        {
            int nLine = Ansi.Encoding.GetByteCount(line);
            if (nLine + nBytes > CasItem.ChatLogLen)
                break;
            chat.Append(line);
            nBytes += nLine;
        }
        MassiveMsg msg = new(MassiveMode.Write) { Opcode = CAS.MsgSaveChatLogReq };
        msg.WriteUInt32(form.CASSerial);
        msg.WriteUInt16(form.ShardId);
        msg.WriteString(form.CharName);
        msg.WriteString(chat.ToString());
        cas.Network.SendMassive(msg);
    }

    // 0xB418 {BYTE result, WORD shard, string character} (massive).
    public void OnSaveChatLogAck(MassiveMsg msg)
    {
        byte byResult = msg.ReadByte();
        ushort wShardId = msg.ReadUInt16();
        string charName = PluginUtil.ReadString(msg);
        string shard = CasUtil.ShardName(cas.Architecture, wShardId);
        if (byResult == 2)
            SmcLog.Write(SmcLog.Warning, $"GMCallChatLog with [{shard}, {charName}] Failed");
        else
            SmcLog.Write(SmcLog.Notify, $"GMCallChatLog with [{shard}, {charName}] Succeeded");
    }

    // 0xB416 {BYTE operation, BYTE result, ...}.
    public void OnGMCallAck(Msg msg)
    {
        byte byOperation = msg.ReadByte();
        byte byResult = msg.ReadByte();
        if (byResult == 2)
        {
            LogFailure(byOperation);
            if (byOperation != OpInvite)
            {
                msg.SkipRemaining();
                return;
            }
            // The invitation failed: the waiting dialog goes.
            if (_waiting.Remove(msg.ReadUInt32(), out GMCallForm? failed))
                failed.Dispose();
            return;
        }
        switch (byOperation)
        {
            case OpInvite:
            {
                // {DWORD JID, DWORD session}: the dialog is registered and opens.
                uint dwJID = msg.ReadUInt32();
                uint dwSessionId = msg.ReadUInt32();
                if (!_waiting.Remove(dwJID, out GMCallForm? form))
                {
                    SmcLog.Write(SmcLog.Warning, "Cannot find session in wait list");
                    return;
                }
                form.SessionId = dwSessionId;
                form.Open();
                _sessions.TryAdd(dwSessionId, form);
                SmcLog.Write(SmcLog.Notify, $"GMCall[{dwSessionId}] registered");
                break;
            }
            case OpClose:
            {
                uint dwSessionId = msg.ReadUInt32();
                GMCallForm? form = Find(dwSessionId);
                if (form == null)
                {
                    SmcLog.Write(SmcLog.Warning, $"GMCall Session[{dwSessionId}] does not exist");
                    return;
                }
                SaveChatLog(form);
                Close(dwSessionId);
                break;
            }
            case OpChat:
            {
                // The GM's own line comes back.
                uint dwSessionId = msg.ReadUInt32();
                string text = msg.ReadString();
                Find(dwSessionId)?.AddChat(true, text);
                break;
            }
            default:
                msg.SkipRemaining();
                break;
        }
    }

    // 0x3417 {BYTE event, DWORD session, [string text]}.
    public void OnGMCallNotify(Msg msg)
    {
        byte byEvent = msg.ReadByte();
        uint dwSessionId = msg.ReadUInt32();
        GMCallForm? form = Find(dwSessionId);
        if (form == null)
        {
            msg.SkipRemaining();
            SmcLog.Write(SmcLog.Warning, $"GMCall Session[{dwSessionId}] does not exist");
            return;
        }
        switch (byEvent)
        {
            case 0:
                SmcLog.Write(SmcLog.Notify, $"GMCall[{dwSessionId}] Accepted");
                form.EnableChat();
                break;
            case 1:
                SmcLog.Write(SmcLog.Notify, $"GMCall[{dwSessionId}] Denied");
                Close(dwSessionId);
                break;
            case 2:
                SmcLog.Write(SmcLog.Notify, $"GMCall[{dwSessionId}] Closed by User");
                SaveChatLog(form);
                Close(dwSessionId);
                break;
            case 3:
                form.AddChat(false, msg.ReadString());
                break;
            default:
                msg.SkipRemaining();
                break;
        }
    }
}

// The chat with a user of a GM call session (dialog 110 "GM Call", modeless, without owner).
// It opens when the user accepts the call, shows the chat (the GM's lines as "GM") and sends the
// GM's lines (0x7416 {2}); "Exit" or closing it ends the session (0x7416 {1}).
public sealed class GMCallForm : Form
{
    private const int ChatTextMax = 100;

    private readonly GMCallManager _manager;
    private readonly TextBox _message;
    private readonly Button _send;
    private readonly TextBox _chatLog;
    private readonly Label _title;
    private bool _bClosed;          // the session has ended

    public uint CASSerial { get; }  // 0 for a direct call
    public ushort ShardId { get; }
    public string CharName { get; }
    public uint JID { get; }
    public uint SessionId { get; set; } = uint.MaxValue;
    public List<string> ChatLines { get; } = [];

    public GMCallForm(GMCallManager manager, uint dwCASSerial, ushort wShardId, string charName, uint dwJID)
    {
        _manager = manager;
        CASSerial = dwCASSerial;
        ShardId = wShardId;
        CharName = charName;
        JID = dwJID;
        Dlu d = Dlu.Default;
        Font = Dlu.DefaultFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = d.Size(250, 247);
        _message = d.Edit(this, 19, 195, 181, 14);
        _message.Enabled = false;
        _message.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                OnSend();
            }
        };
        _send = d.Button(this, "Send", 202, 195, 29, 14, (_, _) => OnSend());
        _send.Enabled = false;
        d.Button(this, "Exit", 193, 226, 50, 14, (_, _) => _manager.SendClose(SessionId));
        _chatLog = d.Edit(this, 19, 35, 211, 155, bReadOnly: true, bMultiline: true);
        _title = d.Label(this, string.Empty, 20, 21, 211, 11);
        _title.TextAlign = ContentAlignment.MiddleCenter;
        _title.BorderStyle = BorderStyle.Fixed3D;
        d.Group(this, "Character", 13, 9, 223, 205);
        d.Group(this, string.Empty, 7, 2, 236, 218);
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == System.Windows.Forms.CloseReason.UserClosing && !_bClosed)
            {
                e.Cancel = true;
                _manager.SendClose(SessionId);
            }
        };
        FormClosed += (_, _) => _manager.Cas.BeginInvoke(() => _manager.Remove(SessionId));
    }

    // Shows the dialog with its title and caption.
    public void Open()
    {
        string shard = CasUtil.ShardName(_manager.Cas.Architecture, ShardId);
        _title.Text = $"[Shard: {shard}] {CharName}";
        Text = CASSerial != 0
            ? $"GM Call[Idx: {unchecked((int)SessionId)}, CAS: {CASSerial}]: {CharName}"
            : $"GM Call[Idx: {unchecked((int)SessionId)}, Direct]: {CharName}";
        Show();
        _chatLog.Focus();
    }

    private void OnSend()
    {
        if (SessionId == uint.MaxValue)
            return;
        string text = _message.Text;
        if (Ansi.Encoding.GetByteCount(text) > ChatTextMax)
        {
            SmcLog.Write(SmcLog.Warning, "Chatting Message must be smaller than 100 Bytes");
            return;
        }
        _manager.SendChat(SessionId, text);
        _message.Text = string.Empty;
        _message.Focus();
    }

    // "(time) who: text" at the end of the chat (who: "GM" or the character).
    public void AddChat(bool bGM, string text)
    {
        string line = $"({SqlTimestamp.FromDateTime(DateTime.Now)}) {(bGM ? "GM" : CharName)}: {text}\r\n";
        ChatLines.Add(line);
        _chatLog.AppendText(line);
        _message.Focus();
    }

    // The session has ended: a message box, then the dialog closes itself.
    public void OnSessionClosed()
    {
        MessageBox.Show(this, "Session was closed! Dialog will be closed.", "GMCall Session", MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
        _bClosed = true;
        BeginInvoke(Close);
    }

    // The user accepted the call: the chat edit and "Send" on.
    public void EnableChat()
    {
        _message.Enabled = true;
        _send.Enabled = true;
        _message.Focus();
    }
}
