using System.Buffers.Binary;
using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// The mail of the punishment page: the sender, blind copies and templates of
// SMC_Punishment.cfg in the console's folder:
//   Email_Originator "<address>"
//   Email_Recipient_BlindCopy { "<address>" ... }
//   Email_Template { <name> { subject "<subject>" text "<file>" } ... }
// The text of a template may hold <!USERID>, <!BLOCK_START_TIME> and <!BLOCK_END_TIME>.
public sealed class PunishmentMail : IDisposable
{
    public sealed record Template(string Name, string Subject, string Text)
    {
        public override string ToString() => Name;
    }

    private readonly MailSender _sender = new();
    public List<string> BlindCopies { get; } = [];
    public List<Template> Templates { get; } = [];
    public string Originator { get; private set; } = string.Empty;

    public void Load(string directory)
    {
        if (!_sender.Load(directory, "sending email is disabled"))
            return;
        byte[] text;
        try
        {
            text = File.ReadAllBytes(Path.Combine(directory, "SMC_Punishment.cfg"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SmcLog.Write(SmcLog.Fatal, "cannot open SMC_Punishment.cfg : sending email is disabled");
            return;
        }
        if (!Parse(text, directory))
        {
            SmcLog.Write(SmcLog.Fatal, "email template parsing error");
            Release();
        }
    }

    // False on a parsing error (the templates read so far stay for Release to drop).
    public bool Parse(byte[] text, string directory)
    {
        ServerConfig.Tokenizer t = new(text);
        int p = 0;
        bool Next(out string token)
        {
            p = t.Next(p, out token);
            return p >= 0;
        }

        if (!Next(out string token))
            return true;
        for (;;)
        {
            if (Ansi.EqualsNoCase(token, "Email_Originator"))
            {
                if (!Next(out token))
                    return false;
                Originator = token;
            }
            else if (Ansi.EqualsNoCase(token, "Email_Recipient_BlindCopy"))
            {
                if (!Next(out token) || !Ansi.EqualsNoCase(token, "{"))
                    return false;
                while (Next(out token) && !Ansi.EqualsNoCase(token, "}"))
                    BlindCopies.Add(token);
            }
            else if (Ansi.EqualsNoCase(token, "Email_Template"))
            {
                if (!Next(out token) || !Ansi.EqualsNoCase(token, "{"))
                    return false;
                while (Next(out token) && !Ansi.EqualsNoCase(token, "}"))
                {
                    string name = token;
                    string subject = string.Empty;
                    string body = string.Empty;
                    if (!Next(out token) || !Ansi.EqualsNoCase(token, "{"))
                        return false;
                    if (Next(out token))
                    {
                        while (!Ansi.EqualsNoCase(token, "}"))
                        {
                            if (Ansi.EqualsNoCase(token, "subject"))
                            {
                                if (!Next(out token))
                                    return false;
                                subject = token;
                            }
                            else if (Ansi.EqualsNoCase(token, "text"))
                            {
                                if (!Next(out token))
                                    return false;
                                try
                                {
                                    body = Ansi.Encoding.GetString(File.ReadAllBytes(Path.Combine(directory, token)));
                                }
                                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                                {
                                    SmcLog.Write(SmcLog.Fatal, $"cannot read text file : {token}");
                                    return false;
                                }
                            }
                            if (!Next(out token))
                                break;
                        }
                    }
                    Templates.Add(new Template(name, subject, body));
                }
            }
            if (!Next(out token))
                return true;
        }
    }

    public void Release()
    {
        BlindCopies.Clear();
        Templates.Clear();
        _sender.Dispose();
    }

    // The template's text with the fields replaced, to the recipient with the sender and the
    // blind copies of the file.
    public void Send(Template template, string userId, string blockStart, string recipient, string blockEnd)
    {
        string text = template.Text.Replace("<!USERID>", userId).Replace("<!BLOCK_START_TIME>", blockStart)
                                   .Replace("<!BLOCK_END_TIME>", blockEnd);
        _sender.Send(Originator, recipient, string.Join(';', BlindCopies), template.Subject, text);
    }

    public void Dispose() => Release();
}

// SR_UserPunishment (SMPlugins\SR_UserPunishment.dll): "UserList" queries the accounts of the
// account DB (_ViewContentUser: by ID, blocked, block expired; 0x7405, massive 0xB406);
// "Punishment" (with the permission "Punishment") shows an account's punishments (0x7407,
// massive 0xB407), registers or updates one (massive 0x7408, 0xB408) and mails the account.
public sealed class SRUserPunishment : PluginPage
{
    public static readonly string[] TypeNames = ["block login", "block login for inspection", "block p2p trade", "block chat"];

    public static string TypeName(byte byType) => byType is >= 1 and <= 4 ? TypeNames[byType - 1] : string.Empty;

    private readonly UserListPage _userList;
    private readonly PunishmentPage? _punishment;

    public override string Name => "SR_UserPunishment";

    public SRUserPunishment(SmcContext context) : base(context)
    {
        TabControl tabs = new() { Dock = DockStyle.Fill };
        Controls.Add(tabs);
        _userList = new UserListPage(context) { Dock = DockStyle.Fill };
        TabPage list = new("UserList");
        list.Controls.Add(_userList);
        tabs.TabPages.Add(list);
        if (Arch.HasPermission("Punishment"))
        {
            _punishment = new PunishmentPage(context) { Dock = DockStyle.Fill };
            TabPage punishment = new("Punishment");
            punishment.Controls.Add(_punishment);
            tabs.TabPages.Add(punishment);
        }
    }

    public override bool OnMsg(Msg? msg, MassiveMsg? massive) =>
        _userList.OnMsg(msg, massive) || (_punishment != null && Arch.HasPermission("Punishment") && _punishment.OnMsg(msg, massive));

    // A row of _ViewContentUser (0xA5 bytes).
    public sealed class ContentAccount
    {
        public uint JID;
        public string UserId = string.Empty;
        public byte BlockType;
        public SqlTimestamp Begin, End;

        public static ContentAccount Read(byte[] r) => new()
        {
            JID = BinaryPrimitives.ReadUInt32LittleEndian(r),
            UserId = Ansi.GetFixedString(r.AsSpan(4, 128)),
            BlockType = r[0x84],
            Begin = SqlTimestamp.Read(r.AsSpan(0x85)),
            End = SqlTimestamp.Read(r.AsSpan(0x95)),
        };
    }

    // "UserList" (IDD_USERLIST, 482 x 294).
    public sealed class UserListPage : PluginPage
    {
        private readonly TextBox _userId;
        private readonly Button _query, _queryBlocked, _queryExpired;
        private readonly ListView _list;
        private readonly List<ContentAccount> _accounts = [];
        private byte _byQuery;

        public override string Name => "UserList";

        public UserListPage(SmcContext context) : base(context)
        {
            RegisterMassiveHandler(0xB406, OnQueryAccountAck);
            _userId = D.Edit(this, 35, 7, 115, 14);
            D.Label(this, "UserID", 7, 9, 26, 8);
            _query = D.Button(this, "Query", 152, 7, 50, 14, (_, _) => OnQuery());
            _list = PluginUtil.Anchor(D.List(this, 7, 25, 468, 246, ("Status", 60), ("UserJID", 60), ("UserID", 150), ("BlockType", 100),
                                             ("timeBegin", 250), ("timeEnd", 250)));
            _list.GridLines = false;
            _list.MultiSelect = true;
            _queryBlocked = D.Button(this, "Query Blocked User", 204, 7, 72, 14, (_, _) => SendQuery(2));
            D.Button(this, "CopyToClipboard", 403, 7, 72, 14, (_, _) => CopyToClipboard(0));
            _queryExpired = D.Button(this, "Query Block Expired User", 279, 7, 91, 14, (_, _) => SendQuery(3));
            Button more = D.Button(this, "Query More", 7, 273, 50, 14);
            more.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            more.Enabled = false;   // never enabled
            _list.ColumnClick += (_, e) =>
            {
                _list.ListViewItemSorter = new Comparison(e.Column);
                _list.Sort();
            };
            _list.MouseUp += (_, e) =>
            {
                if (e.Button != MouseButtons.Right)
                    return;
                ContextMenuStrip menu = new();
                menu.Items.Add("Copy SelectedItem (All Field) To Clipboard", null, (_, _) => CopyToClipboard(1));
                menu.Items.Add("Copy SelectedItem (UserID) To Clipboard", null, (_, _) => CopyToClipboard(2));
                menu.Show(_list, e.Location);
            };
        }

        // Sorts by JID (1), user ID (2), block type (3), the times (4, 5).
        private sealed class Comparison(int nColumn) : System.Collections.IComparer
        {
            public int Compare(object? x, object? y)
            {
                if ((x as ListViewItem)?.Tag is not ContentAccount a || (y as ListViewItem)?.Tag is not ContentAccount b)
                    return 0;
                return nColumn switch
                {
                    1 => a.JID.CompareTo(b.JID),
                    2 => string.CompareOrdinal(a.UserId, b.UserId),
                    3 => a.BlockType.CompareTo(b.BlockType),
                    4 => a.Begin.ToDateTime().CompareTo(b.Begin.ToDateTime()),
                    5 => a.End.ToDateTime().CompareTo(b.End.ToDateTime()),
                    _ => 0,
                };
            }
        }

        private void EnableQueries(bool bEnable)
        {
            _userId.Enabled = bEnable;
            _query.Enabled = bEnable;
            _queryBlocked.Enabled = bEnable;
            _queryExpired.Enabled = bEnable;
        }

        private void SendQuery(byte byQuery)
        {
            EnableQueries(false);
            Msg msg = new(0x7405);
            msg.WriteByte(byQuery);
            Net.SendMsg(msg);
            _byQuery = byQuery;
        }

        private void OnQuery()
        {
            string userId = _userId.Text;
            if (userId.Length == 0)
            {
                Warning("pleaze type query string");
                return;
            }
            if (Ansi.Encoding.GetByteCount(userId) > 128)
            {
                Warning("user id is under 128 bytes");
                return;
            }
            EnableQueries(false);
            Msg msg = new(0x7405);
            msg.WriteByte(1);
            msg.WriteString(userId);
            Net.SendMsg(msg);
            _byQuery = 1;
        }

        private string Status(ContentAccount account, bool bClipboard) =>
            account.BlockType == 0 ? (bClipboard ? "Normal\t" : "normal")
            : _byQuery == 3 ? (bClipboard ? "expired\t" : "expired")
            : bClipboard ? "blocked\t" : "blocked";

        private void OnQueryAccountAck(MassiveMsg msg)
        {
            EnableQueries(true);
            if (msg.ReadByte() != 1)
            {
                Warning("query content user account failed..");
                return;
            }
            _accounts.Clear();
            _list.BeginUpdate();
            _list.Items.Clear();
            while (msg.ReadByte() != 0)
            {
                ContentAccount account = ContentAccount.Read(msg.ReadBytes(0xA5));
                _accounts.Add(account);
                if (account.BlockType != 0)
                {
                    Lists.AddRow(_list, account, Status(account, false), (int)account.JID, account.UserId, TypeName(account.BlockType),
                                 account.Begin.ToDateTime().ToString("G"), account.End.ToDateTime().ToString("G"));
                }
                else
                {
                    Lists.AddRow(_list, account, Status(account, false), (int)account.JID, account.UserId);
                }
            }
            _list.EndUpdate();
            Notify($"^2{_accounts.Count}^0 user queried");
            if (_accounts.Count == 100)
                Warning("query result is limited to 100");
        }

        private void AppendLine(StringBuilder text, ContentAccount account)
        {
            text.Append(Status(account, true)).Append((int)account.JID).Append('\t').Append(account.UserId).Append('\t');
            if (account.BlockType != 0)
                text.Append(TypeName(account.BlockType)).Append('\t').Append(account.Begin).Append('\t').Append(account.End);
            else
                text.Append("\t\t");
            text.Append("\r\n");
        }

        // 0 all accounts (with a header line), 1 the selected ones (with the header), 2 the
        // user IDs of the selected ones.
        private void CopyToClipboard(int nMode)
        {
            StringBuilder text = new();
            const string header = "Status\tUserJID\tUserID\tBlockType\ttimeBegin\ttimeEnd\r\n";
            IEnumerable<ContentAccount> selected = _list.SelectedItems.Cast<ListViewItem>().Select(i => (ContentAccount)i.Tag!);
            if (nMode == 0)
            {
                text.Append(header);
                foreach (ContentAccount account in _accounts)
                    AppendLine(text, account);
            }
            else if (nMode == 1)
            {
                text.Append(header);
                foreach (ContentAccount account in selected)
                    AppendLine(text, account);
            }
            else
            {
                foreach (ContentAccount account in selected)
                    text.Append(account.UserId).Append("\r\n");
            }
            if (text.Length != 0)
                Clipboard.SetText(text.ToString());
        }
    }

    // A _Punishment row (0x84C bytes).
    public sealed class PunishmentRow
    {
        public uint SerialNo, UserJID;
        public byte Type, Status;
        public string Executor = string.Empty, CharName = string.Empty, CharInfo = string.Empty, PosInfo = string.Empty,
                      Guide = string.Empty, Description = string.Empty;
        public ushort ShardId;
        public SqlTimestamp RaiseTime, BlockStartTime, BlockEndTime, PunishTime;

        public const int Size = 0x84C;

        public static PunishmentRow Read(byte[] r) => new()
        {
            SerialNo = BinaryPrimitives.ReadUInt32LittleEndian(r),
            UserJID = BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(4)),
            Type = r[8],
            Executor = Ansi.GetFixedString(r.AsSpan(9, 128)),
            ShardId = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(0x89)),
            CharName = Ansi.GetFixedString(r.AsSpan(0x8B, 64)),
            CharInfo = Ansi.GetFixedString(r.AsSpan(0xCB, 256)),
            PosInfo = Ansi.GetFixedString(r.AsSpan(0x1CB, 64)),
            Guide = Ansi.GetFixedString(r.AsSpan(0x20B, 512)),
            Description = Ansi.GetFixedString(r.AsSpan(0x40B, 1024)),
            RaiseTime = SqlTimestamp.Read(r.AsSpan(0x80B)),
            BlockStartTime = SqlTimestamp.Read(r.AsSpan(0x81B)),
            BlockEndTime = SqlTimestamp.Read(r.AsSpan(0x82B)),
            PunishTime = SqlTimestamp.Read(r.AsSpan(0x83B)),
            Status = r[0x84B],
        };

        public string StatusText => Status switch
        {
            0 => "executing",
            1 => "deleted for update",
            2 => "updated",
            4 => "expired",
            _ => $"invalid status!!! [{Status}]",
        };
    }

