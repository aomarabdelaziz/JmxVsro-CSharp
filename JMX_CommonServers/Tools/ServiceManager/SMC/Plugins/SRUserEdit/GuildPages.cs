using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// "Guild" (editor 4, dialog 104): name and data of a guild, found by the name of a character
// (1) or of the guild (2).
//   query  {0, 4, BYTE by, string name} -> {BYTE has row, char[64] name, BYTE level, DWORD SP,
//          DWORD last crest rev, DWORD cur crest rev, BYTE}
//   update {1, 4, string name, string new name, BYTE level, DWORD SP, DWORD last, DWORD cur}
//          (the shard manager updates the data when both names are equal, else renames)
public sealed class GuildPage : EditPage
{
    private readonly ComboBox _shards, _editTypes;
    private readonly TextBox _queryText, _name, _sp, _level, _newName, _newSp, _newLevel, _curCrest, _lastCrest, _newCurCrest,
                             _newLastCrest;
    private readonly Button _byChar, _byGuild, _update;
    private ushort _shard;
    private string _queriedName = string.Empty;

    public GuildPage(SmcContext context) : base(context)
    {
        D.Label(this, "Query String", 7, 25, 42, 11);
        _queryText = D.Edit(this, 54, 22, 89, 13);
        _byChar = D.Button(this, "By CharName", 214, 22, 63, 13, (_, _) => OnQuery(1));
        _byGuild = D.Button(this, "By GuildName", 148, 22, 63, 13, (_, _) => OnQuery(2));
        Frame(string.Empty, 7, 41, 270, 131);
        RLabel("Guild Name", 17, 82, 42, 11);
        RLabel("Level", 17, 97, 42, 11);
        RLabel("Gathered SP", 16, 110, 42, 11);
        _name = Off(66, 82, 100, 12);
        _sp = Off(66, 108, 100, 12);
        _level = Off(66, 95, 100, 12);
        _newName = Off(170, 82, 100, 12);
        _newSp = Off(170, 108, 100, 12);
        _newLevel = Off(170, 95, 100, 12);
        _update = D.Button(this, "Update", 196, 152, 73, 13, (_, _) => OnUpdate());
        _update.Enabled = false;
        CLabel("Original", 66, 66, 100, 12);
        CLabel("New", 170, 66, 100, 12);
        D.Label(this, "Shard", 27, 9, 23, 11);
        _shards = D.Combo(this, 54, 7, 90, 73);
        D.Button(this, "Clear", 142, 152, 49, 13, (_, _) => OnClear());
        D.Label(this, "Edit Type", 27, 52, 30, 8);
        _editTypes = D.Combo(this, 66, 51, 100, 43);
        _editTypes.Enabled = false;
        RLabel("LastCrestRev", 15, 125, 44, 11);
        RLabel("CurCrestRev", 17, 138, 42, 11);
        _curCrest = Off(65, 136, 100, 12);
        _lastCrest = Off(65, 123, 100, 12);
        _newCurCrest = Off(169, 136, 100, 12);
        _newLastCrest = Off(169, 123, 100, 12);
        FillShards(_shards, 0);
        AddComboItem(_editTypes, "Update Guild Name", 0);
        AddComboItem(_editTypes, "Update Guild Stat", 1);
        _editTypes.SelectedIndex = 0;
        _editTypes.SelectionChangeCommitted += (_, _) => OnEditTypeChange();
    }

    public void Destroy()
    {
        _shard = 0;
        _queriedName = string.Empty;
    }

    public void ResetControls()
    {
        Enable(true, _shards, _queryText, _byGuild, _byChar);
        _queryText.Focus();
    }

