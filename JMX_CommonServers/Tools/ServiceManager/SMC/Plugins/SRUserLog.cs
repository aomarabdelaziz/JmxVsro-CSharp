using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// A row of the item history (0x8001 item and serial logs).
public sealed class ItemHistoryRow
{
    public long Serial;
    public SqlTimestamp Time;
    public uint Item, Data;
    public byte Storage, Operation, From, To;
    public string Position = string.Empty, Description = string.Empty;
    public long Gold;

    public static ItemHistoryRow Read(MassiveMsg reply)
    {
        ItemHistoryRow row = new()
        {
            Serial = (long)(reply.ReadUInt32() | ((ulong)reply.ReadUInt32() << 32)),
            Time = SqlTimestamp.Read(reply),
            Item = reply.ReadUInt32(),
            Data = reply.ReadUInt32(),
            Storage = reply.ReadByte(),
            Operation = reply.ReadByte(),
            From = reply.ReadByte(),
            To = reply.ReadByte(),
        };
        row.Position = PluginUtil.ReadString(reply);
        row.Description = PluginUtil.ReadString(reply);
        row.Gold = (long)(reply.ReadUInt32() | ((ulong)reply.ReadUInt32() << 32));
        return row;
    }

    public void Append(ListView list) =>
        Lists.AddRow(list, this, Serial, Operation, Storage, From, To, Item, Description, Time, Position);

    public static void InsertColumns(ListView list, bool bSerialDialog)
    {
        string[] names = ["Serial", "Operation", "Storage", "Slot From", "Slot To", "ItemName", "Description", "Time", "Position"];
        int[] widths = [110, 100, bSerialDialog ? 80 : 120, 80, 80, 250, 350, 150, 200];
        for (int i = 0; i < names.Length; ++i)
            list.Columns.Add(names[i], widths[i], i != 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right);
    }
}

// The serial history dialog (template 104): the rows, "Copy To ClipBoard", "Close This" and
// "REQUEST ALL HISTORY" (DialogResult.Retry).
public sealed class ItemSerialHistoryForm : Form
{
    public ItemSerialHistoryForm(IReadOnlyList<ItemHistoryRow> rows)
    {
        Dlu d = Dlu.Default;
        Text = "Dialog";
        Font = Dlu.DefaultFont;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = d.Size(531, 307);
        ListView list = PluginUtil.Anchor(d.List(this, 7, 26, 517, 274));
        ItemHistoryRow.InsertColumns(list, true);
        foreach (ItemHistoryRow row in rows)
            row.Append(list);
        d.Button(this, "Copy To ClipBoard", 59, 7, 72, 14, (_, _) => Lists.CopyAll(list));
        Button close = d.Button(this, "Close This", 7, 7, 50, 14);
        close.DialogResult = DialogResult.OK;
        Button all = d.Button(this, "REQUEST ALL HISTORY", 411, 7, 113, 14);
        all.DialogResult = DialogResult.Retry;
        AcceptButton = close;
    }
}

// SR_UserLog (SMPlugins\SR_UserLog.dll): the logs. "ServiceManager" queries the SMC's own log
// from the division manager (0x7404, massive 0xB404); the game logs (0x4001 / 0x8001), the
// siege log (0x400E / 0x800E) and the server event log (0x4018 / 0x8018) are asked from the
// shard manager through 0x7203.
public sealed class SRUserLog : PluginPage
{
    public override string Name => "SR_UserLog";

    private readonly SMLogPage _smLog;
    private readonly GameLogPage _gameLog;
    private readonly SiegeLogPage _siegeLog;
    private readonly ServerEventLogPage _serverEventLog;

    public SRUserLog(SmcContext context) : base(context)
    {
        TabControl tabs = new() { Dock = DockStyle.Fill };
        Controls.Add(tabs);
        _smLog = new SMLogPage(context);
        _gameLog = new GameLogPage(context);
        _siegeLog = new SiegeLogPage(context);
        _serverEventLog = new ServerEventLogPage(context);
        string division = Arch.Divisions.FirstOrDefault()?.Name ?? string.Empty;
        AddTab(tabs, "ServiceManager", _smLog);
        AddTab(tabs, $"Silkroad Online - {division}", _gameLog);
        AddTab(tabs, "Siege Log", _siegeLog);
        AddTab(tabs, "ServerEvent Log", _serverEventLog);
    }

    private static void AddTab(TabControl tabs, string name, Control page)
    {
        TabPage tab = new(name);
        page.Dock = DockStyle.Fill;
        tab.Controls.Add(page);
        tabs.TabPages.Add(tab);
    }

    public override bool OnMsg(Msg? msg, MassiveMsg? massive) =>
        _smLog.OnMsg(msg, massive) || _gameLog.OnMsg(msg, massive) || _siegeLog.OnMsg(msg, massive) ||
        _serverEventLog.OnMsg(msg, massive);