    // "Punishment" (IDD_PUNISHMENT, 528 x 465). Every second the executor (the logged-in
    // user) and the sentence time (now) are refreshed.
    public sealed class PunishmentPage : PluginPage
    {
        private const int StateInitial = 0, StateQuerying = 1, StateQueryOk = 2, StateQueryFailed = 3, StateNew = 4,
                          StateRegistering = 5, StateRegistered = 6, StateRegisterFailed = 7, StateUpdating = 8, StateUpdated = 9,
                          StateUpdateFailed = 10, StateEdit = 11, StateView = 12, StateNoRow = 13, StateInvalidJob = 14;

        private static readonly string[] s_jobTexts = ["register", "update", "db error", "user already blocked", "invalid serialno", "invalid job"];

        private readonly TextBox _userId, _charName, _charInfo, _position, _description, _guide, _days, _hours;
        private readonly ComboBox _type, _shard, _mailTemplate;
        private readonly ListView _log;
        private readonly Label _executor, _userJid, _serialNo, _name, _telP, _tel, _mobile, _email;
        private readonly DateTimePicker _punishDate, _punishTime, _beginDate, _beginTime, _endDate, _endTime, _raiseDate, _raiseTime;
        private readonly Button _new, _register, _update, _sendMail, _setDuration, _setInfinite;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
        private readonly PunishmentMail _mail = new();
        private readonly List<PunishmentRow> _rows = [];
        private string _lastUserId = string.Empty;
        private bool _bNew;

