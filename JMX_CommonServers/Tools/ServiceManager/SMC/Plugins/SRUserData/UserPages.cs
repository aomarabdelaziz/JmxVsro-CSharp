using System.Globalization;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.Plugins.UserDataRef;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

public sealed partial class SRUserData
{
    // A user found by the page "USER".
    internal sealed record UserRow(ushort ShardId, string UserId, string CharName);

    // "USER" (dialog 101): the users and characters of a user ID, character name or nickname on
    // every shard: 0x4008 {BYTE type (1 user ID, 2 character name, 3 nickname), string} to the
    // manager of each shard, one answer 0x8008 per shard. ("Query By JID" has no handler.)
    internal sealed class UserPage : Page
    {
        private const byte QueryTypeUserId = 1, QueryTypeCharName = 2, QueryTypeNickName = 3;

        private readonly TextBox _query;
        private readonly Button _byCharName, _byUserId, _byNickName;
        private readonly ListView _list;
        private readonly List<UserRow> _rows = [];
        private bool _bQueried;

        public UserPage(SmcContext context) : base(context, 583, 302)
        {
            D.Label(this, "QueryString", 7, 10, 40, 8);
            _query = D.Edit(this, 51, 7, 86, 14);
            _byCharName = D.Button(this, "Query By CharName", 140, 7, 76, 14, (_, _) => OnQueryByCharName());
            _list = AddAnchor(List(7, 25, 569, 270, false, ("Shard", 150), ("UserID", 150), ("CharID", 150)), 0xF);
            _byUserId = D.Button(this, "Query By UserID", 295, 7, 76, 14, (_, _) => OnQueryByUserId());
            D.Button(this, "CopyToClipboard", 500, 7, 76, 14, (_, _) => OnCopy());
            D.Button(this, "Clear", 454, 7, 42, 14, (_, _) => OnClear());
            _byNickName = D.Button(this, "Query By NickName", 217, 7, 76, 14, (_, _) => OnQueryByNickName());
            D.Button(this, "Query By JID", 373, 7, 76, 14);
            _list.ColumnClick += (_, e) => SortOnce(_list, (a, b) =>
                string.CompareOrdinal(CellText(a, e.Column), CellText(b, e.Column)));
            _list.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                    OnListMenu();
            };
        }

        // 0x4008 {BYTE type, string} to the manager of every shard. The rows of the previous
        // queries are dropped with the list (the original only empties the list view, so "Copy"
        // copied them with the new ones until "Clear").
        private void QueryAll(byte byType, string query)
        {
            foreach (CertShard shard in Arch.Shards)
            {
                Msg msg = BeginRelay(shard, MsgUserReq);
                msg.WriteByte(byType);
                msg.WriteString(query);
                Net.SendMsg(msg);
            }
            ClearUsers();
            _bQueried = true;
            SetQueryEnabled(false);
        }

        private void SetQueryEnabled(bool bEnable)
        {
            _byCharName.Enabled = bEnable;
            _byUserId.Enabled = bEnable;
            _byNickName.Enabled = bEnable;
        }

        private void OnQueryByNickName()
        {
            string query = _query.Text;
            if (query.Length == 0)
            {
                Warning("please type NickName");
                return;
            }
            if (ByteCount(query) > 0x20)
            {
                Warning($"nick name is under {0x20} bytes");
                return;
            }
            if (query.Contains('%'))
            {
                Warning("Wild card does not acceptable for nickname.");
                return;
            }
            QueryAll(QueryTypeNickName, query);
        }

        // A "%" (the wildcard) needs three bytes before it and is doubled.
        private static bool PrepareWildcard(ref string query)
        {
            int nPos = query.IndexOf('%');
            if (nPos < 0)
                return true;
            if (ByteCount(query[..nPos]) < 3)
            {
                Warning("At least 3 characters needed for use of Percent Wildcard!");
                return false;
            }
            query = query.Insert(nPos, "%");
            return true;
        }

        private void OnQueryByCharName()
        {
            string query = _query.Text;
            if (query.Length == 0)
            {
                Warning("please type CharName");
                return;
            }
            if (ByteCount(query) > 0x20)
            {
                Warning($"character name is under {0x20} bytes");
                return;
            }
            if (PrepareWildcard(ref query))
                QueryAll(QueryTypeCharName, query);
        }

