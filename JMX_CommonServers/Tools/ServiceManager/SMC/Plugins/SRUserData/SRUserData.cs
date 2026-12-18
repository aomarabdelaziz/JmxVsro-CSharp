using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.Plugins.UserDataRef;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// SR_UserData (SMPlugins\SR_UserData.dll): the data of a shard's users and characters from the
// shard DB, in the pages USER, CHARACTER, ITEM, SKILL & MASTERY, GUILD, GUILD ITEM, TRAINING
// CAMP, QUEST, PET, Trijob Ranking and Siege Fortress. Every request goes to the shard's
// SR_ShardManager through the division manager (0x7203 {WORD manager, WORD opcode, ...} with the
// inner opcodes 0x4001, 0x4002, 0x4008, 0x400C and 0x4010); the answers are the massive messages
// 0x8002, 0x8008, 0x800C and 0x8010, and 0xB203 when the relay fails. The names of items,
// characters, skills and quests come from the console's SR_GameRefData folder (RefDataMgr).
public sealed partial class SRUserData : PluginPage
{
    public const ushort MsgItemLogReq = 0x4001;       // history of an item serial (answer 0x8001: SR_UserLog)
    public const ushort MsgCharacterReq = 0x4002;     // BYTE kind, the data of a character
    public const ushort MsgUserReq = 0x4008;          // BYTE kind, the users and characters
    public const ushort MsgRankingReq = 0x400C;       // BYTE job, BYTE kind of the trijob ranking
    public const ushort MsgSiegeReq = 0x4010;         // the siege fortress data
    public const ushort MsgCharacterAck = 0x8002;
    public const ushort MsgUserAck = 0x8008;
    public const ushort MsgRankingAck = 0x800C;
    public const ushort MsgSiegeAck = 0x8010;
    public const ushort MsgRelayFailed = 0xB203;

    public override string Name => "SR_UserData";

    private readonly UserPage _user;
    private readonly CharacterPage _character;
    private readonly ItemPage _item;
    private readonly SkillPage _skill;
    private readonly GuildPage _guild;
    private readonly GuildItemPage _guildItem;
    private readonly TrainingCampPage _trainingCamp;
    private readonly QuestPage _quest;
    private readonly PetPage _pet;
    private readonly TrijobRankingPage _trijobRanking;
    private readonly SiegeFortressPage _siegeFortress;
    private readonly Page[] _pages;

    public SRUserData(SmcContext context) : base(context)
    {
        AutoScroll = false;
        TabControl tabs = new() { Dock = DockStyle.Fill };
        Controls.Add(tabs);
        _user = new UserPage(context);
        _character = new CharacterPage(context);
        _item = new ItemPage(context);
        _skill = new SkillPage(context);
        _guild = new GuildPage(context);
        _guildItem = new GuildItemPage(context);
        _trainingCamp = new TrainingCampPage(context);
        _quest = new QuestPage(context);
        _pet = new PetPage(context);
        _trijobRanking = new TrijobRankingPage(context);
        _siegeFortress = new SiegeFortressPage(context);
        AddTab(tabs, "USER", _user);
        AddTab(tabs, "CHARACTER", _character);
        AddTab(tabs, "ITEM - Equip,Inventory,Chest,COS", _item);
        AddTab(tabs, "SKILL & MASTERY", _skill);
        AddTab(tabs, "GUILD", _guild);
        AddTab(tabs, "GUILD ITEM", _guildItem);
        AddTab(tabs, "TRAINING CAMP", _trainingCamp);
        AddTab(tabs, "QUEST", _quest);
        AddTab(tabs, "PET", _pet);
        AddTab(tabs, "Trijob Ranking", _trijobRanking);
        AddTab(tabs, "Siege Fortress", _siegeFortress);
        _pages = [_user, _character, _item, _skill, _guild, _guildItem, _trainingCamp, _quest, _pet, _trijobRanking, _siegeFortress];

        // The reference data are loaded now; a failure is only logged.
        RefDataMgr.BeginPass();
        RefDataMgr.Get();

        RegisterMassiveHandler(MsgCharacterAck, OnCharDataAck);
        RegisterMassiveHandler(MsgUserAck, OnUserDataAck);
        RegisterMassiveHandler(MsgRankingAck, OnTrijobRankingAck);
        RegisterMassiveHandler(MsgSiegeAck, OnSiegeDataAck);
    }