        public override string Name => "Punishment";

        public PunishmentPage(SmcContext context) : base(context)
        {
            RegisterMassiveHandler(0xB407, OnQueryPunishmentAck);
            RegisterHandler(0xB408, OnPunishmentJobAck);

            _userId = D.Edit(this, 33, 7, 109, 12);
            D.Button(this, "Query", 215, 7, 50, 12, (_, _) => OnQuery());
            _type = D.Combo(this, 83, 94, 167, 177);
            _shard = D.Combo(this, 84, 185, 111, 184);
            _charName = D.Edit(this, 84, 199, 111, 14);
            _charInfo = D.Edit(this, 84, 215, 425, 22, bMultiline: true);
            _position = D.Edit(this, 84, 240, 196, 14);
            _description = D.Edit(this, 84, 287, 426, 47, bMultiline: true);
            _log = PluginUtil.Anchor(D.List(this, 7, 349, 514, 109, ("Status", 150), ("SerialNo", 60), ("Type", 100), ("Executor", 50),
                ("Shard", 30), ("CharName", 50), ("CharInfo", 100), ("Guide", 250), ("Description", 150), ("RaiseTime", 150),
                ("BlockStartTime", 150), ("BlockEndTime", 150), ("PunishTime", 150)));
            _log.GridLines = false;
            _log.SelectedIndexChanged += (_, _) => OnSelectPunishment();
            D.Label(this, "UserID", 7, 9, 24, 8);
            D.Label(this, "Punish Log", 7, 338, 38, 8);
            D.Label(this, "UserJID", 12, 36, 28, 8);
            D.Label(this, "Punishment SerialNo", 13, 81, 68, 8);
            D.Label(this, "Punishment Type", 14, 95, 58, 8);
            D.Label(this, "Executor", 14, 110, 32, 8);
            D.Label(this, "Shard", 13, 188, 20, 8);
            D.Label(this, "CharName", 13, 202, 36, 8);
            D.Label(this, "Additional Char Info", 13, 218, 68, 8);
            D.Label(this, "Position", 13, 243, 28, 8);
            D.Label(this, "Guide For Web", 14, 273, 65, 9);
            D.Label(this, "Raised Time", 13, 259, 42, 8);
            D.Label(this, "Punish Begin Time", 14, 144, 62, 8);
            D.Label(this, "Punish End Time", 14, 157, 56, 8);
            D.Label(this, "Sentenced Time", 13, 124, 55, 8);
            _executor = D.Label(this, string.Empty, 83, 109, 167, 11);
            _userJid = D.Label(this, string.Empty, 42, 34, 49, 11);
            _register = D.Button(this, "Register", 363, 81, 50, 14, (_, _) => OnRegister());
            _update = D.Button(this, "Update", 437, 81, 50, 14, (_, _) => OnUpdate());
            _serialNo = D.Label(this, string.Empty, 84, 80, 49, 11);
            _new = D.Button(this, "New", 285, 81, 50, 14, (_, _) => OnNew());
            D.Label(this, "===>", 341, 84, 17, 8);
            D.Label(this, "===>", 417, 83, 17, 8);
            _punishDate = D.Date(this, 83, 122, 100, 11);
            _punishTime = D.Date(this, 185, 122, 100, 11, bTime: true);
            _beginDate = D.Date(this, 83, 142, 100, 11);
            _beginTime = D.Date(this, 185, 142, 100, 11, bTime: true);
            _endDate = D.Date(this, 83, 156, 100, 11);
            _endTime = D.Date(this, 185, 156, 100, 11, bTime: true);
            _raiseDate = D.Date(this, 84, 257, 100, 11);
            _raiseDate.Format = DateTimePickerFormat.Long;
            _raiseTime = D.Date(this, 186, 257, 100, 11, bTime: true);
            _guide = D.Edit(this, 84, 270, 425, 14);
            D.Label(this, "Description", 14, 290, 40, 8);
            D.Label(this, "Name", 98, 35, 21, 8);
            D.Label(this, "TelP", 184, 35, 16, 8);
            D.Label(this, "Tel", 292, 35, 10, 8);
            D.Label(this, "Mobile", 12, 52, 23, 8);
            D.Label(this, "Email", 137, 52, 19, 8);
            _sendMail = D.Button(this, "Send EMail", 442, 49, 50, 14, (_, _) => OnSendMail());
            _name = D.Label(this, string.Empty, 121, 34, 54, 11);
            _telP = D.Label(this, string.Empty, 201, 34, 81, 11);
            _tel = D.Label(this, string.Empty, 302, 34, 79, 11);
            _mobile = D.Label(this, string.Empty, 37, 51, 93, 11);
            _email = D.Label(this, string.Empty, 157, 51, 93, 11);
            _mailTemplate = D.Combo(this, 289, 50, 148, 153);
            D.Label(this, "Template", 257, 52, 32, 8);
            _days = D.Edit(this, 300, 129, 30, 14);
            D.Label(this, "Days", 334, 132, 18, 8);
            _setDuration = D.Button(this, "Set Duration", 366, 129, 69, 14, (_, _) => OnSetDuration());
            _hours = D.Edit(this, 300, 146, 30, 14);
            D.Label(this, "Hours", 334, 148, 22, 8);
            _setInfinite = D.Button(this, "Set Infinite Duration", 366, 147, 69, 14, (_, _) => OnSetInfiniteDuration());
            foreach (Label label in new[] { _executor, _userJid, _serialNo, _name, _telP, _tel, _mobile, _email })
                label.BorderStyle = BorderStyle.Fixed3D;
            foreach ((string text, int x, int y, int cx, int cy) in new[]
                     {
                         ("Punishment Info", 7, 68, 514, 107), ("Accident Description", 7, 176, 514, 162),
                         ("UserInfo", 7, 24, 514, 42), ("Set By Duration", 292, 117, 151, 50),
                     })
            {
                D.Group(this, text, x, y, cx, cy).SendToBack();
            }

            foreach (CertShard shard in Arch.Shards)
                AddComboItem(_shard, shard.Name, shard);
            for (byte byType = 1; byType <= 4; ++byType)
                AddComboItem(_type, TypeName(byType), byType);
            ClearPunishments();
            SetState(StateInitial);
            _mail.Load(Setting.CurrentDir);
            foreach (PunishmentMail.Template template in _mail.Templates)
                AddComboItem(_mailTemplate, template.Name, template);
            _timer.Tick += (_, _) =>
            {
                _executor.Text = Setting.UserId;
                DateTime now = DateTime.Now;
                _punishDate.Value = now;
                _punishTime.Value = now;
            };
            _timer.Start();
        }