    // "Update Guild Name" edits the new name; "Update Guild Stat" the data (a user change only,
    // as CBN_SELCHANGE).
    private void OnEditTypeChange()
    {
        bool bName = ComboData(_editTypes) == 0;
        _newName.Enabled = bName;
        Enable(!bName, _newLevel, _newSp, _newLastCrest, _newCurCrest);
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Get Guild Information.");
            return;
        }
        string name = msg.ReadFixedString(64);
        byte byLevel = msg.ReadByte();
        uint dwSp = msg.ReadUInt32(), dwLast = msg.ReadUInt32(), dwCur = msg.ReadUInt32();
        msg.ReadByte();
        _name.Text = name;
        _newName.Text = name;
        _level.Text = _newLevel.Text = byLevel.ToString();
        _sp.Text = _newSp.Text = EditNumber.Signed(dwSp);
        _lastCrest.Text = _newLastCrest.Text = EditNumber.Signed(dwLast);
        _curCrest.Text = _newCurCrest.Text = EditNumber.Signed(dwCur);
        _editTypes.SelectedIndex = 0;
        _newName.Enabled = true;
        Enable(false, _newLevel, _newSp);
        Enable(true, _update, _editTypes);
        Enable(false, _newCurCrest, _newLastCrest);
        _newName.Focus();
    }

    public void OnUpdateReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nStatus = msg.ReadInt32();
        msg.ReadByte();
        if (nStatus == 1)
        {
            Notify("Succeeded To Update Guild");
            Enable(false, _newName, _newLevel, _newSp);
            _name.Text = _newName.Text;
            _level.Text = _newLevel.Text;
            // The original SP field (the C++ port's fix of rewriting the new one).
            _sp.Text = _newSp.Text;
            _lastCrest.Text = _newLastCrest.Text;
            _curCrest.Text = _newCurCrest.Text;
            ResetControls();
            return;
        }
        string error = nStatus switch
        {
            -4 => "Failed To Rename",
            -3 => "Same Name Exists",
            -2 => "Not Existing Name",
            -1 => "Invalid Name Length",
            _ => "Unknown Error!",
        };
        Fatal($"Failed To Update Guild: {error}");
    }

    private void OnQuery(byte byBy)
    {
        string kind = byBy == 1 ? "char" : "guild";
        _shard = (ushort)ComboData(_shards);
        _queriedName = _queryText.Text;
        if (_queriedName.Length == 0 || _shard == 0)
        {
            Warning($"please type {kind} name or select shard");
            return;
        }
        if (EditMsg.ByteLength(_queriedName) > 32)
        {
            Warning($"{(byBy == 1 ? "character" : "guild")} name is under 32 bytes");
            return;
        }
        // An unknown shard is refused (the original uses the NULL).
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 4);
        msg.WriteByte(byBy);
        msg.WriteString(_queriedName);
        Net.SendMsg(msg);
        Enable(false, _shards, _queryText, _byGuild, _byChar);
        if (byBy == 1)
            Enable(false, _newName, _newLevel, _newSp);
        Enable(false, _newCurCrest, _newLastCrest);
    }

    private static bool ValidateValues(string level, string newName, string sp, string lastCrest, string curCrest)
    {
        static bool Digits(string text) => text.All(c => c is >= '0' and <= '9');
        int nNameLength = EditMsg.ByteLength(newName);
        if (nNameLength < 2 || nNameLength > 32)
        {
            SmcLog.Write(SmcLog.Warning, "Invalid Guild Name Length! [2~32]");
            return false;
        }
        if (!Digits(level))
        {
            SmcLog.Write(SmcLog.Warning, "Guild Level must be numeric!");
            return false;
        }
        int nLevel = ReferenceText.Atol(level);
        if (nLevel > 5 || nLevel == 0)
        {
            SmcLog.Write(SmcLog.Warning, "Invalid Guild Level!");
            return false;
        }
        if (!Digits(sp))
        {
            SmcLog.Write(SmcLog.Warning, "Guild SP Point must be numeric!");
            return false;
        }
        if (!Digits(lastCrest))
        {
            SmcLog.Write(SmcLog.Warning, "Last Crest Rev. must be numeric!");
            return false;
        }
        if (!Digits(curCrest))
        {
            SmcLog.Write(SmcLog.Warning, "Current Crest Rev. must be numeric!");
            return false;
        }
        return true;
    }

    private void OnUpdate()
    {
        if (!Confirm("Don't Edit Guild Information In Service Time. Proceed ?", "Guild Edit Warning"))
            return;
        string name = _name.Text, newName = _newName.Text, level = _newLevel.Text, sp = _newSp.Text,
               lastCrest = _newLastCrest.Text, curCrest = _newCurCrest.Text;
        if (!ValidateValues(level, newName, sp, lastCrest, curCrest))
        {
            WarnBox("Invalid Values!!", "Guild Edit Warning");
            return;
        }
        // An unknown shard is refused (the original uses the NULL).
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 4);
        msg.WriteString(name);
        msg.WriteString(newName);
        msg.WriteByte((byte)ReferenceText.Atol(level));
        msg.WriteUInt32((uint)ReferenceText.Atol(sp));
        msg.WriteUInt32((uint)ReferenceText.Atol(lastCrest));
        msg.WriteUInt32((uint)ReferenceText.Atol(curCrest));
        Net.SendMsg(msg);
    }

    private void OnClear()
    {
        Enable(false, _update, _newName, _newLevel, _newSp);
        Enable(true, _byGuild, _byChar, _queryText, _shards);
        ClearText(_newName, _newSp, _newLevel, _name, _sp, _level);
        Enable(false, _newCurCrest, _newLastCrest);
        ClearText(_newCurCrest, _curCrest, _newLastCrest, _lastCrest);
    }
}

// "Edit Nickname" (dialog 117).
public sealed class NickEditDialog : EditDialog
{
    private readonly TextBox _new;

    public string NewNickname { get; private set; } = string.Empty;