    private static void AddTab(TabControl tabs, string name, Control page)
    {
        TabPage tab = new(name) { UseVisualStyleBackColor = true };
        page.Dock = DockStyle.Fill;
        tab.Controls.Add(page);
        tabs.TabPages.Add(tab);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            RefDataMgr.Release();
            _user.ClearUsers();
            _item.Clear();
            _guildItem.Clear();
        }
        base.Dispose(disposing);
    }

    // 0xB203 (the relay of a request failed): the rest is skipped and every page can query
    // again. The answers are massive messages; one that ends early is "invalid req msg".
    public override bool OnMsg(Msg? msg, MassiveMsg? massive)
    {
        if (msg != null)
        {
            if (msg.Opcode != MsgRelayFailed)
                return false;
            msg.SkipRemaining();
            EnableAllQuery();
            return true;
        }
        if (massive == null)
            return true;
        if (massive.Opcode == MsgRelayFailed)
            return false;
        RefDataMgr.BeginPass();
        try
        {
            return base.OnMsg(null, massive);
        }
        catch (MsgReadException)
        {
            LogQueryError(5);
            EnableAllQuery();
            return true;
        }
    }

    private void EnableAllQuery()
    {
        foreach (Page page in _pages)
            page.EnableQuery();
    }

    // "query error : ^2..." of the error code of a failed answer; other codes are not logged.
    public static void LogQueryError(byte byError)
    {
        string? text = byError switch
        {
            2 => "unknown",
            3 => "invalid operation",
            4 => "cannot find target",
            5 => "invalid req msg",
            6 => "cannot find character",
            7 => "db query failed",
            8 => "invalid session id",
            9 => "invalid overlap id",
            12 => "invalid storage type",
            _ => null,
        };
        if (text != null)
            Fatal($"query error : ^2{text}");
    }

    // BYTE result (2: BYTE error); false (and the error logged) for a failure.
    private bool ReadResult(MassiveMsg massive)
    {
        if (massive.ReadByte() != 2)
            return true;
        LogQueryError(massive.ReadByte());
        EnableAllQuery();
        return false;
    }

    // 0x8002: BYTE result, BYTE kind of data, the data.
    private void OnCharDataAck(MassiveMsg massive)
    {
        if (!ReadResult(massive))
            return;
        byte byKind = massive.ReadByte();
        switch (byKind)
        {
            case 1:
                _character.ReadCharData(massive);
                break;
            case 2:
            case 3:
            case 4:
            case 7:
            case 14:
                _item.ReadItems(massive, byKind);
                break;
            case 5:
                _quest.ReadQuestList(massive);
                break;
            case 6:
                _skill.ReadSkillList(massive);
                break;
            case 8:
                _guild.ReadGuildData(massive);
                break;
            case 9:
            case 10:
                _pet.ReadPetData(massive, byKind);
                break;
            case 11:
                _guildItem.ReadItems(massive);
                break;
            case 12:
                _trainingCamp.ReadTrainingCampData(massive);
                break;
            case 18:
            {
                // The binding options of an item: a modal dialog over the page.
                List<BindOption> options = BindOptionForm.ReadBindOptions(massive);
                using BindOptionForm dialog = new(options);
                dialog.ShowDialog(this);
                break;
            }
        }
    }

    // 0x8010: BYTE result, BYTE kind (1: the fortress).
    private void OnSiegeDataAck(MassiveMsg massive)
    {
        if (!ReadResult(massive))
            return;
        if (massive.ReadByte() == 1)
            _siegeFortress.ReadSiegeData(massive);
    }

    // 0x800C: BYTE result, the ranking.
    private void OnTrijobRankingAck(MassiveMsg massive)
    {
        if (ReadResult(massive))
            _trijobRanking.ReadRankingData(massive);
    }

    // 0x8008: BYTE result, BYTE kind (not checked), the users.
    private void OnUserDataAck(MassiveMsg massive)
    {
        if (!ReadResult(massive))
            return;
        massive.ReadByte();
        _user.ReadUserData(massive);
    }

    // ---------------------------------------------------------------------------------------
    // Helpers of the pages (UserDataUtil).

    // A length-prefixed text of an answer (WORD length, characters).
    internal static string ReadText(MassiveMsg massive) => PluginUtil.ReadString(massive);

    internal static long ReadInt64(MassiveMsg massive) => (long)(massive.ReadUInt32() | ((ulong)massive.ReadUInt32() << 32));

    internal static float ReadFloat(MassiveMsg massive) => BitConverter.Int32BitsToSingle(massive.ReadInt32());

    // Clipboard_SetTextStripColorCodes (an empty text leaves the clipboard alone).
    internal static void SetClipboard(string text)
    {
        string stripped = ColorText.Strip(text);
        if (stripped.Length != 0)
            Clipboard.SetText(stripped);
    }

    // ListView_CopyAllToClipboard: the first nColumns column titles and cells, tab separated,
    // CR LF after each row, colour codes stripped.
    internal static void CopyAllToClipboard(ListView list, int nColumns)
    {
        System.Text.StringBuilder text = new();
        for (int i = 0; i < nColumns; ++i)
        {
            if (i > 0)
                text.Append('\t');
            text.Append(i < list.Columns.Count ? list.Columns[i].Text : string.Empty);
        }
        text.Append("\r\n");
        foreach (ListViewItem item in list.Items)
        {
            for (int i = 0; i < nColumns; ++i)
            {
                if (i > 0)
                    text.Append('\t');
                text.Append(CellText(item, i));
            }
            text.Append("\r\n");
        }
        SetClipboard(text.ToString());
    }

    internal static string CellText(ListViewItem item, int nSubItem) =>
        nSubItem < item.SubItems.Count ? item.SubItems[nSubItem].Text : string.Empty;

    // A new empty row (UserDataAppendRow) whose cells are then set.
    internal static ListViewItem AppendRow(ListView list, object? tag = null)
    {
        ListViewItem item = new(string.Empty) { Tag = tag };
        list.Items.Add(item);
        return item;
    }

    internal static void SetCell(ListViewItem item, int nSubItem, string text) => Lists.SetText(item, nSubItem, text);

    // The custom drawing of the cells of a list: white, light yellow when the row is selected,
    // the text in its colour codes from 5 pixels in. format gives the text of a cell (column,
    // text).
    internal static void UseColorDraw(ListView list, Func<int, string, string>? format = null)
    {
        list.OwnerDraw = true;
        list.DrawColumnHeader += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) =>
        {
            Color back = e.Item!.Selected ? Color.FromArgb(255, 255, 200) : Color.White;
            using (SolidBrush brush = new(back))
                e.Graphics.FillRectangle(brush, e.Bounds);
            string text = e.SubItem?.Text ?? string.Empty;
            if (format != null)
                text = format(e.ColumnIndex, text);
            ColorText.Draw(e.Graphics, list.Font, text, new Point(e.Bounds.Left + 5, e.Bounds.Top));
        };
    }

    // A one-shot sort of the rows (LVM_SORTITEMSEX).
    internal static void SortOnce(ListView list, Comparison<ListViewItem> compare)
    {
        list.ListViewItemSorter = new ItemComparer(compare);
        list.ListViewItemSorter = null;
    }

    private sealed class ItemComparer(Comparison<ListViewItem> compare) : System.Collections.IComparer
    {
        public int Compare(object? x, object? y) => compare((ListViewItem)x!, (ListViewItem)y!);
    }

    // A context menu of one or more commands at the cursor.
    internal static void ShowMenu(Control owner, params (string Text, Action Command)[] items)
    {
        ContextMenuStrip menu = new();
        foreach ((string text, Action command) in items)
            menu.Items.Add(text, null, (_, _) => command());
        menu.Closed += (_, _) => owner.BeginInvoke(menu.Dispose);
        menu.Show(owner, owner.PointToClient(Cursor.Position));
    }

    // 0x7203 {WORD manager, WORD opcode} to the shard's manager (UserDataBeginRelay).
    internal static Msg BeginRelay(CertShard shard, ushort wOpcode)
    {
        Msg msg = new(SmcNet.MsgRelayToBody);
        msg.WriteUInt16(shard.ManagerId);
        msg.WriteUInt16(wOpcode);
        return msg;
    }

    // ---------------------------------------------------------------------------------------
    // The base of the pages: a child dialog of the original (its template size in dialog units)
    // whose anchored controls follow its size (CWindowBase::AddAnchor / LayoutAnchors).

    internal abstract class Page : System.Windows.Forms.UserControl
    {
        private sealed record AnchorInfo(Control Control, int Flags, float Left, float Right, float Top, float Bottom);

        private readonly List<AnchorInfo> _anchors = [];

        protected Page(SmcContext context, int cx, int cy)
        {
            Context = context;
            Font = Dlu.DefaultFont;
            Size = D.Size(cx, cy);
        }

        protected SmcContext Context { get; }
        protected SmcArchitecture Arch => Context.Arch;
        protected SmcNet Net => Context.Net;

        // Enables the query controls again (after an answer or a failed relay).
        public abstract void EnableQuery();

        // Flags 1 / 2 / 4 / 8 keep the left / right / top / bottom distance; 0x10 / 0x20 / 0x40 /
        // 0x80 make that distance proportional to the page's size.
        protected T AddAnchor<T>(T control, int nFlags) where T : Control
        {
            Size client = ClientSize;
            Rectangle rc = control.Bounds;
            float fLeft = rc.Left, fRight = client.Width - rc.Right, fTop = rc.Top, fBottom = client.Height - rc.Bottom;
            if ((nFlags & 0x10) != 0)
                fLeft /= client.Width;
            if ((nFlags & 0x20) != 0)
                fRight /= client.Width;
            if ((nFlags & 0x40) != 0)
                fTop /= client.Height;
            if ((nFlags & 0x80) != 0)
                fBottom /= client.Height;
            _anchors.Add(new AnchorInfo(control, nFlags, fLeft, fRight, fTop, fBottom));
            return control;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            double dWidth = ClientSize.Width, dHeight = ClientSize.Height;
            if (dWidth <= 0 || dHeight <= 0)
                return;
            foreach (AnchorInfo a in _anchors)
            {
                Rectangle rc = a.Control.Bounds;
                int f = a.Flags;
                int x = (f & 1) != 0 ? ((f & 0x10) != 0 ? (int)(dWidth * a.Left) : (int)a.Left) : rc.Left;
                int nRight;
                if ((f & 2) != 0)
                {
                    nRight = (f & 0x20) != 0 ? (int)dWidth - (int)(dWidth * a.Right) : (int)(dWidth - a.Right);
                    if ((f & 1) == 0)
                        x = rc.Left + nRight - rc.Right;
                }
                else
                {
                    nRight = x + rc.Width;
                }
                int y = (f & 4) != 0 ? ((f & 0x40) != 0 ? (int)(dHeight * a.Top) : (int)a.Top) : rc.Top;
                int nBottom;
                if ((f & 8) != 0)
                {
                    nBottom = (f & 0x80) != 0 ? (int)dHeight - (int)(dHeight * a.Bottom) : (int)(dHeight - a.Bottom);
                    if ((f & 4) == 0)
                        y = rc.Top + nBottom - rc.Bottom;
                }
                else
                {
                    nBottom = y + rc.Height;
                }
                a.Control.SetBounds(x, y, Math.Max(0, nRight - x), Math.Max(0, nBottom - y));
            }
        }

        // A report list (full-row selection and grid lines unless said otherwise) with columns.
        protected ListView List(int x, int y, int cx, int cy, bool bGridLines, params (string Text, int Width)[] columns)
        {
            ListView list = D.List(this, x, y, cx, cy, columns);
            list.GridLines = bGridLines;
            return list;
        }

        // A read-only field of the answer (ES_READONLY, right or centre aligned).
        protected TextBox Field(int x, int y, int cx, int cy, HorizontalAlignment align = HorizontalAlignment.Right)
        {
            TextBox box = D.Edit(this, x, y, cx, cy, bReadOnly: true);
            box.TextAlign = align;
            return box;
        }

        // The shard combo box: every shard of the architecture, the first selected.
        protected ComboBox ShardCombo(int x, int y, int cx, int cy)
        {
            ComboBox combo = D.Combo(this, x, y, cx, cy);
            foreach (CertShard shard in Arch.Shards)
                AddComboItem(combo, shard.Name, shard.Id);
            if (combo.Items.Count != 0)
                combo.SelectedIndex = 0;
            return combo;
        }

        protected static ushort ShardId(ComboBox combo) => SelectedData(combo) is ushort wId ? wId : (ushort)0;

        protected static int ByteCount(string text) => Ansi.Encoding.GetByteCount(text);

        // The shard of the ID, logging "Cannot found shard" when there is none (the original
        // pages other than ITEM, GUILD ITEM and Siege Fortress do not test it and crash).
        protected CertShard? FindShard(ushort wShardId)
        {
            CertShard? shard = Arch.FindShard(wShardId);
            if (shard == null)
                Fatal($"Cannot found shard : {wShardId}");
            return shard;
        }

        // UserDataQueryName: 0x4002 {BYTE selector, string name [, DWORD 0 for the chest (7) and
        // the guild chest (11)]} to the manager of the selected shard.
        protected bool QueryName(ComboBox shardCombo, TextBox input, byte bySelector, string missing, string tooLong)
        {
            ushort wShardId = ShardId(shardCombo);
            string name = input.Text;
            if (name.Length == 0 || wShardId == 0)
            {
                Warning(missing);
                return false;
            }
            if (ByteCount(name) > 32)
            {
                Warning(tooLong);
                return false;
            }
            CertShard? shard = FindShard(wShardId);
            if (shard == null)
                return false;
            Msg msg = BeginRelay(shard, MsgCharacterReq);
            msg.WriteByte(bySelector);
            msg.WriteString(name);
            if (bySelector is 7 or 11)
                msg.WriteUInt32(0);
            Net.SendMsg(msg);
            return true;
        }

        // 0x4002 {BYTE selector, string name} to the manager of the shard (the character pages).
        protected bool SendCharacterRequest(ushort wShardId, byte bySelector, string name)
        {
            CertShard? shard = FindShard(wShardId);
            if (shard == null)
                return false;
            Msg msg = BeginRelay(shard, MsgCharacterReq);
            msg.WriteByte(bySelector);
            msg.WriteString(name);
            Net.SendMsg(msg);
            return true;
        }
    }
}
