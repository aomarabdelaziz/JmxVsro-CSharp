using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// "TrainingCamp" (editors 15 and 16, dialog 119): the training camp of a character and its
// deletion.
//   query  {0, 15, string char} -> {BYTE has row, DWORD camp, BYTE rank, DWORD graduates,
//          DWORD eval points, BYTE}
//   update {1, 15, LONG camp, BYTE rank, LONG graduates, DWORD eval points}
//   delete {1, 16, LONG camp}
public sealed class TrainingCampPage : EditPage
{
    private readonly ComboBox _shards;
    private readonly TextBox _character, _rank, _eval, _graduates, _newRank, _newEval, _newGraduates, _campId;
    private readonly Button _query, _update, _delete;
    private ushort _shard;
    private string _characterName = string.Empty;

    public TrainingCampPage(SmcContext context) : base(context)
    {
        D.Label(this, "CharName", 14, 25, 36, 11);
        _character = D.Edit(this, 54, 22, 89, 13);
        _query = D.Button(this, "Query", 150, 23, 63, 13, (_, _) => OnQuery());
        Frame(string.Empty, 7, 43, 270, 110);
        RLabel("Rank", 19, 86, 42, 11);
        RLabel("GraduateCount", 9, 100, 52, 11);
        RLabel("Eval Point", 18, 113, 42, 11);
        _rank = Off(66, 85, 100, 12);
        _eval = Off(66, 111, 100, 12);
        _graduates = Off(66, 98, 100, 12);
        _newRank = Off(170, 85, 100, 12);
        _newEval = Off(170, 111, 100, 12);
        _newGraduates = Off(170, 98, 100, 12);
        _update = D.Button(this, "Update", 197, 130, 73, 13, (_, _) => OnUpdate());
        _update.Enabled = false;
        CLabel("Original", 66, 56, 100, 12);
        CLabel("New", 170, 56, 100, 12);
        D.Label(this, "Shard", 27, 9, 23, 11);
        _shards = D.Combo(this, 54, 7, 90, 73);
        D.Button(this, "Clear", 143, 130, 49, 13, (_, _) => OnClear());
        RLabel("CampID", 19, 72, 42, 11);
        _campId = Off(66, 71, 100, 12);
        _delete = D.Button(this, "Delete This Camp!", 16, 130, 73, 13, (_, _) => OnDelete());
        _delete.Enabled = false;
        FillShards(_shards, 0);
    }

    public void Destroy()
    {
        _shard = 0;
        _characterName = string.Empty;
    }

    public void ResetControls()
    {
        Enable(true, _shards, _character, _query);
        _character.Focus();
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Get TrainingCamp Information.");
            return;
        }
        uint dwCamp = msg.ReadUInt32();
        byte byRank = msg.ReadByte();
        uint dwGraduates = msg.ReadUInt32(), dwEval = msg.ReadUInt32();
        msg.ReadByte();
        _campId.Text = EditNumber.Signed(dwCamp);
        _rank.Text = _newRank.Text = EditNumber.Signed(byRank);
        _graduates.Text = _newGraduates.Text = EditNumber.Signed(dwGraduates);
        _eval.Text = _newEval.Text = EditNumber.Signed(dwEval);
        Enable(true, _newRank, _newEval, _newGraduates, _update, _delete);
        _newRank.Focus();
    }

    private void OnQuery()
    {
        _shard = (ushort)ComboData(_shards);
        _characterName = _character.Text;
        if (_characterName.Length == 0 || _shard == 0)
        {
            Warning("please type char name or select shard");
            return;
        }
        if (EditMsg.ByteLength(_characterName) > 32)
        {
            Warning("character name is under 32 bytes");
            return;
        }
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 15);
        msg.WriteString(_characterName);
        Net.SendMsg(msg);
        Enable(false, _shards, _character, _query, _newRank, _newGraduates, _newEval);
    }

    private bool ConfirmEdit() =>
        Confirm("Don't Edit Training Camp Information In Service Time. Proceed ?", "Training Camp Edit Warning");

    private void OnDelete()
    {
        if (!ConfirmEdit())
            return;
        if (!EditNumber.Int32(_campId.Text, out int nCampId))
        {
            WarnBox("Invalid Values!!", "Training Camp Deletion Warning");
            return;
        }
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 16);
        msg.WriteInt32(nCampId);
        Net.SendMsg(msg);
    }

    private void OnUpdate()
    {
        if (!ConfirmEdit())
            return;
        if (EditNumber.Int32(_campId.Text, out int nCampId) && EditNumber.Byte(_newRank.Text, out byte byRank))
        {
            if ((byte)(byRank - 1) > 4)
            {
                Warning("Invalid Rank Range! [1~5]");
                return;
            }
            if (EditNumber.Int32(_newGraduates.Text, out int nGraduates) && EditNumber.UInt32(_newEval.Text, out uint dwEval))
            {
                CertShard? shard = Arch.FindShard(_shard);
                if (shard == null)
                {
                    Warning("please select shard");
                    return;
                }
                Msg msg = EditMsg.New(shard, 1, 15);
                msg.WriteInt32(nCampId);
                msg.WriteByte(byRank);
                msg.WriteInt32(nGraduates);
                msg.WriteUInt32(dwEval);
                Net.SendMsg(msg);
                return;
            }
        }
        WarnBox("Invalid Values!!", "Training Camp Update Warning");
    }

    public void OnDeleteReply(MassiveMsg msg)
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
            Notify("Succeeded To Delete TrainingCamp");
            Enable(false, _newRank, _newGraduates, _newEval);
            OnClear();
            ResetControls();
            return;
        }
        string error = nStatus switch
        {
            -1000 => "Cannot Find TrainingCamp",
            -2000 => "Cannot Find TrainingCamp Member",
            -5000 => "Cannot Find Character",
            -2005 or -2 or -1 => "DB Update Failed",
            _ => "Unknown Error!",
        };
        Fatal($"Failed To Delete TrainingCamp: {error}");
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
        if (nStatus != 1)
        {
            Fatal($"Failed To Update TrainingCamp: {(nStatus == -1 ? "DB Update Failed" : "Unknown Error!")}");
            return;
        }
        Notify("Succeeded To Update TrainingCamp");
        Enable(false, _newRank, _newGraduates, _newEval);
        _rank.Text = _newRank.Text;
        _graduates.Text = _newGraduates.Text;
        _eval.Text = _newEval.Text;
        ResetControls();
    }

    private void OnClear()
    {
        Enable(false, _update, _delete, _newRank, _newGraduates, _newEval);
        Enable(true, _query, _character, _shards);
        ClearText(_campId, _newRank, _newGraduates, _newEval, _rank, _graduates, _eval);
    }
}