        // As the character name, without the length check and without blanks.
        private void OnQueryByUserId()
        {
            string query = _query.Text;
            if (query.Length == 0)
            {
                Warning("please type UserID");
                return;
            }
            if (query.Contains(' '))
            {
                Warning("Invalid UserID, Check blank");
                return;
            }
            if (PrepareWildcard(ref query))
                QueryAll(QueryTypeUserId, query);
        }

        private void AddUserRow(UserRow row) =>
            Lists.AddRow(_list, row, GetShardName(row.ShardId), row.UserId, row.CharName);

        // {WORD shard, (BYTE 1, char user[128], char character[64])..., BYTE 0}. Rows that arrive
        // after a "Clear" are read and dropped.
        public void ReadUserData(MassiveMsg massive)
        {
            EnableQuery();
            ushort wShardId = massive.ReadUInt16();
            byte byMore = massive.ReadByte();
            _list.BeginUpdate();
            try
            {
                while (byMore != 0)
                {
                    string userId = Ansi.GetFixedString(massive.ReadBytes(128));
                    string charName = Ansi.GetFixedString(massive.ReadBytes(64));
                    if (_bQueried)
                    {
                        UserRow row = new(wShardId, userId, charName);
                        _rows.Add(row);
                        AddUserRow(row);
                    }
                    byMore = massive.ReadByte();
                }
            }
            finally
            {
                _list.EndUpdate();
            }
            Notify($"Shard[^8{GetShardName(wShardId)}^0] Reported UserCharacterInfo!");
        }

        // "Query By NickName" too (the original enables it again only on "Clear").
        public override void EnableQuery() => SetQueryEnabled(true);

        public void ClearUsers()
        {
            _list.Items.Clear();
            _rows.Clear();
            _bQueried = false;
        }

        private void OnCopy()
        {
            if (_rows.Count == 0)
            {
                Warning("there is no data to copy");
                return;
            }
            System.Text.StringBuilder text = new("ShardID\tUserID\tCharID\r\n");
            foreach (UserRow row in _rows)
                text.Append(GetShardName(row.ShardId)).Append('\t').Append(row.UserId).Append('\t').Append(row.CharName).Append("\r\n");
            SetClipboard(text.ToString());
            Notify("user data copy to clipboard");
        }

        private string GetShardName(ushort wShardId) => Arch.FindShard(wShardId)?.Name ?? $"Unknown({wShardId})";

        // A right click on a row offers to copy its user ID or character name. (The original
        // numbers the commands from 0 and copies the user ID when the menu closes without a
        // choice.)
        private void OnListMenu()
        {
            if (Lists.SelectedTag<UserRow>(_list) is not UserRow row)
                return;
            void Copy(string text)
            {
                SetClipboard(text);
                Notify("user data copy to clipboard");
            }
            ShowMenu(_list, ($"Copy to Clipboard [{row.UserId}]", () => Copy(row.UserId)),
                     ($"Copy to Clipboard [{row.CharName}]", () => Copy(row.CharName)));
        }