        private void OnQuery()
        {
            string userId = _userId.Text;
            if (userId.Length == 0)
            {
                Warning("please type user id");
                return;
            }
            if (Ansi.Encoding.GetByteCount(userId) > 128)
            {
                Warning("user id is under 128 bytes");
                return;
            }
            ClearPunishments();
            _lastUserId = userId;
            Msg msg = new(0x7407);
            msg.WriteString(userId);
            Net.SendMsg(msg);
            SetState(StateQuerying);
        }

        // {BYTE result; 1: DWORD JID (-1: no account); 5 strings, (BYTE 1, row)..., BYTE 0}.
        private void OnQueryPunishmentAck(MassiveMsg msg)
        {
            if (msg.ReadByte() != 1)
            {
                Warning("query punishment failed..");
                SetState(StateQueryFailed);
                return;
            }
            uint dwJID = msg.ReadUInt32();
            if (dwJID == 0xFFFFFFFF)
            {
                Warning("cannot find user");
                _userJid.Text = string.Empty;
                SetState(StateQueryFailed);
                return;
            }
            _name.Text = PluginUtil.ReadString(msg);
            _telP.Text = PluginUtil.ReadString(msg);
            _tel.Text = PluginUtil.ReadString(msg);
            _mobile.Text = PluginUtil.ReadString(msg);
            _email.Text = PluginUtil.ReadString(msg);
            _userJid.Text = ((int)dwJID).ToString();
            SetState(StateQueryOk);
            _log.BeginUpdate();
            while (msg.ReadByte() != 0)
            {
                PunishmentRow row = PunishmentRow.Read(msg.ReadBytes(PunishmentRow.Size));
                _rows.Add(row);
                Lists.AddRow(_log, row, row.StatusText, (int)row.SerialNo, TypeName(row.Type), row.Executor,
                             Arch.FindShard(row.ShardId)?.Name ?? string.Empty, row.CharName, row.CharInfo, row.Guide,
                             row.Description, row.RaiseTime, row.BlockStartTime, row.BlockEndTime, row.PunishTime);
            }
            _log.EndUpdate();
        }