// "TrainingCamp Member HonorPoint Edit" (dialog 121).
public sealed class HonorPointEditDialog : EditDialog
{
    private const uint HonorPointMax = 2000000000;

    private readonly TextBox _new;

    public uint NewHonorPoint { get; private set; }

    public HonorPointEditDialog(string memberName, uint dwHonorPoint) :
        base("TrainingCamp Member HonorPoint Edit", 184, 80, (75, 59, 50, 14), (128, 59, 50, 14), "확인", "취소")
    {
        RLabel("MemberName", 23, 11, 50, 13);
        RLabel("New HonorPoint", 14, 41, 60, 13);
        ReadOnlyEdit(79, 9, 98, 13).Text = memberName;
        _new = EditUi.NumberOnly(D.Edit(this, 79, 40, 98, 13));
        _new.Text = EditNumber.Signed(dwHonorPoint);
        RLabel("HonorPoint", 24, 26, 50, 13);
        ReadOnlyEdit(79, 25, 98, 13).Text = EditNumber.Signed(dwHonorPoint);
    }

    protected override bool OnOk()
    {
        bool bOk = EditNumber.UInt32(_new.Text, out uint dwValue);
        if (bOk)
            NewHonorPoint = dwValue;
        if (!bOk || NewHonorPoint > HonorPointMax)
        {
            MessageBox.Show(this, "Invalid Honor Point Value! 0 ~ 2000000000", "HonorPoint Check!", MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
            return false;
        }
        return true;
    }
}

// "TrainingCampMember" (editors 17 and 18, dialog 120): the members of a character's training
// camp; the right-click menu changes a member's honor points or deletes the member.
//   query  {0, 17, string char} -> {BYTE has row, DWORD camp, char[64] name, BYTE class,
//          DWORD honor}... 0
//   update {1, 17, LONG camp, string name, DWORD honor}
//   delete {1, 18, LONG camp, string name}
public sealed class TrainingCampMemberPage : EditPage
{
    private sealed record Member(uint CampId, string Name, byte Class, uint HonorPoint);

    private readonly ComboBox _shards;
    private readonly TextBox _charName;
    private readonly Button _query;
    private readonly ListView _members;
    private readonly SortedDictionary<string, Member> _rows = new(StringComparer.Ordinal);
    private ushort _shard;
    private string _character = string.Empty;
    private uint _honorPoint;

    public TrainingCampMemberPage(SmcContext context) : base(context)
    {
        D.Label(this, "Shard", 7, 13, 24, 9);
        D.Label(this, "CharName", 123, 12, 34, 9);
        _shards = D.Combo(this, 31, 11, 82, 84);
        _charName = D.Edit(this, 159, 11, 94, 13);
        _query = D.Button(this, "Query", 256, 11, 47, 13, (_, _) => OnQuery());
        D.Button(this, "Clear", 306, 11, 47, 13, (_, _) => OnClear());
        _members = PluginUtil.Anchor(D.List(this, 7, 32, 544, 269, ("CampID", 60), ("MemberName", 150), ("MemberClass", 150),
                                            ("HonorPoint", 80)));
        _members.Enabled = false;
        EditUi.ColorList(_members);
        EditUi.OnRightClick(_members, OnListContextMenu);
        FillShards(_shards, 0);
    }