        private void OnClear()
        {
            ClearUsers();
            SetQueryEnabled(true);
        }
    }

    // "CHARACTER" (dialog 108): the character of a name on a shard: 0x4002 {BYTE 1, string
    // name}, answer 0x8002 kind 1.
    internal sealed class CharacterPage : Page
    {
        private readonly TextBox _name;
        private readonly Button _query;
        private readonly ComboBox _shard;
        private readonly TextBox _deleted, _codeName, _nickName, _level, _maxLevel, _expOffset, _skillExpOffset, _strength,
                                 _intellect, _gold, _skillPoint, _statPoint, _hwanCount, _hp, _mp, _position, _region, _posX,
                                 _posY, _posZ, _dailyPk, _pkLevel, _pkPenalty, _lastLogout, _cosCodeName, _guildName,
                                 _jobType, _contribution, _jobExp, _jobLevel, _reward;

        public CharacterPage(SmcContext context) : base(context, 553, 248)
        {
            _name = D.Edit(this, 150, 6, 74, 13);
            _query = D.Button(this, "Query", 225, 6, 50, 14, (_, _) => OnQuery());
            _deleted = Field(68, 30, 68, 12);
            _codeName = Field(68, 45, 134, 12);
            _nickName = Field(68, 59, 68, 12);
            _level = Field(68, 73, 68, 12);
            _maxLevel = Field(68, 87, 68, 12);
            _expOffset = Field(68, 101, 68, 12);
            _skillExpOffset = Field(68, 115, 68, 12);
            _strength = Field(68, 129, 68, 12);
            _intellect = Field(68, 143, 68, 12);
            _gold = Field(68, 157, 68, 12);
            _skillPoint = Field(68, 171, 68, 12);
            _statPoint = Field(68, 185, 68, 12);
            _hwanCount = Field(250, 30, 68, 12);
            _hp = Field(250, 45, 68, 12);
            _mp = Field(250, 59, 68, 12);
            _position = Field(250, 73, 68, 12);
            _region = Field(250, 87, 68, 12);
            _posX = Field(250, 101, 68, 12);
            _posY = Field(250, 115, 68, 12);
            _posZ = Field(250, 129, 68, 12);
            _dailyPk = Field(406, 30, 68, 12);
            _pkLevel = Field(406, 45, 68, 12);
            _pkPenalty = Field(406, 59, 68, 12);
            _lastLogout = Field(406, 87, 68, 12);
            _cosCodeName = Field(406, 101, 122, 12);
            _guildName = Field(406, 115, 68, 12);
            (string Text, int X, int Y, int Cx)[] labels =
            [
                ("CharName", 112, 10, 34), ("Deleted", 6, 30, 25), ("CodeName", 6, 45, 36), ("NickName", 6, 59, 32),
                ("CurLevel", 6, 73, 30), ("MaxLevel", 6, 87, 32), ("ExpOffset", 6, 101, 34), ("SExpOffset", 6, 115, 38),
                ("Strength", 6, 129, 28), ("Intellect", 6, 143, 25), ("ReminGold", 6, 157, 35),
                ("RemainSkillPoint", 6, 171, 54), ("RemainStatPoint", 6, 185, 54), ("HwanCount", 208, 30, 39),
                ("CurHP", 208, 45, 21), ("CurMP", 208, 59, 22), ("Position", 208, 73, 26), ("RegionID", 208, 87, 29),
                ("PosX", 208, 101, 18), ("PosY", 208, 115, 18), ("PosZ", 208, 129, 18), ("DailyPK", 322, 30, 25),
                ("PK Penalty Level", 322, 45, 54), ("Remain PK Penalty Time", 322, 59, 77),
                ("COS CodeName", 322, 101, 52), ("Guild Name", 322, 115, 37), ("Shard", 6, 6, 20),
            ];
            foreach ((string text, int x, int y, int cx) in labels)
                D.Label(this, text, x, y, cx, 8);
            _shard = ShardCombo(29, 6, 78, 192);
            D.Label(this, "LastLogout", 322, 87, 37, 8);
            D.Label(this, "TrijobType", 322, 145, 34, 8);
            D.Label(this, "JobLevel", 322, 159, 30, 8);
            D.Label(this, "JobExp", 322, 173, 24, 8);
            D.Label(this, "Contribution", 322, 186, 39, 8);
            _jobType = Field(406, 143, 68, 12);
            _contribution = Field(406, 185, 68, 12);
            _jobExp = Field(406, 171, 68, 12);
            _jobLevel = Field(406, 157, 68, 12);
            D.Label(this, "Reward", 322, 200, 27, 8);
            _reward = Field(406, 199, 68, 12);
        }

        public static string GetJobTypeName(byte byJobType) => byJobType switch
        {
            0 => "None",
            1 => "Trader",
            2 => "Robber",
            3 => "Hunter",
            _ => string.Empty,
        };

        private void OnQuery()
        {
            ushort wShardId = ShardId(_shard);
            string name = _name.Text;
            if (name.Length == 0 || wShardId == 0)
            {
                Warning("please type char name or select shard");
                return;
            }
            if (ByteCount(name) > 0x20)
            {
                Warning($"character name is under {0x20} bytes");
                return;
            }
            if (!SendCharacterRequest(wShardId, 1, name))
                return;
            SetQueryEnabled(false);
        }

        private void SetQueryEnabled(bool bEnable)
        {
            _name.Enabled = bEnable;
            _query.Enabled = bEnable;
            _shard.Enabled = bEnable;
        }

        public override void EnableQuery() => SetQueryEnabled(true);

        public void ReadCharData(MassiveMsg massive)
        {
            EnableQuery();
            byte byDeleted = massive.ReadByte();
            string name = ReadText(massive);
            string nickName = ReadText(massive);
            byte byLevel = massive.ReadByte();
            byte byMaxLevel = massive.ReadByte();
            long nExpOffset = ReadInt64(massive);
            uint dwSkillExpOffset = massive.ReadUInt32();
            ushort wStrength = massive.ReadUInt16();
            ushort wIntellect = massive.ReadUInt16();
            long nGold = ReadInt64(massive);
            uint dwSkillPoint = massive.ReadUInt32();
            ushort wStatPoint = massive.ReadUInt16();
            byte byHwanCount = massive.ReadByte();
            uint dwHp = massive.ReadUInt32();
            uint dwMp = massive.ReadUInt32();
            string position = ReadText(massive);
            ushort wRegion = massive.ReadUInt16();
            float fPosX = ReadFloat(massive);
            float fPosY = ReadFloat(massive);
            float fPosZ = ReadFloat(massive);
            byte byDailyPk = massive.ReadByte();
            ushort wPkLevel = massive.ReadUInt16();
            uint dwPkPenalty = massive.ReadUInt32();
            string lastLogout = ReadText(massive);
            string cosCodeName = ReadText(massive);
            string guildName = ReadText(massive);
            byte byJobType = massive.ReadByte();
            byte byJobLevel = massive.ReadByte();
            uint dwJobExp = massive.ReadUInt32();
            uint dwContribution = massive.ReadUInt32();
            uint dwReward = massive.ReadUInt32();

            // SetItemInt(..., signed) and SetItemFloat ("%.2f").
            static string Int(uint dwValue) => unchecked((int)dwValue).ToString(CultureInfo.InvariantCulture);
            static string Float(float fValue) => fValue.ToString("F2", CultureInfo.InvariantCulture);
            _deleted.Text = Int(byDeleted);
            _codeName.Text = name;
            _nickName.Text = nickName;
            _level.Text = Int(byLevel);
            _maxLevel.Text = Int(byMaxLevel);
            _expOffset.Text = nExpOffset.ToString(CultureInfo.InvariantCulture);
            _skillExpOffset.Text = Int(dwSkillExpOffset);
            _strength.Text = Int(wStrength);
            _intellect.Text = Int(wIntellect);
            _gold.Text = nGold.ToString(CultureInfo.InvariantCulture);
            _skillPoint.Text = Int(dwSkillPoint);
            _statPoint.Text = Int(wStatPoint);
            _hwanCount.Text = Int(byHwanCount);
            _hp.Text = Int(dwHp);
            _mp.Text = Int(dwMp);
            _position.Text = position;
            _region.Text = Int(wRegion);
            _posX.Text = Float(fPosX);
            _posY.Text = Float(fPosY);
            _posZ.Text = Float(fPosZ);
            _dailyPk.Text = Int(byDailyPk);
            _pkLevel.Text = Int(wPkLevel);
            _pkPenalty.Text = Int(dwPkPenalty);
            _lastLogout.Text = lastLogout;
            _cosCodeName.Text = cosCodeName;
            _guildName.Text = guildName;
            _jobType.Text = GetJobTypeName(byJobType);
            _jobLevel.Text = Int(byJobLevel);
            _jobExp.Text = Int(dwJobExp);
            _contribution.Text = Int(dwContribution);
            _reward.Text = Int(dwReward);
        }
    }

    // The item lists of the pages ITEM and GUILD ITEM (Slot, ItemName, ItemSerial, Count or
    // Durability, Description): the names in their colour codes, and "Show History by Serial"
    // on a right click (0x4001 to the selected shard's manager; its answer 0x8001 is
    // SR_UserLog's).
    internal abstract class ItemListPage : Page
    {
        protected static readonly (string Text, int Width)[] ItemColumns =
            [("Slot", 50), ("ItemName", 200), ("ItemSerial", 110), ("Count or Durability", 150), ("Description", 400)];

        protected ItemListPage(SmcContext context, int cx, int cy) : base(context, cx, cy) { }

        protected abstract ComboBox ShardBox { get; }

        protected void SetupItemList(ListView list)
        {
            UseColorDraw(list);
            list.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                    ShowItemHistoryMenu(list);
            };
        }

        // The serial of the selected row (not the "Gold" row) and the menu. Only the chosen
        // command queries (the original menus query on a close too).
        private void ShowItemHistoryMenu(ListView list)
        {
            if (list.SelectedItems.Count == 0 || list.SelectedItems[0].Tag is not long nSerial)
                return;
            ShowMenu(list, ("Show History by Serial", () =>
            {
                CertShard? shard = Arch.FindShard(ShardId(ShardBox));
                if (shard == null)
                    return;
                Msg msg = BeginRelay(shard, MsgItemLogReq);
                msg.WriteByte(4);
                msg.WriteByte(0);
                msg.WriteString("SMC");
                msg.WriteString(string.Empty);
                msg.WriteString(string.Empty);
                msg.WriteString(nSerial.ToString(CultureInfo.InvariantCulture));
                msg.WriteUInt32(50);
                Net.SendMsg(msg);
            }));
        }

        // UserDataReadItems: for the chest (7) and the guild chest (11) INT64 gold first (a "Gold"
        // row), then BYTE count and per item BYTE slot, DWORD RefItemID, INT64 ID, INT64 serial,
        // DWORD count or durability, string description. In the guild chest an unknown item
        // ends the list.
        protected static void ReadItemList(ListView list, MassiveMsg massive, byte bySelector)
        {
            list.Items.Clear();
            list.BeginUpdate();
            try
            {
                ReadItemRows(list, massive, bySelector);
            }
            finally
            {
                list.EndUpdate();
            }
        }

        private static void ReadItemRows(ListView list, MassiveMsg massive, byte bySelector)
        {
            if (bySelector is 7 or 11)
            {
                long nGold = ReadInt64(massive);
                ListViewItem gold = AppendRow(list);
                SetCell(gold, 0, "Gold");
                SetCell(gold, 1, nGold.ToString(CultureInfo.InvariantCulture));
            }
            byte byCount = massive.ReadByte();
            for (int i = 0; i < byCount; ++i)
            {
                byte bySlot = massive.ReadByte();
                uint dwRefItemId = massive.ReadUInt32();
                ReadInt64(massive);
                long nSerial = ReadInt64(massive);
                uint dwQuantity = massive.ReadUInt32();
                string description = ReadText(massive);
                string name = string.Empty;
                RefDataMgr? refs = RefDataMgr.Get();
                RefObjItem? item = refs?.Items.GetValueOrDefault(dwRefItemId);
                if (item == null)
                {
                    Fatal($"^2Cannot find item data !!! (Item ID : {(int)dwRefItemId})^0");
                    if (bySelector == 11)
                        break;
                }
                else if (item.NameStrID128.Length == 0)
                {
                    Fatal($"^2Cannot find item code name !!! (Item ID : {(int)dwRefItemId})^0");
                }
                else
                {
                    name = refs!.GetText(item.NameStrID128);
                    if (name.Length == 0)
                        Fatal($"^2Cannot find item name !!! (Item Code Name : {item.NameStrID128})^0");
                    if (item.IsRare)
                        name += "^2(RARE)^0";
                }
                ListViewItem row = AppendRow(list, nSerial);
                SetCell(row, 0, bySelector == 7 ? $"{bySlot:D3} - Slot {bySlot % 30:D2} Page {bySlot / 30}" : bySlot.ToString(CultureInfo.InvariantCulture));
                SetCell(row, 1, name);
                SetCell(row, 2, nSerial.ToString(CultureInfo.InvariantCulture));
                SetCell(row, 3, unchecked((int)dwQuantity).ToString(CultureInfo.InvariantCulture));
                SetCell(row, 4, description);
            }
            Notify($"^4{byCount} exists^0");
        }
    }

    // "ITEM - Equip,Inventory,Chest,COS" (dialog 110): the items of a character's target: 0x4002
    // {BYTE target (2 equip, 3 inventory, 14 avatar inventory, 4 COS inventory, 7 chest), string
    // name [, DWORD 0 for the chest]}, answer 0x8002 of that kind. ("CopyToClipBoard" has no
    // handler.)
    internal sealed class ItemPage : ItemListPage
    {
        private readonly TextBox _name;
        private readonly Button _query;
        private readonly ComboBox _target, _shard;
        private readonly ListView _items;

        public ItemPage(SmcContext context) : base(context, 473, 287)
        {
            D.Label(this, "CharName", 137, 9, 34, 8);
            _name = D.Edit(this, 173, 7, 66, 12);
            _query = D.Button(this, "Query", 338, 7, 50, 12, (_, _) => OnQuery());
            _target = D.Combo(this, 267, 7, 69, 145);
            D.Label(this, "Target", 244, 9, 22, 8);
            D.Label(this, "Shard", 7, 7, 20, 8);
            _shard = ShardCombo(33, 7, 99, 172);
            _items = AddAnchor(List(7, 25, 459, 255, true, ItemColumns), 0x0F);
            D.Button(this, "CopyToClipBoard", 392, 7, 60, 12);
            SetupItemList(_items);
            AddComboItem(_target, "Equip", (byte)2);
            AddComboItem(_target, "Inventory", (byte)3);
            AddComboItem(_target, "Avatar Inventory", (byte)14);
            AddComboItem(_target, "COS Inventory", (byte)4);
            AddComboItem(_target, "Chest", (byte)7);
        }

        protected override ComboBox ShardBox => _shard;

        public void Clear() => _items.Items.Clear();

        private void OnQuery()
        {
            byte byTarget = SelectedData(_target) is byte b ? b : (byte)0;
            if (byTarget == 0)
            {
                Warning("please type char name or select shard or select target");
                return;
            }
            if (!QueryName(_shard, _name, byTarget, "please type char name or select shard or select target",
                           "character name must be under 32 bytes"))
                return;
            _items.Items.Clear();
            SetQueryEnabled(false);
        }

        private void SetQueryEnabled(bool bEnable)
        {
            _name.Enabled = bEnable;
            _query.Enabled = bEnable;
            _shard.Enabled = bEnable;
            _target.Enabled = bEnable;
        }

        public override void EnableQuery() => SetQueryEnabled(true);

        public void ReadItems(MassiveMsg massive, byte bySelector)
        {
            EnableQuery();
            ReadItemList(_items, massive, bySelector);
        }
    }

    // "GUILD ITEM" (dialog 104): the guild chest of a guild name: 0x4002 {BYTE 11, string name,
    // DWORD 0}, answer 0x8002 kind 11. ("CopyToClipBoard" has no handler.)
    internal sealed class GuildItemPage : ItemListPage
    {
        private readonly TextBox _name;
        private readonly Button _query;
        private readonly ComboBox _shard;
        private readonly ListView _items;

        public GuildItemPage(SmcContext context) : base(context, 438, 287)
        {
            D.Label(this, "GuildName", 143, 9, 35, 8);
            _name = D.Edit(this, 181, 7, 66, 12);
            _query = D.Button(this, "Query", 254, 7, 50, 12, (_, _) => OnQuery());
            D.Label(this, "Shard", 7, 7, 20, 8);
            _shard = ShardCombo(33, 7, 99, 172);
            _items = AddAnchor(List(7, 25, 424, 255, true, ItemColumns), 0x0F);
            D.Button(this, "CopyToClipBoard", 308, 7, 60, 12);
            SetupItemList(_items);
        }

        protected override ComboBox ShardBox => _shard;

        public void Clear() => _items.Items.Clear();

        private void OnQuery()
        {
            if (!QueryName(_shard, _name, 11, "please type guild name or select shard", "guild name must be under 32 bytes"))
                return;
            _items.Items.Clear();
            SetQueryEnabled(false);
        }

        private void SetQueryEnabled(bool bEnable)
        {
            _name.Enabled = bEnable;
            _query.Enabled = bEnable;
            _shard.Enabled = bEnable;
        }

        public override void EnableQuery() => SetQueryEnabled(true);

        public void ReadItems(MassiveMsg massive)
        {
            EnableQuery();
            ReadItemList(_items, massive, 11);
        }
    }

    // A binding option of an item (a row of the answer 0x8002 kind 18) and the names the
    // reference data give it.
    internal sealed class BindOption
    {
        public byte Slot, OptType, OptLvl;
        public uint OptId, OptValue, Param1, Param2;
        public string OptTypeName = string.Empty, OptName = string.Empty;
    }

    // "BindOptionList" (dialog 118): the binding options of an item, modal, from the answer
    // 0x8002 kind 18 {WORD count, options}.
    internal sealed class BindOptionForm : Form
    {
        private readonly ListView _list;

        public BindOptionForm(List<BindOption> options)
        {
            Dlu d = new(new Font("Microsoft Sans Serif", 8f));
            Text = "BindOptionList";
            Font = new Font("Microsoft Sans Serif", 8f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = d.Size(464, 257);
            Button ok = d.Button(this, "확인", 407, 236, 50, 14);
            ok.DialogResult = DialogResult.OK;
            AcceptButton = ok;
            d.Button(this, "CopyToClipboard", 7, 232, 62, 18, (_, _) =>
            {
                CopyAllToClipboard(_list!, 6);
                Notify("Log data copy to clipboard");
            });
            _list = d.List(this, 7, 3, 450, 228, ("BindType", 100), ("Slot", 50), ("BindOptName", 200), ("BindOptLv", 100),
                           ("BindOptValue", 100), ("Description", 200));
            _list.AllowColumnReorder = true;
            _list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            foreach (BindOption option in options)
                Lists.AddRow(_list, option, option.OptTypeName, option.Slot, option.OptName, option.OptLvl,
                             unchecked((int)option.OptValue));
            Notify($"^4{options.Count} exists^0");
        }

        public static List<BindOption> ReadBindOptions(MassiveMsg massive)
        {
            ushort wCount = massive.ReadUInt16();
            List<BindOption> options = new(wCount);
            for (int i = 0; i < wCount; ++i)
                options.Add(ReadBindOption(massive));
            return options;
        }

        // BYTE type, BYTE slot, DWORD ID, BYTE level, DWORD value, DWORD, DWORD; the name is the
        // skill's (1 socket) or the item's code (2 upper reinforce) with its level.
        private static BindOption ReadBindOption(MassiveMsg massive)
        {
            BindOption option = new()
            {
                OptType = massive.ReadByte(),
                Slot = massive.ReadByte(),
                OptId = massive.ReadUInt32(),
                OptLvl = massive.ReadByte(),
                OptValue = massive.ReadUInt32(),
                Param1 = massive.ReadUInt32(),
                Param2 = massive.ReadUInt32(),
            };
            switch (option.OptType)
            {
                case 1:
                {
                    option.OptTypeName = "Socket";
                    RefSkill? skill = RefDataMgr.Get()?.FindSkill(option.OptId);
                    if (skill != null)
                    {
                        option.OptName = skill.NameCode;
                        option.OptLvl = skill.BasicLevel;
                    }
                    else
                    {
                        option.OptName = "empty socket";
                    }
                    break;
                }
                case 2:
                {
                    option.OptTypeName = "Upper Reinforce";
                    RefObjItem? item = RefDataMgr.Get()?.FindItem(option.OptId);
                    if (item != null)
                    {
                        option.OptName = item.NameStrID128;
                        option.OptLvl = item.ItemClass;
                    }
                    else
                    {
                        Fatal($"^2Can not find Upper reinforce code name!!! (Item ID : {(int)option.OptId})^0");
                    }
                    break;
                }
            }
            return option;
        }
    }
}