        private void ClearPunishments()
        {
            _lastUserId = string.Empty;
            _rows.Clear();
            _log.Items.Clear();
            _userJid.Text = string.Empty;
            ClearFields();
        }

        private void ClearFields()
        {
            _serialNo.Text = string.Empty;
            _executor.Text = string.Empty;
            _shard.SelectedIndex = _shard.Items.Count != 0 ? 0 : -1;
            _type.SelectedIndex = 0;
            foreach (Control control in new Control[] { _charName, _charInfo, _position, _guide, _description, _name, _telP, _tel, _mobile, _email })
                control.Text = string.Empty;
            _days.Text = "0";
            _hours.Text = "0";
            OnSetDuration();
        }

        private static void SetPickers(DateTimePicker date, DateTimePicker time, DateTime value)
        {
            if (value < DateTimePicker.MinimumDateTime || value > DateTimePicker.MaximumDateTime)
                return;
            date.Value = value;
            time.Value = value;
        }

        private void ShowPunishment(PunishmentRow row)
        {
            _serialNo.Text = ((int)row.SerialNo).ToString();
            _executor.Text = row.Executor;
            SetPickers(_punishDate, _punishTime, row.PunishTime.ToDateTime());
            SetPickers(_beginDate, _beginTime, row.BlockStartTime.ToDateTime());
            SetPickers(_endDate, _endTime, row.BlockEndTime.ToDateTime());
            SelectExact(_type, TypeName(row.Type));
            CertShard? shard = Arch.FindShard(row.ShardId);
            if (shard == null || !SelectExact(_shard, shard.Name))
                _shard.SelectedIndex = -1;
            _charName.Text = row.CharName;
            _charInfo.Text = row.CharInfo;
            _position.Text = row.PosInfo;
            _guide.Text = row.Guide;
            _description.Text = row.Description;
            SetPickers(_raiseDate, _raiseTime, row.RaiseTime.ToDateTime());
        }