    // The base of the four pages: a page with the plugin's helpers.
    public abstract class LogPage(SmcContext context) : PluginPage(context)
    {
        public override string Name => string.Empty;

        protected static void Combo(ComboBox combo, params (string Text, object Data)[] items)
        {
            foreach ((string text, object data) in items)
                AddComboItem(combo, text, data);
            if (combo.Items.Count != 0)
                combo.SelectedIndex = 0;
        }

        protected void ShardCombo(ComboBox combo, bool bManagerId = false)
        {
            foreach (CertShard shard in Arch.Shards)
                AddComboItem(combo, shard.Name, bManagerId ? shard.ManagerId : shard.Id);
            if (combo.Items.Count != 0)
                combo.SelectedIndex = 0;
        }

        protected static T Data<T>(ComboBox combo, T fallback) => SelectedData(combo) is T value ? value : fallback;

        protected void CopyList(ListView list)
        {
            Lists.CopyAll(list);
            Notify("log data copy to clipboard");
        }
    }

    // "ServiceManager" (dialog 101): the SMC log by user name or category, the last 30 days by
    // default. 0x7404 {string user, BYTE category, string begin, string end}; 0xB404 {BYTE
    // status, (BYTE 1, char user[128], BYTE category, char log[256], timestamp)..., BYTE 0}.
    public sealed class SMLogPage : LogPage
    {
        private static readonly (byte Id, string Text)[] s_categories =
        [
            (0, "All"), (1, "GM Command"), (9, "LoginLogout"), (10, "ModulePatch"), (11, "Notice"), (12, "Security"),
            (13, "ServerControl"), (14, "UserControl"), (15, "UserStatstics"), (20, "SR_Notice"), (21, "SR_UserData"),
            (22, "SR_UserEdit"), (23, "SR_UserLog"), (24, "SR_UserPunishment"),
        ];

        private readonly TextBox _user;
        private readonly DateTimePicker _beginDate, _beginTime, _endDate, _endTime;
        private readonly ListView _list;
        private readonly ComboBox _queryBy, _category;
        private bool _bWaiting;

        public SMLogPage(SmcContext context) : base(context)
        {
            D.Button(this, "Query", 7, 41, 50, 14, (_, _) => OnQuery());
            _user = D.Edit(this, 47, 22, 79, 12);
            _beginDate = D.Date(this, 280, 21, 61, 15);
            _beginTime = D.Date(this, 344, 21, 61, 15, bTime: true);
            D.Label(this, "Begin", 258, 25, 19, 8);
            D.Label(this, "End", 410, 25, 13, 8);
            _endDate = D.Date(this, 429, 21, 61, 15);
            _endTime = D.Date(this, 493, 21, 61, 15, bTime: true);
            D.Label(this, "User Name", 8, 23, 38, 8);
            D.Button(this, "CopyToClipboard", 59, 41, 87, 14, (_, _) => OnCopy());
            _list = PluginUtil.Anchor(D.List(this, 7, 61, 642, 281, ("UserName", 100), ("Catagory", 100), ("Log", 600), ("Time", 200)));
            _list.GridLines = false;
            D.Label(this, "Query By", 12, 9, 32, 8);
            _queryBy = D.Combo(this, 47, 7, 80, 43);
            D.Label(this, "Catagory", 136, 25, 32, 8);
            _category = D.Combo(this, 171, 22, 80, 106);
            Combo(_queryBy, ("User Name", 0), ("Catagory", 1));
            Combo(_category, [.. s_categories.Select(c => (c.Text, (object)c.Id))]);
            _queryBy.SelectedIndexChanged += (_, _) =>
            {
                bool bByCategory = Data(_queryBy, 0) == 1;
                if (bByCategory)
                    _user.Text = string.Empty;
                _user.Enabled = !bByCategory;
            };
            DateTime end = DateTime.Now;
            DateTime begin = end.AddDays(-30);
            _beginDate.Value = begin;
            _beginTime.Value = begin;
            _endDate.Value = end;
            _endTime.Value = end;
        }

        public static string CategoryName(byte byId) => byId switch
        {
            0 => "Unknown",
            9 => "Login/Logout",
            16 => "CAS",
            17 => "ConcurrentUserLog",
            _ => s_categories.FirstOrDefault(c => c.Id == byId).Text ?? "Unknown",
        };

        private void OnQuery()
        {
            if (_bWaiting)
            {
                Warning("blocked. wait for response");
                return;
            }
            Msg msg = new(0x7404);
            msg.WriteString(Data(_queryBy, 0) == 0 ? _user.Text : string.Empty);
            msg.WriteByte(Data(_category, (byte)0));
            msg.WriteString(PluginUtil.FormatDateTime(_beginDate, _beginTime));
            msg.WriteString(PluginUtil.FormatDateTime(_endDate, _endTime));
            Net.SendMsg(msg);
            _bWaiting = true;
        }