    public void ResetControls() => EnableQuery(true);

    public void Destroy()
    {
        _shard = 0;
        _honorPoint = 0;
        _rows.Clear();
        _members.Items.Clear();
    }

    private void AddMemberRow(Member member)
    {
        string memberClass = member.Class switch
        {
            0 => "Mentor",
            1 => "SubMentor",
            2 => "Apprentice",
            _ => "Unknown",
        };
        Lists.AddRow(_members, null, (int)member.CampId, member.Name, memberClass, (int)member.HonorPoint);
        _rows.TryAdd(member.Name, member);
    }

    // The copy of the rows is emptied with the list (the original binary kept adding to it).
    public void OnQueryReply(MassiveMsg msg)
    {
        _members.Items.Clear();
        _rows.Clear();
        _members.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                uint dwCamp = msg.ReadUInt32();
                string name = msg.ReadFixedString(64);
                byte byClass = msg.ReadByte();
                uint dwHonor = msg.ReadUInt32();
                AddMemberRow(new Member(dwCamp, name, byClass, dwHonor));
            }
        }
        finally
        {
            _members.EndUpdate();
        }
        EnableQuery(false);
    }

    private void RefreshList()
    {
        _members.BeginUpdate();
        _members.Items.Clear();
        foreach (Member member in _rows.Values.ToList())
            AddMemberRow(member);
        _members.EndUpdate();
    }

    private void EnableQuery(bool bEnable)
    {
        Enable(bEnable, _query, _charName, _shards);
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
        _character = _charName.Text;
        if (_character.Length == 0)
        {
            Warning("please type Char name");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 17);
        msg.WriteString(_character);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    private void OnClear()
    {
        _honorPoint = 0;
        _character = string.Empty;
        _rows.Clear();
        _members.Items.Clear();
        EnableQuery(true);
    }

    // The name and honor points of the selected row are kept before the menu (empty when no
    // row is selected, as the original; the menu is then empty).
    private void OnListContextMenu()
    {
        ListViewItem? row = _members.SelectedItems.Count != 0 ? _members.SelectedItems[0] : null;
        string Cell(int n) => row != null && n < row.SubItems.Count ? row.SubItems[n].Text : string.Empty;
        string campIdText = Cell(0), name = Cell(1), honorText = Cell(3);
        EditNumber.Int32(campIdText, out int nCampId);
        EditNumber.UInt32(honorText, out uint dwHonor);
        _character = name;
        _honorPoint = dwHonor;
        if (row == null)
            return;
        EditUi.ShowMenu(this,
            ("Modify this Member HonorPoint", true, () => EditHonorPoint(name, nCampId, dwHonor)),
            ("Delete This Member", true, () => DeleteMember(name, nCampId)));
    }

    private CertShard? SelectedShard()
    {
        _shard = (ushort)ComboData(_shards);
        if (_shard == 0)
        {
            Warning("please select shard");
            return null;
        }
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
            Warning("Cannot find shard information");
        return shard;
    }

    // The mentor cannot be deleted (when the row is in the copy).
    private void DeleteMember(string name, int nCampId)
    {
        CertShard? shard = SelectedShard();
        if (shard == null)
            return;
        if (_rows.TryGetValue(name, out Member? member) && member.Class == 0)
        {
            Warning("Cannot Delete TrainingCamp Mentor!!");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 18);
        msg.WriteInt32(nCampId);
        msg.WriteString(name);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    private void EditHonorPoint(string name, int nCampId, uint dwHonor)
    {
        using HonorPointEditDialog dialog = new(name, dwHonor);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        uint dwNew = dialog.NewHonorPoint;
        CertShard? shard = SelectedShard();
        if (shard == null)
            return;
        _honorPoint = dwNew;
        Msg msg = EditMsg.New(shard, 1, 17);
        msg.WriteInt32(nCampId);
        msg.WriteString(name);
        msg.WriteUInt32(dwNew);
        Net.SendMsg(msg);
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
            if (_rows.TryGetValue(_character, out Member? member))
            {
                _rows[_character] = member with { HonorPoint = _honorPoint };
                _honorPoint = 0;
                RefreshList();
            }
            return;
        }
        string error = nStatus switch
        {
            -5000 => "Cannot Find Character",
            -1 => "Failed To Update DB",
            _ => string.Empty,
        };
        Fatal($"Failed To Edit TrainingCamp Member Honor Point: [{nStatus},{error}]");
    }

    public void OnDeleteReply(MassiveMsg msg)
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
            if (_rows.Remove(_character))
                RefreshList();
            return;
        }
        string error = nStatus switch
        {
            -2000 => "Cannot Find TrainingCamp",
            -2001 or -2002 => "Cannot Find TrainingCamp Member",
            -5000 => "Cannot Find Character",
            -2005 or -2 or -1 => "Failed To Update DB",
            _ => string.Empty,
        };
        Fatal($"Failed To Delete TrainingCamp Member: [{nStatus},{error}]");
    }
}