        private void SetState(int nState)
        {
            bool bRegister = nState == StateNew;
            bool bUpdate = nState == StateEdit;
            bool bFields = nState is StateNew or StateEdit;
            bool bNew = bFields || nState is StateQueryOk or StateRegistered or StateRegisterFailed or StateUpdated or StateUpdateFailed
                                            or StateView or StateNoRow;
            _new.Enabled = bNew;
            _register.Enabled = bRegister;
            _update.Enabled = bUpdate;
            _mailTemplate.Enabled = bNew;
            _sendMail.Enabled = bNew;
            foreach (Control control in new Control[]
                     {
                         _executor, _type, _shard, _charName, _charInfo, _position, _guide, _description, _punishDate, _punishTime,
                         _beginDate, _beginTime, _endDate, _endTime, _raiseDate, _raiseTime, _days, _hours, _setDuration, _setInfinite,
                     })
            {
                control.Enabled = bFields;
            }
        }

        private void OnNew()
        {
            ClearFields();
            _bNew = true;
            _type.SelectedIndex = -1;
            SetState(StateNew);
        }

        private static SqlTimestamp Picked(DateTimePicker date, DateTimePicker time) =>
            SqlTimestamp.FromDateTime(date.Value.Date + time.Value.TimeOfDay);

        // The massive 0x7408 of the fields to the division manager.
        private void SendPunishmentJob(byte byJob, uint dwSerialNo, uint dwUserJID, byte byType, CertShard shard)
        {
            MassiveMsg msg = new(MassiveMode.Write) { Opcode = 0x7408 };
            msg.WriteByte(byJob);
            msg.WriteUInt32(dwSerialNo);
            msg.WriteUInt32(dwUserJID);
            msg.WriteByte(byType);
            msg.WriteString(_executor.Text);
            msg.WriteUInt16(shard.Id);
            msg.WriteString(_charName.Text);
            msg.WriteString(_charInfo.Text);
            msg.WriteString(_position.Text);
            msg.WriteString(_guide.Text);
            msg.WriteString(_description.Text);
            msg.Write(Picked(_punishDate, _punishTime).ToBytes());
            msg.Write(Picked(_beginDate, _beginTime).ToBytes());
            msg.Write(Picked(_endDate, _endTime).ToBytes());
            msg.Write(Picked(_raiseDate, _raiseTime).ToBytes());
            Net.SendMassive(msg);
        }