        private void OnCopy()
        {
            if (_list.Items.Count == 0)
            {
                Warning("there is no data to copy to clipboard");
                return;
            }
            System.Text.StringBuilder text = new("UserName\tCatagory\tLog\tDateTime\r\n");
            foreach (ListViewItem item in _list.Items)
                text.Append(string.Join('\t', item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text))).Append("\r\n");
            Clipboard.SetText(text.ToString());
            Notify("log data copy to clipboard");
        }

        public override bool OnMsg(Msg? msg, MassiveMsg? massive)
        {
            if (msg != null)
                return false;
            if (massive == null)
                return true;
            if (massive.Opcode != 0xB404)
                return false;
            _list.Items.Clear();
            _bWaiting = false;
            if (massive.ReadByte() == 2)
            {
                Warning("query SMLog failed");
                return true;
            }
            int nCount = 0;
            _list.BeginUpdate();
            while (massive.ReadByte() != 0)
            {
                string user = Ansi.GetFixedString(massive.ReadBytes(128));
                byte byCategory = massive.ReadByte();
                string log = Ansi.GetFixedString(massive.ReadBytes(256));
                SqlTimestamp time = SqlTimestamp.Read(massive);
                Lists.AddRow(_list, null, user, CategoryName(byCategory), log, time);
                ++nCount;
            }
            _list.EndUpdate();
            if (nCount == 100)
                Warning("query SMLOG count is limited : ^2100");
            Notify($"^4{nCount}^0 log found");
            return true;
        }
    }

    // The game logs (dialog 102): character, item, quest and item by serial. 0x7203 {WORD
    // manager, WORD 0x4001, BYTE category, BYTE option, string character, string begin, string
    // end, string filter [, DWORD page size for serials]}; massive 0x8001.
    public sealed class GameLogPage : LogPage
    {
        private const byte CharacterLog = 1, ItemLog = 2, QuestLog = 3, SerialLog = 4;
        private const uint PageSize = 50;

        private static readonly (byte Id, string Text)[] s_characterOptions =
        [
            (0, "Create_n_Delete"), (1, "Login_n_Out"), (2, "Dead_or_Alive"), (3, "Level_or_EXP"), (4, "State Change"),
            (6, "Triangle JOB"), (7, "Guild"), (8, "Skill"), (13, "TrainingCamp"), (14, "SiegeFortress"),
            (9, "SMC Operation"), (18, "Event Skill Point"), (255, "All"),
        ];

        private static readonly (byte Id, string Text)[] s_itemOptions =
        [
            (0, "Inventory"), (23, "Avatar Inventory"), (1, "Drop_n_Pick"), (2, "Shop"), (3, "FleaMarket"),
            (13, "FleaMarket Network"), (4, "Exchange"), (5, "Gold"), (6, "Chest"), (7, "Cos"), (8, "Alchemy"),
            (9, "Premium Exp"), (16, "Query By Codename"), (17, "SMC Operation"), (12, "Guild Chest"), (18, "Gacha"),
            (19, "CompositeItem"), (20, "RestoredSoldItem"), (24, "ParamKeeperItem"), (25, "AvatarSpecialItem"),
            (26, "Socket"), (255, "All"),
        ];

        private static readonly string[] s_errors =
        [
            "unknown", "invalid operation", "cannot find target", "invalid req msg", "cannot find character",
            "db query failed", "invalid session id", "invalid overlap id",
        ];

        private readonly DateTimePicker _beginDate, _beginTime, _endDate, _endTime;
        private readonly Button _more, _query;
        private readonly ComboBox _shard, _category, _option;
        private readonly TextBox _character, _days, _filter;
        private readonly ListView _list;
        private ushort _wManagerId;
        private byte _byCategory, _byOption, _byColumnsCategory;
        private bool _bSerialFromMenu;
        private string _characterName = string.Empty, _end = string.Empty, _lastTime = string.Empty;

        public GameLogPage(SmcContext context) : base(context)
        {
            _beginDate = D.Date(this, 270, 7, 100, 15);
            _beginTime = D.Date(this, 370, 7, 66, 15, bTime: true);
            D.Label(this, "Begin", 248, 11, 19, 8);
            D.Label(this, "End", 439, 11, 13, 8);
            _endDate = D.Date(this, 456, 7, 100, 15);
            _endTime = D.Date(this, 556, 7, 63, 15, bTime: true);
            _more = D.Button(this, "Query More", 7, 292, 50, 14, (_, _) => OnMore());
            _more.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            _shard = D.Combo(this, 32, 7, 97, 188);
            D.Label(this, "Shard", 7, 9, 20, 8);
            D.Label(this, "CharName", 134, 9, 34, 8);
            _character = D.Edit(this, 169, 7, 73, 14);
            D.Label(this, "Category", 7, 26, 32, 8);
            _category = D.Combo(this, 40, 24, 109, 170);
            _query = D.Button(this, "New Query", 7, 38, 50, 14, (_, _) => OnQuery());
            _list = PluginUtil.Anchor(D.List(this, 7, 54, 612, 235));
            _list.AllowColumnReorder = true;
            _list.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                    OnListMenu(e.Location);
            };
            D.Button(this, "CopyToClipboard", 59, 38, 67, 14, (_, _) => CopyList(_list));
            D.Label(this, "QueryOption", 154, 26, 42, 8);
            _option = D.Combo(this, 197, 24, 134, 210);
            D.Label(this, "Lately", 388, 35, 20, 8);
            D.Label(this, "Days", 456, 35, 18, 8);
            D.Button(this, "Set Duration", 474, 33, 50, 14, (_, _) => OnSetDuration());
            _days = D.Edit(this, 412, 33, 40, 14);
            _days.Text = "1";
            D.Label(this, "Item CodeName", 173, 41, 52, 8);
            _filter = D.Edit(this, 226, 38, 105, 14);

            ShardCombo(_shard);
            Combo(_category, ("Character", CharacterLog), ("Item", ItemLog), ("Quest", QuestLog), ("Item by Serial", SerialLog));
            _category.SelectedIndex = -1;
            _more.Enabled = false;
            _option.Enabled = false;
            _filter.Enabled = false;
            _category.SelectedIndexChanged += (_, _) => OnCategoryChanged();
            _option.SelectedIndexChanged += (_, _) =>
                _filter.Enabled = Data(_category, (byte)0) == ItemLog && Data(_option, (byte)0) == 16;
        }

        private void OnCategoryChanged()
        {
            byte byCategory = Data(_category, (byte)0);
            if (byCategory == SerialLog)
                return;
            _option.Items.Clear();
            _option.Enabled = byCategory is CharacterLog or ItemLog;
            if (byCategory is CharacterLog or ItemLog)
                Combo(_option, [.. (byCategory == CharacterLog ? s_characterOptions : s_itemOptions).Select(o => (o.Text, (object)o.Id))]);
        }

        private void OnSetDuration()
        {
            int nDays = ServerConfig.Atol(_days.Text);
            if (nDays < 0)
            {
                Warning("please type days");
                return;
            }
            DateTime end = DateTime.Now;
            DateTime begin = end.AddDays(-nDays);
            _beginDate.Value = begin;
            _beginTime.Value = begin;
            _endDate.Value = end;
            _endTime.Value = end;
        }

        private void ResetColumns(byte byCategory)
        {
            if (byCategory == SerialLog)
                return;
            _list.Items.Clear();
            if (byCategory == _byColumnsCategory)
                return;
            _list.Columns.Clear();
            _byColumnsCategory = byCategory;
            if (byCategory == ItemLog)
            {
                ItemHistoryRow.InsertColumns(_list, false);
                return;
            }
            _list.Columns.Add("Event", 200);
            _list.Columns.Add("Description", 400);
            _list.Columns.Add("Position", 200);
            _list.Columns.Add("Time", 150);
        }

        private void OnQuery()
        {
            ushort wShard = Data(_shard, (ushort)0);
            byte byCategory = Data(_category, (byte)0);
            byte byOption = Data(_option, (byte)0);
            CertShard? shard = Arch.FindShard(wShard);
            string character = _character.Text;
            string filter = _filter.Text;
            string begin = PluginUtil.FormatDateTime(_beginDate, _beginTime);
            string end = PluginUtil.FormatDateTime(_endDate, _endTime);
            if ((byCategory == CharacterLog && byOption == 9) || (byCategory == ItemLog && byOption == 17))
                character = "SMC";
            if (wShard == 0 || shard == null || byCategory == 0 || character.Length == 0)
            {
                Warning("some input fields are wrong");
                return;
            }
            if (byCategory != SerialLog && Ansi.Encoding.GetByteCount(character) > 32)
            {
                Warning("character name is under 32 bytes");
                return;
            }
            if (byCategory == ItemLog && byOption == 16 && (filter.Length == 0 || Ansi.Encoding.GetByteCount(filter) > 128))
            {
                Warning("invalid codename specified");
                return;
            }
            if (byCategory == SerialLog)
            {
                if (character.Any(c => c is < '0' or > '9'))
                {
                    Warning("invalid serial number");
                    return;
                }
                filter = character;
                character = "SMC";
            }
            _wManagerId = shard.ManagerId;
            _byCategory = byCategory;
            _byOption = byOption;
            _characterName = character;
            _end = end;
            _lastTime = string.Empty;
            _bSerialFromMenu = false;
            SendQuery(begin, filter);
            ResetColumns(byCategory);
        }

        private void SendQuery(string begin, string filter)
        {
            Msg msg = new(SmcNet.MsgRelayToBody);
            msg.WriteUInt16(_wManagerId);
            msg.WriteUInt16(0x4001);
            msg.WriteByte(_byCategory);
            msg.WriteByte(_byOption);
            msg.WriteString(_characterName);
            msg.WriteString(begin);
            msg.WriteString(_end);
            msg.WriteString(filter);
            if (_byCategory == SerialLog)
                msg.WriteUInt32(PageSize);
            Net.SendMsg(msg);
            _query.Enabled = false;
            _more.Enabled = false;
        }

        private void OnMore()
        {
            if (_list.Items.Count != 0)
                SendQuery(_lastTime, string.Empty);
        }

        private void SendSerialQuery(string serial, string begin, string end, uint dwPageSize)
        {
            CertShard? shard = Arch.FindShard(Data(_shard, (ushort)0));
            if (shard == null)
                return;
            Msg msg = new(SmcNet.MsgRelayToBody);
            msg.WriteUInt16(shard.ManagerId);
            msg.WriteUInt16(0x4001);
            msg.WriteByte(SerialLog);
            msg.WriteByte(0);
            msg.WriteString("SMC");
            msg.WriteString(begin);
            msg.WriteString(end);
            msg.WriteString(serial);
            msg.WriteUInt32(dwPageSize);
            Net.SendMsg(msg);
        }

        // Item rows: "Show History by Serial" (30 rows of the period) and "Copy Serial To
        // Clipboard".
        private void OnListMenu(Point location)
        {
            if (_byColumnsCategory != ItemLog || _list.SelectedItems.Count == 0)
                return;
            string serial = _list.SelectedItems[0].SubItems[0].Text;
            ContextMenuStrip menu = new();
            menu.Items.Add("Show History by Serial", null, (_, _) =>
            {
                if (serial.Length == 0 || serial == "0")
                    return;
                if (_bSerialFromMenu)
                {
                    Notify("SMC already request serial history.");
                    return;
                }
                SendSerialQuery(serial, PluginUtil.FormatDateTime(_beginDate, _beginTime),
                                PluginUtil.FormatDateTime(_endDate, _endTime), 30);
                _bSerialFromMenu = true;
            });
            menu.Items.Add("Copy Serial To Clipboard", null, (_, _) =>
            {
                if (serial.Length != 0)
                    Clipboard.SetText(serial);
            });
            menu.Show(_list, location);
        }

        public override bool OnMsg(Msg? msg, MassiveMsg? massive)
        {
            if (msg != null || (massive != null && massive.Opcode != 0x8001))
                return false;
            if (massive != null)
                ReadReply(massive);
            return true;
        }

        private void ReadReply(MassiveMsg reply)
        {
            _query.Enabled = true;
            if (!_bSerialFromMenu)
                _more.Enabled = true;
            if (reply.ReadByte() == 2)
            {
                byte byError = reply.ReadByte();
                if (byError >= 2 && byError < 2 + s_errors.Length)
                    Fatal($"query error : ^2{s_errors[byError - 2]}");
                return;
            }
            byte byCategory = reply.ReadByte();
            reply.ReadByte();
            ushort wCount = reply.ReadUInt16();
            List<ItemHistoryRow> serialRows = [];
            _list.BeginUpdate();
            for (int i = 0; i < wCount; ++i)
            {
                if (byCategory is CharacterLog or QuestLog)
                {
                    SqlTimestamp time = SqlTimestamp.Read(reply);
                    byte byEvent = reply.ReadByte();
                    reply.ReadUInt32();
                    reply.ReadUInt32();
                    string position = PluginUtil.ReadString(reply);
                    string description = PluginUtil.ReadString(reply);
                    Lists.AddRow(_list, null, byEvent, description, position, time);
                }
                else if (byCategory is ItemLog or SerialLog)
                {
                    ItemHistoryRow row = ItemHistoryRow.Read(reply);
                    if (byCategory == ItemLog)
                        row.Append(_list);
                    else
                        serialRows.Add(row);
                }
            }
            _list.EndUpdate();
            if (wCount != 0)
                _lastTime = PluginUtil.ReadString(reply);
            if (!_bSerialFromMenu)
                _more.Enabled = wCount >= PageSize;
            if (byCategory == SerialLog)
            {
                if (serialRows.Count == 0)
                {
                    Notify("There are no Item History");
                    return;
                }
                using (ItemSerialHistoryForm dialog = new(serialRows))
                {
                    if (dialog.ShowDialog(this) == DialogResult.Retry)
                    {
                        SendSerialQuery(serialRows[^1].Serial.ToString(), string.Empty, string.Empty, 0);
                        _query.Enabled = false;
                    }
                }
                _bSerialFromMenu = false;
            }
            Notify($"^4{wCount}^0 records are queried, current log : ^4{_list.Items.Count}");
        }
    }

    // "Siege Log" (dialog 106): 0x7203 {WORD manager, WORD 0x400E, DWORD fortress, BYTE
    // category, string begin, string end}; massive 0x800E, 50 rows a page.
    public sealed class SiegeLogPage : LogPage
    {
        private readonly DateTimePicker _beginDate, _beginTime, _endDate, _endTime;
        private readonly ListView _list;
        private readonly ComboBox _shard, _fortress, _category;
        private readonly Button _more;
        private bool _bWaiting;
        private byte _byCategory;
        private string _end = string.Empty, _lastTime = string.Empty;

        public SiegeLogPage(SmcContext context) : base(context)
        {
            D.Button(this, "Query", 287, 27, 50, 14, (_, _) => OnQuery());
            _beginDate = D.Date(this, 287, 7, 61, 15);
            _beginTime = D.Date(this, 351, 7, 61, 15, bTime: true);
            D.Label(this, "Begin", 265, 11, 19, 8);
            D.Label(this, "End", 417, 11, 13, 8);
            _endDate = D.Date(this, 436, 7, 61, 15);
            _endTime = D.Date(this, 500, 7, 61, 15, bTime: true);
            D.Label(this, "FortressName", 129, 10, 48, 8);
            D.Button(this, "CopyToClipboard", 339, 27, 87, 14, (_, _) => CopyList(_list!));
            _list = PluginUtil.Anchor(D.List(this, 7, 45, 642, 297, ("Event", 200), ("Description", 400), ("Time", 150)));
            _list.AllowColumnReorder = true;
            _list.OwnerDraw = true;
            _list.DrawColumnHeader += (_, e) => e.DrawDefault = true;
            _list.DrawSubItem += (_, e) =>
            {
                e.DrawBackground();
                ColorText.Draw(e.Graphics, _list.Font, e.SubItem?.Text ?? string.Empty, e.Bounds.Location);
            };
            D.Label(this, "Shard", 7, 10, 20, 8);
            _shard = D.Combo(this, 43, 6, 80, 106);
            _more = D.Button(this, "Query More", 429, 27, 50, 14, (_, _) => SendQuery(_lastTime));
            _fortress = D.Combo(this, 179, 7, 80, 106);
            D.Label(this, "Category", 7, 30, 32, 8);
            _category = D.Combo(this, 43, 27, 161, 170);
            ShardCombo(_shard);
            PopulateFortresses();
            Combo(_category, ("Start And End", (byte)0), ("Result Defense And Offense", (byte)1),
                  ("Temporary Result Change Owner", (byte)2), ("Struct", (byte)3), ("Request", (byte)4), ("Forge Item", (byte)5),
                  ("Object", (byte)6), ("Success And Failed Add Reward", (byte)7), ("All", (byte)250));
            _more.Enabled = false;
        }

        // SR_GameRefData\SiegeFortress.txt: the fortresses in service (column 0), ID column 1,
        // name column 2.
        private void PopulateFortresses()
        {
            RefDataLineParser parser = new();
            if (!parser.Open("SR_GameRefData\\SiegeFortress.txt"))
            {
                Fatal("^2failed to load SR_GameRefData\\SiegeFortress.txt");
                return;
            }
            SortedDictionary<uint, string> fortresses = [];
            LineFields line = new();
            while (parser.Next(line))
            {
                if (ReferenceText.Atol(line[0]) != 0)
                    fortresses.TryAdd((uint)ReferenceText.Atol(line[1]), line[2]);
            }
            foreach ((uint dwId, string name) in fortresses)
                AddComboItem(_fortress, name, dwId);
            if (_fortress.Items.Count != 0)
                _fortress.SelectedIndex = 0;
        }

        private void OnQuery()
        {
            _more.Enabled = false;
            _list.Items.Clear();
            string begin = PluginUtil.FormatDateTime(_beginDate, _beginTime);
            _end = PluginUtil.FormatDateTime(_endDate, _endTime);
            _lastTime = string.Empty;
            _byCategory = Data(_category, (byte)0);
            SendQuery(begin);
        }

        private void SendQuery(string begin)
        {
            if (_bWaiting)
            {
                Warning("blocked. wait for response");
                return;
            }
            _more.Enabled = false;
            ushort wShard = Data(_shard, (ushort)0);
            uint dwFortress = Data(_fortress, 0u);
            CertShard? shard = wShard != 0 ? Arch.FindShard(wShard) : null;
            if (shard == null || dwFortress == 0)
            {
                Warning("please type siege fortress name or select shard");
                return;
            }
            Msg msg = new(SmcNet.MsgRelayToBody);
            msg.WriteUInt16(shard.ManagerId);
            msg.WriteUInt16(0x400E);
            msg.WriteUInt32(dwFortress);
            msg.WriteByte(_byCategory);
            msg.WriteString(begin);
            msg.WriteString(_end);
            Net.SendMsg(msg);
            _bWaiting = true;
        }

        public static (string Event, string Details) Describe(byte byEvent, int nData1, string source)
        {
            switch (byEvent)
            {
                case 1:
                    return ("Siege Start!", string.Empty);
                case 2:
                    return ("Siege End!", string.Empty);
                case 3:
                    return ("Result Change Owner!", nData1 is 1 or 2
                        ? $"{(nData1 == 1 ? "Defense" : "Offense")} Success! Guild Name : ^2{source}^0" : string.Empty);
                case 4:
                    return ("Result Change Temporary Owner", $"Temporary Fortress Occupy! Guild Name : ^2{source}^0");
                case 5:
                case 6:
                case 7:
                case 8:
                    return (new[] { "Add Struct", "Upgrade Struct", "Repair Struct", "Remove Struct" }[byEvent - 5],
                            $"Siege Struct Name : ^2{source}^0");
                case 9:
                case 0x10:
                    return (byEvent == 9 ? "Enroll Siege Request!" : "Cancel Siege Request!",
                            $"{(byEvent == 9 ? "Enroll" : "Cancel")} {(nData1 != 0 ? "Defense" : "Offense")} Siege Request! Guild Name : ^2{source}^0");
                case 0x11:
                case 0x13:
                    return (byEvent == 0x11 ? "Forge Siege Item" : "Collect Forge Siege Item",
                            $"Item Name : ^2{source}^0, Item Num : ^2{nData1}^0");
                case 0x12:
                    return ("Cancel Forge Siege Item", $"Item Name : ^2{source}^0");
                case 0x14:
                case 0x15:
                case 0x16:
                    return (new[] { "Add Siege Object", "Dead Siege Object", "Remove Siege Object" }[byEvent - 0x14],
                            $"Object Name : ^2{source}^0");
                case 0x17:
                case 0x18:
                    return (byEvent == 0x17 ? "Success to add reward" : "Failed to add reward", source);
                default:
                    return ($"Unknown Event Log [^2{byEvent}^0]", string.Empty);
            }
        }

        public override bool OnMsg(Msg? msg, MassiveMsg? massive)
        {
            if (msg != null || (massive != null && massive.Opcode != 0x800E))
                return false;
            if (massive == null)
                return true;
            _bWaiting = false;
            if (massive.ReadByte() == 2)
            {
                Warning("query SiegeLog failed");
                return true;
            }
            massive.ReadByte();
            ushort wCount = massive.ReadUInt16();
            _list.BeginUpdate();
            for (int i = 0; i < wCount; ++i)
            {
                massive.ReadUInt32();
                SqlTimestamp time = SqlTimestamp.Read(massive);
                byte byEvent = massive.ReadByte();
                massive.ReadUInt32();
                int nData1 = massive.ReadInt32();
                massive.ReadInt32();
                string description = PluginUtil.ReadString(massive);
                (string evt, string details) = Describe(byEvent, nData1, description);
                Lists.AddRow(_list, null, evt, details, time);
            }
            _list.EndUpdate();
            if (wCount != 0)
                _lastTime = PluginUtil.ReadString(massive);
            _more.Enabled = wCount >= 50;
            Notify($"^2{(sbyte)wCount}^0 log found");
            return true;
        }
    }

    // "ServerEvent Log" (dialog 107): 0x7203 {WORD manager, WORD 0x4018, DWORD after id,
    // DWORD event, BYTE category, string begin, string end}; massive 0x8018, 50 rows a page. A
    // request without answer blocks the next one for 5 s.
    public sealed class ServerEventLogPage : LogPage
    {
        private static readonly string[] s_types = ["UnknownLogType", "Start!", "End!", "Completion", "Reward"];

        private readonly DateTimePicker _beginDate, _beginTime, _endDate, _endTime;
        private readonly ListView _list;
        private readonly ComboBox _shard, _event, _category;
        private readonly Button _more;
        private bool _bWaiting;
        private long _sentAt;
        private uint _dwLastId, _dwEventId;
        private ushort _wShardId;
        private byte _byCategory;
        private string _end = string.Empty, _lastTime = string.Empty;

        public ServerEventLogPage(SmcContext context) : base(context)
        {
            D.Button(this, "Query", 299, 26, 50, 14, (_, _) => OnQuery());
            D.Button(this, "CopyToClipboard", 353, 26, 65, 14, (_, _) => CopyList(_list!));
            D.Label(this, "Shard", 7, 9, 22, 8);
            _shard = D.Combo(this, 41, 6, 120, 184);
            D.Label(this, "ServerEventName", 173, 9, 62, 9);
            _event = D.Combo(this, 242, 6, 140, 184);
            D.Label(this, "Category", 391, 9, 33, 9);
            _category = D.Combo(this, 425, 6, 119, 87);
            D.Label(this, "Begin", 7, 28, 22, 8);
            _beginDate = D.Date(this, 27, 26, 54, 13);
            _beginTime = D.Date(this, 81, 27, 63, 13, bTime: true);
            D.Label(this, "End", 152, 29, 13, 12);
            _endDate = D.Date(this, 165, 26, 55, 13);
            _endTime = D.Date(this, 221, 26, 62, 13, bTime: true);
            _list = PluginUtil.Anchor(D.List(this, 7, 45, 545, 207, ("ID", 100), ("Time", 200), ("ServerEventID", 200),
                                             ("LogType", 200), ("Description", 400)));
            _list.AllowColumnReorder = true;
            _more = D.Button(this, "Query More", 423, 26, 49, 14, (_, _) => SendQuery(_dwLastId, _lastTime));
            ShardCombo(_shard);
            if (!PopulateEvents())
            {
                Fatal("CGameRefData::GetInstance NULL!!! at the ServerEventLog");
                throw new InvalidOperationException("SR_GameRefData\\RefServerEventID.txt");
            }
            Combo(_category, ("Start And End", (byte)0), ("Completion", (byte)1), ("Reward", (byte)2), ("All", (byte)255));
            _more.Enabled = false;
        }

        // The event IDs of RefServerEventID.txt, named SN_SERVER_EVENT_MISSION_<id>.
        private bool PopulateEvents()
        {
            RefDataParser parser = new();
            if (!parser.Open("SR_GameRefData\\RefServerEventID.txt"))
                return false;
            SortedSet<uint> events = [];
            while (parser.Next(out string id))
                events.Add((uint)ReferenceText.Atol(id));
            Dictionary<string, string> text = new(StringComparer.Ordinal);
            ReferenceText.Load("SR_GameRefData\\TextDataName.txt", text);
            ReferenceText.Load("SR_GameRefData\\TextUISystem.txt", text);
            ReferenceText.Load("SR_GameRefData\\TextQuest.txt", text);
            foreach (uint dwId in events)
                AddComboItem(_event, ReferenceText.Find(text, $"SN_SERVER_EVENT_MISSION_{(int)dwId}"), dwId);
            if (_event.Items.Count != 0)
                _event.SelectedIndex = 0;
            return true;
        }

        private void OnQuery()
        {
            _more.Enabled = false;
            _list.Items.Clear();
            string begin = PluginUtil.FormatDateTime(_beginDate, _beginTime);
            _end = PluginUtil.FormatDateTime(_endDate, _endTime);
            _byCategory = Data(_category, (byte)0);
            if (!_bWaiting || Environment.TickCount64 - _sentAt >= 5000)
            {
                _wShardId = Data(_shard, (ushort)0);
                _dwEventId = (ushort)Data(_event, 0u);
            }
            SendQuery(0, begin);
        }

        private void SendQuery(uint dwAfterId, string begin)
        {
            long qwElapsed = Environment.TickCount64 - _sentAt;
            if (_bWaiting && qwElapsed < 5000)
            {
                Warning($"blocked. wait for response or timeout[{-(int)qwElapsed - 120}]");
                return;
            }
            _bWaiting = false;
            _more.Enabled = false;
            if (_dwEventId == 0 || _wShardId == 0)
            {
                Warning("please type Server Event Name or select shard");
                return;
            }
            CertShard? shard = Arch.FindShard(_wShardId);
            ServerBody? manager = shard != null ? Arch.FindServerBody(shard.ManagerId) : null;
            if (manager == null)
            {
                Fatal($"Not found Shard[{_wShardId}]");
                return;
            }
            if (manager.State != 4 && manager.State != SmcArchitecture.BodyStateRunning)
            {
                Warning($"plz launch ShardManager[{shard!.ManagerId}]");
                return;
            }
            Msg msg = new(SmcNet.MsgRelayToBody);
            msg.WriteUInt16(shard!.ManagerId);
            msg.WriteUInt16(0x4018);
            msg.WriteUInt32(dwAfterId);
            msg.WriteUInt32(_dwEventId);
            msg.WriteByte(_byCategory);
            msg.WriteString(begin);
            msg.WriteString(_end);
            Net.SendMsg(msg);
            _bWaiting = true;
            _sentAt = Environment.TickCount64;
        }

        public override bool OnMsg(Msg? msg, MassiveMsg? massive)
        {
            if (msg != null || (massive != null && massive.Opcode != 0x8018))
                return false;
            if (massive == null)
                return true;
            _bWaiting = false;
            if (massive.ReadByte() == 2)
            {
                Warning("query ServerEventLog failed");
                return true;
            }
            massive.ReadByte();
            byte byCount = massive.ReadByte();
            _list.BeginUpdate();
            for (int i = 0; i < byCount; ++i)
            {
                _dwLastId = massive.ReadUInt32();
                SqlTimestamp time = SqlTimestamp.Read(massive);
                // A DWORD, as the ShardManager writes it (the original read a BYTE and misread every
                // row after the first; fixed as in the C++ OpenVSRO, 0914499c).
                uint dwEventId = massive.ReadUInt32();
                byte byType = massive.ReadByte();
                string description = PluginUtil.ReadString(massive);
                Lists.AddRow(_list, null, (int)_dwLastId, time, (int)dwEventId, s_types[byType < s_types.Length ? byType : 0], description);
            }
            _list.EndUpdate();
            if (byCount != 0)
                _lastTime = PluginUtil.ReadString(massive);
            _more.Enabled = byCount >= 50;
            Notify($"^2{byCount}^0 log found");
            return true;
        }
    }
}