    public NickEditDialog(string character, string oldNickname) :
        base("Edit Nickname", 189, 75, (80, 54, 50, 14), (132, 54, 50, 14))
    {
        RLabel("CharName", 7, 9, 50, 9);
        RLabel("New Nickname", 7, 37, 50, 9);
        RLabel("Old Nickname", 7, 22, 50, 9);
        ReadOnlyEdit(62, 7, 119, 13).Text = character;
        ReadOnlyEdit(62, 21, 119, 13).Text = oldNickname;
        _new = D.Edit(this, 62, 36, 119, 13);
        _new.Text = oldNickname;
    }

    protected override bool OnOk()
    {
        NewNickname = _new.Text;
        return true;
    }
}

// "Guild Member Nick" (editor 13, dialog 116): the nicknames of a guild's members; the
// right-click menu edits one.
//   query  {0, 13, string guild} -> {BYTE has row, char[64] char, char[17] nick}... 0
//   update {1, 13, string guild, string char, string nick}
public sealed class GuildMemberNickPage : EditPage
{
    private readonly ComboBox _shards;
    private readonly TextBox _guildName;
    private readonly Button _query;
    private readonly ListView _members;
    private readonly SortedDictionary<string, string> _nicknames = new(StringComparer.Ordinal);
    private ushort _shard;
    private string _guild = string.Empty, _character = string.Empty, _nickname = string.Empty;

    public GuildMemberNickPage(SmcContext context) : base(context)
    {
        D.Label(this, "Shard", 7, 13, 24, 9);
        D.Label(this, "GuildName", 116, 13, 41, 9);
        _shards = D.Combo(this, 31, 11, 82, 84);
        _guildName = D.Edit(this, 158, 11, 94, 13);
        _query = D.Button(this, "Query", 261, 11, 47, 13, (_, _) => OnQuery());
        D.Button(this, "Clear", 311, 11, 47, 13, (_, _) => OnClear());
        _members = PluginUtil.Anchor(D.List(this, 7, 29, 544, 272, ("CharName", 200), ("NickName", 200)));
        _members.Enabled = false;
        EditUi.ColorList(_members);
        EditUi.OnRightClick(_members, OnListContextMenu);
        FillShards(_shards, 0);
    }

    public void ResetControls() => EnableQuery(true);

    public void Destroy()
    {
        _shard = 0;
        _guild = string.Empty;
        _nicknames.Clear();
        _members.Items.Clear();
    }

    // The copy of the rows is emptied with the list (the original binary kept adding to it).
    public void OnQueryReply(MassiveMsg msg)
    {
        _members.Items.Clear();
        _nicknames.Clear();
        _members.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                string character = msg.ReadFixedString(64);
                string nickname = msg.ReadFixedString(17);
                Lists.AddRow(_members, null, character, nickname);
                _nicknames.TryAdd(character, nickname);
            }
        }
        finally
        {
            _members.EndUpdate();
        }
        EnableQuery(false);
    }

    public void OnUpdateReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nStatus = msg.ReadInt32();
        msg.ReadByte();
        if (nStatus == 1)
        {
            _nicknames[_character] = _nickname;
            RefreshList();
            return;
        }
        string error = nStatus switch
        {
            -3 => "Failed To Update DB",
            -2 => "Cannot Find Character",
            -1 => "Cannot Find Guild",
            _ => string.Empty,
        };
        Fatal($"Failed To Edit Guild Member Nick: [{nStatus},{error}]");
    }

    private void RefreshList()
    {
        _members.BeginUpdate();
        _members.Items.Clear();
        foreach ((string character, string nickname) in _nicknames)
            Lists.AddRow(_members, null, character, nickname);
        _members.EndUpdate();
    }

    private void EnableQuery(bool bEnable)
    {
        Enable(bEnable, _query, _guildName, _shards);
        _members.Enabled = !bEnable;
    }

    private void OnQuery()
    {
        _shard = (ushort)ComboData(_shards);
        if (_shard == 0)
        {
            Warning("please select shard");
            return;
        }
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        _guild = _guildName.Text;
        if (_guild.Length == 0)
        {
            Warning("please type guild name");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 13);
        msg.WriteString(_guild);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    private void OnClear()
    {
        _guild = string.Empty;
        _nickname = string.Empty;
        _character = string.Empty;
        _nicknames.Clear();
        _members.Items.Clear();
        EnableQuery(true);
    }

    private void OnListContextMenu()
    {
        if (_members.SelectedItems.Count == 0)
            return;
        ListViewItem row = _members.SelectedItems[0];
        string character = row.SubItems[0].Text;
        string nickname = row.SubItems.Count > 1 ? row.SubItems[1].Text : string.Empty;
        EditUi.ShowMenu(this, ("Modify Selected Member Nick", true, () => EditNick(nickname, character)));
    }

    private void EditNick(string nickname, string character)
    {
        using NickEditDialog dialog = new(character, nickname);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        _nickname = dialog.NewNickname;
        _character = character;
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 13);
        msg.WriteString(_guild);
        msg.WriteString(_character);
        msg.WriteString(_nickname);
        Net.SendMsg(msg);
    }
}