        private bool ReadJob(out uint dwSerialNo, out uint dwUserJID, out byte byType, out CertShard? shard)
        {
            dwSerialNo = (uint)ServerConfig.Atol(_serialNo.Text);
            dwUserJID = (uint)ServerConfig.Atol(_userJid.Text);
            byType = SelectedData(_type) is byte by ? by : (byte)0;
            shard = SelectedData(_shard) as CertShard;
            return true;
        }

        // Any serial number other than 0 is refused (the original refuses only 1).
        private void OnRegister()
        {
            if (!_bNew)
            {
                Notify("cannot register punishment");
                return;
            }
            if (_type.SelectedIndex < 0)
            {
                MessageBox.Show("Select Punishment Type", "notify", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show("are you sure?", "warnning", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            ReadJob(out uint dwSerialNo, out uint dwUserJID, out byte byType, out CertShard? shard);
            if (dwUserJID == 0)
                Warning("user jid is 0");
            else if (dwSerialNo != 0)
                Warning("SerialNo is not 0");
            else if (byType == 0)
                Warning("please select punishment type");
            else if (shard == null)
                Warning("please select shard");
            else
            {
                SendPunishmentJob(0, dwSerialNo, dwUserJID, byType, shard);
                SetState(StateRegistering);
            }
        }

        private void OnUpdate()
        {
            if (MessageBox.Show("are you sure?", "warnning", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            ReadJob(out uint dwSerialNo, out uint dwUserJID, out byte byType, out CertShard? shard);
            if (dwUserJID == 0)
                Warning("user jid is 0");
            else if (dwSerialNo == 0)
                Warning("SerialNo is 0");
            else if (byType == 0)
                Warning("please select punishment type");
            else if (shard == null)
                Warning("please select shard");
            else
            {
                SendPunishmentJob(1, dwSerialNo, dwUserJID, byType, shard);
                SetState(StateUpdating);
            }
        }

        // {BYTE result, BYTE job; 2: BYTE error}.
        private void OnPunishmentJobAck(Msg msg)
        {
            byte byResult = msg.ReadByte();
            byte byJob = msg.ReadByte();
            if (byResult == 1)
            {
                if (byJob == 0)
                {
                    Notify("successfully punishment registered");
                    SetState(StateRegistered);
                }
                else if (byJob == 1)
                {
                    SetState(StateUpdated);
                    Notify("successfully punishment updated");
                }
                else
                {
                    SetState(StateInvalidJob);
                }
                ClearFields();
                return;
            }
            byte byError = msg.ReadByte();
            string job = byJob < s_jobTexts.Length ? s_jobTexts[byJob] : string.Empty;
            string error = 1 + byError < s_jobTexts.Length ? s_jobTexts[1 + byError] : string.Empty;
            Notify($"punishment job[^2{job}^0] is failed : ^2{error}");
            SetState(byJob == 0 ? StateRegisterFailed : byJob == 1 ? StateUpdateFailed : StateInvalidJob);
            ClearFields();
        }

        private void OnSelectPunishment()
        {
            if (Lists.SelectedTag<PunishmentRow>(_log) is not PunishmentRow row)
            {
                SetState(StateNoRow);
                return;
            }
            ShowPunishment(row);
            SetState(row.Status is 0 or 2 ? StateEdit : StateView);
        }

        private void OnSetDuration()
        {
            int nDays = ServerConfig.Atol(_days.Text);
            int nHours = ServerConfig.Atol(_hours.Text);
            DateTime begin = DateTime.Now;
            SetPickers(_beginDate, _beginTime, begin);
            SetPickers(_endDate, _endTime, begin.AddDays(nDays).AddHours(nHours));
        }

        private void OnSetInfiniteDuration()
        {
            DateTime now = DateTime.Now;
            SetPickers(_beginDate, _beginTime, now);
            SetPickers(_endDate, _endTime, now.AddYears(100));
        }

        // The template to the account's mail, with the times of the last executing punishment.
        private void OnSendMail()
        {
            if (SelectedData(_mailTemplate) is not PunishmentMail.Template template)
            {
                Warning("please select template");
                return;
            }
            string begin = "[[NOT Blocked Currently]]";
            string end = "[[NOT Blocked Currently]]";
            PunishmentRow? executing = _rows.LastOrDefault(r => r.Status == 0);
            if (executing != null)
            {
                begin = executing.BlockStartTime.ToDateTime().ToString("G");
                end = executing.BlockEndTime.ToDateTime().ToString("G");
            }
            _mail.Send(template, _lastUserId, begin, _email.Text, end);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _mail.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
