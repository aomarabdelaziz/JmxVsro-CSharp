using Microsoft.Win32;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// A point of Setting\gmwpfort.dat (20 bytes in the file): region, position and world.
public readonly record struct Waypoint(ushort RegionId, float X, float Y, float Z, ushort WorldId);

// "Char Pos." (editor 0, dialog 101): the position of a character, changed to one of the points
// of the client's gmwpfort.dat.
//   query  {0, 0, string char} -> {BYTE has row, WORD region, float x, y, z}
//   update {1, 0, string char, WORD region, float x, y, z, WORD world} -> {BYTE, LONG, BYTE}
public sealed class CharPositionPage : EditPage
{
    private readonly ComboBox _shards, _waypoints;
    private readonly TextBox _character, _region, _x, _y, _z;
    private readonly Button _query, _change;
    private readonly List<(int Index, Waypoint Point)> _waypointList = [];
    private ushort _shard;
    private string _characterName = string.Empty;
    private Waypoint _requested;

    public CharPositionPage(SmcContext context) : base(context)
    {
        _shards = D.Combo(this, 35, 7, 86, 55);
        _character = D.Edit(this, 161, 7, 71, 13);
        _query = D.Button(this, "Query", 237, 7, 55, 13, (_, _) => OnQuery());
        _waypoints = D.Combo(this, 17, 120, 265, 125);
        _waypoints.Enabled = false;
        D.Button(this, "Import Position", 51, 140, 86, 14, (_, _) => OnLoadWaypoints());
        D.Button(this, "Clear", 142, 140, 50, 14, (_, _) => OnClear());
        _change = D.Button(this, "Change Position", 196, 140, 86, 14, (_, _) => OnUpdate());
        _change.Enabled = false;
        D.Label(this, "Shard", 9, 8, 22, 9);
        D.Label(this, "CharName", 125, 9, 35, 9);
        RLabel("RegionID", 28, 42, 31, 9);
        RLabel("PosX", 28, 55, 31, 9);
        RLabel("PosY", 28, 68, 31, 9);
        RLabel("PosZ", 28, 81, 31, 9);
        _region = Off(74, 39, 84, 12);
        _z = Off(74, 80, 84, 12);
        _y = Off(74, 66, 84, 12);
        _x = Off(74, 53, 84, 12);
        Frame("Current Position", 7, 27, 286, 74);
        Frame("New Position", 7, 104, 286, 59);
        FillShards(_shards, 0);

        string? path = FindWaypointFile();
        if (path == null)
        {
            Notify("SR_UserEdit : SilkRoad Client is not Installed");
            return;
        }
        _waypoints.Items.Clear();
        _waypointList.Clear();
        if (!LoadWaypoints(path))
            Notify("SR_UserEdit : Cannot load waypoint file");
    }

    // The InstallPath of HKLM\SOFTWARE\Joymax\Silkroad or, when it does not exist,
    // Silkroad_TestIn (the 32-bit view the original DLL saw) + "\Setting\gmwpfort.dat". The
    // original creates the key to test it and deletes it when it was new; opening it is the same
    // without touching the registry.
    private static string? FindWaypointFile()
    {
        try
        {
            using RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using RegistryKey? key = hklm.OpenSubKey("SOFTWARE\\Joymax\\Silkroad") ?? hklm.OpenSubKey("SOFTWARE\\Joymax\\Silkroad_TestIn");
            if (key?.GetValue("InstallPath") is not string installPath)
                return null;
            return $"{installPath}\\Setting\\gmwpfort.dat";
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    public void ResetControls() => EnableQuery(true);

    public void Destroy()
    {
        _requested = default;
        _shard = 0;
        _characterName = string.Empty;
        _waypointList.Clear();
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Warning("Failed To Get Character Position Data");
            return;
        }
        ushort wRegion = msg.ReadUInt16();
        float x = msg.ReadFloat(), y = msg.ReadFloat(), z = msg.ReadFloat();
        ShowPosition(wRegion, x, y, z);
        EnableUpdate(true);
        EnableQuery(true);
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
            ShowPosition(_requested.RegionId, _requested.X, _requested.Y, _requested.Z);
            EnableUpdate(true);
            EnableQuery(true);
            return;
        }
        string error = nStatus switch
        {
            -4 => "Failed To Modify",
            -3 => "Same Name Exists",
            -2 => "Not Existing Name",
            -1 => "Invalid Name Length",
            _ => "Unknown Error!",
        };
        Fatal($"Failed To Update Character Position: {error}");
    }

    private void ShowPosition(ushort wRegion, float x, float y, float z)
    {
        _region.Text = EditNumber.Signed(wRegion);
        _x.Text = EditNumber.Float(x);
        _y.Text = EditNumber.Float(y);
        _z.Text = EditNumber.Float(z);
    }

    private void EnableQuery(bool bEnable) => Enable(bEnable, _character, _query, _shards);

    private void EnableUpdate(bool bEnable) => Enable(bEnable, _change, _waypoints);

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
        // An unknown shard is refused (the original uses the NULL).
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 0);
        msg.WriteString(_characterName);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    // The point chosen in the combo (the item data is its index in the list).
    private void OnUpdate()
    {
        if (_waypoints.SelectedIndex < 0)
        {
            Warning("Please select a waypoint");
            return;
        }
        int nIndex = (int)ComboData(_waypoints);
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
            return;
        foreach ((int nItemIndex, Waypoint point) in _waypointList)
        {
            if (nItemIndex != nIndex)
                continue;
            Msg msg = EditMsg.New(shard, 1, 0);
            msg.WriteString(_characterName);
            msg.WriteUInt16(point.RegionId);
            msg.WriteFloat(point.X);
            msg.WriteFloat(point.Y);
            msg.WriteFloat(point.Z);
            msg.WriteUInt16(point.WorldId);
            _requested = point;
            Net.SendMsg(msg);
            EnableUpdate(false);
            return;
        }
    }

    private void OnClear()
    {
        ClearText(_region, _x, _y, _z);
        _waypoints.SelectedIndex = -1;
        EnableQuery(true);
        EnableUpdate(false);
    }

    // {DWORD count} and per point {DWORD name length, name, the 20-byte record}.
    private bool LoadWaypoints(string path)
    {
        byte[] file;
        try
        {
            file = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        int nPos = 0;
        // Bytes past the end of the file read as zeros.
        uint ReadUInt32()
        {
            uint dw = 0;
            for (int i = 0; i < 4; ++i, ++nPos)
            {
                if (nPos < file.Length)
                    dw |= (uint)file[nPos] << (8 * i);
            }
            return dw;
        }
        byte[] Take(int nLen)
        {
            byte[] data = new byte[nLen];
            if (nPos < file.Length)
                file.AsSpan(nPos, Math.Min(nLen, file.Length - nPos)).CopyTo(data);
            nPos += nLen;
            return data;
        }

        uint dwCount = ReadUInt32();
        int nIndex = _waypointList.Count;
        _waypoints.BeginUpdate();
        // A count past the data stops at the end of the file (the original reads on).
        for (uint dwLoaded = 0; dwLoaded < dwCount && nPos < file.Length; ++dwLoaded)
        {
            uint dwLength = ReadUInt32();
            // The name is limited to MAX_PATH bytes, the rest skipped.
            int nStored = (int)Math.Min(dwLength, 260u);
            string name = Ansi.GetFixedString(Take(nStored));
            nPos = (int)Math.Min((long)nPos + (dwLength - (uint)nStored), int.MaxValue);
            byte[] record = Take(20);
            Waypoint point = new(BitConverter.ToUInt16(record, 0), BitConverter.ToSingle(record, 4),
                                 BitConverter.ToSingle(record, 8), BitConverter.ToSingle(record, 12), BitConverter.ToUInt16(record, 16));
            _waypointList.Add((nIndex, point));
            AddComboItem(_waypoints,
                $"< ID : {point.RegionId}, Name : {name}, X:{EditNumber.Float(point.X)}, Y:{EditNumber.Float(point.Y)}, Z:{EditNumber.Float(point.Z)} , WorldID : {point.WorldId}>",
                nIndex++);
        }
        _waypoints.EndUpdate();
        return true;
    }

    // Another gmwpfort.dat instead of the current one.
    private void OnLoadWaypoints()
    {
        using OpenFileDialog dialog = new()
        {
            Filter = "Position file(gmwpfort.dat)|gmwpfort.dat",
            ReadOnlyChecked = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        _waypoints.Items.Clear();
        _waypointList.Clear();
        if (!LoadWaypoints(dialog.FileName))
            Fatal("SR_UserEdit : Cannot load waypoint file");
    }
}

// "Char Name" (editor 1, dialog 103): the account's JID (0x7411 {string user} to the division
// manager, 0xB411 {BYTE status, DWORD JID} or {2, BYTE error}), its characters and the rename.
//   query  {0, 1, DWORD JID} -> {BYTE has row, LONG CharID, char[64] name}... 0
//   update {1, 1, DWORD JID, DWORD 0, DWORD CharID, string old name, string new name}
public sealed class CharNamePage : EditPage
{
    private readonly ComboBox _shards;
    private readonly TextBox _account, _selectedName, _newName;
    private readonly Button _queryCharacters, _select, _rename, _queryAccount;
    private readonly ListView _characters;
    private ushort _shard;
    private int _row = -1;
    private uint _accountId, _characterId;
    private string _newNameText = string.Empty, _accountName = string.Empty;

    public CharNamePage(SmcContext context) : base(context)
    {
        D.Label(this, "Shard Name", 24, 76, 43, 9);
        _shards = D.Combo(this, 69, 74, 133, 66);
        D.Label(this, "User Account", 18, 35, 48, 9);
        _account = D.Edit(this, 66, 33, 68, 12);
        _queryCharacters = D.Button(this, "Query User Character", 206, 74, 88, 13, (_, _) => OnQueryCharacters());
        Frame("User Characters", 14, 105, 285, 113);
        _characters = D.List(this, 22, 117, 267, 79, ("CharID", 100), ("CharName", 200));
        _characters.AllowColumnReorder = true;
        Frame("Update Character Name", 14, 221, 285, 49);
        _select = D.Button(this, "Select", 236, 198, 54, 13, (_, _) => OnSelectCharacter());
        RLabel("Selected Character", 22, 237, 74, 9);
        RLabel("New Character Name", 22, 250, 74, 9);
        _selectedName = Off(102, 234, 120, 12);
        _newName = D.Edit(this, 102, 249, 120, 12);
        _rename = D.Button(this, "Update!", 236, 249, 54, 13, (_, _) => OnRename());
        Frame("Query User Account", 14, 17, 285, 38);
        _queryAccount = D.Button(this, "Query User Account", 206, 33, 88, 13, (_, _) => OnQueryAccount());
        Frame("Query User Character", 14, 61, 285, 38);
        D.Button(this, "Clear", 211, 274, 87, 13, (_, _) =>
        {
            Destroy();
            ResetControls();
        });
        Frame(string.Empty, 7, 7, 299, 288);
        // An unused, disabled combo of the template.
        D.Combo(this, 137, 33, 65, 30).Enabled = false;
        FillShards(_shards, 0);
        Enable(false, _rename, _select, _characters, _newName, _queryCharacters, _shards);
    }

    public void ResetControls()
    {
        SetSelection(_shards, 0);
        Enable(false, _rename, _select, _characters, _newName, _queryCharacters, _shards);
        Enable(true, _account, _queryAccount);
        _account.Focus();
        _characters.Items.Clear();
    }

    public void Destroy()
    {
        _row = -1;
        _accountId = 0;
        _shard = 0;
        _characterId = 0;
        _accountName = string.Empty;
        _newNameText = string.Empty;
    }

    // 0xB411.
    public void OnAccountReply(Msg msg)
    {
        byte byStatus = msg.ReadByte();
        if (byStatus == 2)
        {
            byte byError = msg.ReadByte();
            Warning($"Failed To Get User JID [{_accountName}, {(byError == 1 ? "cannot find user" : "internal error")}]");
            Enable(true, _account, _queryAccount);
            _account.Focus();
            return;
        }
        _accountId = msg.ReadUInt32();
        Enable(true, _shards, _queryCharacters);
    }

    public void OnCharacterList(MassiveMsg msg)
    {
        _characters.Items.Clear();
        int nIndex = 0;
        while (msg.ReadByte() != 0)
        {
            int nCharId = msg.ReadInt32();
            string name = msg.ReadFixedString(64);
            if (nCharId != 0)
                Lists.AddRow(_characters, nIndex++, nCharId, name);
        }
        Enable(true, _select, _characters);
    }

    public void OnRenameReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nResult = msg.ReadInt32();
        msg.ReadByte();
        if (nResult == 1)
        {
            Enable(true, _select, _characters);
            if (_row >= 0 && _row < _characters.Items.Count)
                Lists.SetText(_characters.Items[_row], 1, _newNameText);
            return;
        }
        string error = nResult switch
        {
            -4 => "Failed To Rename",
            -3 => "Same Name Exists",
            -2 => "Not Existing Name",
            -1 => "Invalid Name Length",
            _ => "Unknown Error!",
        };
        Fatal($"Failed To Update Character Name: {error}");
    }

    private void OnQueryAccount()
    {
        _accountName = _account.Text;
        if (_accountName.Length == 0)
        {
            Warning("please type user name");
        }
        else if (EditMsg.ByteLength(_accountName) > 128)
        {
            Warning("user name is under 128 bytes");
        }
        else
        {
            Msg msg = new(0x7411);
            msg.WriteString(_accountName);
            Net.SendMsg(msg);
            Enable(false, _account, _queryAccount);
        }
    }

    private void OnQueryCharacters()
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
            Warning("cannot find shard information.");
            return;
        }
        Enable(false, _shards, _account, _queryCharacters);
        Msg msg = EditMsg.New(shard, 0, 1);
        msg.WriteUInt32(_accountId);
        Net.SendMsg(msg);
    }

    private void OnSelectCharacter()
    {
        if (_characters.SelectedIndices.Count == 0)
            return;
        int nSelected = _characters.SelectedIndices[0];
        _row = nSelected;
        ListViewItem item = _characters.Items[nSelected];
        _characterId = (uint)ReferenceText.Atol(item.SubItems[0].Text);
        _selectedName.Text = item.SubItems.Count > 1 ? item.SubItems[1].Text : string.Empty;
        Enable(true, _rename, _newName);
        _newName.Focus();
    }

    private void OnRename()
    {
        Enable(false, _select, _characters);
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("cannot find shard information.");
            return;
        }
        _newNameText = _newName.Text;
        string selectedName = _selectedName.Text;
        Notify($"Updating CharName: {selectedName} -> {_newNameText}");
        Msg msg = EditMsg.New(shard, 1, 1);
        msg.WriteUInt32(_accountId);
        msg.WriteUInt32(0);
        msg.WriteUInt32(_characterId);
        msg.WriteString(selectedName);
        msg.WriteString(_newNameText);
        Net.SendMsg(msg);
    }
}

// "Char Stat." (editors 3 and 2, dialog 102): level, stats, points, gold and experience of a
// character, and its deletion.
//   query  {0, 3, string char} -> {BYTE has row, 28-byte row, BYTE}
//   update {1, 3, string char, BYTE level, BYTE max level, WORD str, WORD int, WORD stat
//          points, DWORD skill points, INT64 gold, INT64 exp}
//   delete {1, 2, string char}
public sealed class CharAttrPage : EditPage
{
    private const int MaxLevel = 140;

    private struct Attributes
    {
        public byte CurrentLevel, MaximumLevel;
        public ushort Strength, Intellect, RemainingStat;
        public uint RemainingSkill;
        public long Gold, Experience;
    }

    private readonly ComboBox _shards, _validation;
    private readonly TextBox _character, _level, _newLevel, _str, _int, _skill, _stat, _exp, _newSkill, _newStat, _newExp,
                             _newInt, _newStr, _percent, _gold, _newGold, _maxLevel, _newMaxLevel, _maxExp;
    private readonly Button _query, _calculate, _delete, _update, _validate;
    private ushort _shard;
    private string _characterName = string.Empty;
    private Attributes _original, _edited;

    public CharAttrPage(SmcContext context) : base(context)
    {
        D.Label(this, "Shard", 7, 12, 24, 9);
        D.Label(this, "CharName", 120, 12, 35, 9);
        _shards = D.Combo(this, 31, 10, 82, 63);
        _character = D.Edit(this, 156, 11, 94, 13);
        _query = D.Button(this, "Query", 254, 11, 47, 13, (_, _) => OnQuery());
        RLabel("CurLevel", 17, 59, 53, 9);
        RLabel("Strength", 17, 89, 53, 9);
        RLabel("Intellect", 17, 105, 53, 9);
        RLabel("RemainSkillPoint", 17, 134, 53, 9);
        RLabel("RemainStatPoint", 17, 119, 53, 9);
        _level = Off(82, 58, 94, 13);
        _newLevel = Off(192, 58, 94, 13);
        _str = Off(82, 88, 94, 13);
        _int = Off(82, 103, 94, 13);
        _skill = Off(82, 133, 94, 13);
        _stat = Off(82, 118, 94, 13);
        _exp = Off(29, 199, 97, 13);
        CLabel("Original", 81, 38, 94, 11);
        CLabel("New", 192, 38, 94, 11);
        _newSkill = Off(192, 133, 94, 13);
        _newStat = Off(192, 118, 94, 13);
        _newExp = Off(128, 199, 97, 13);
        _newInt = Off(192, 103, 94, 13);
        _newStr = Off(192, 88, 94, 13);
        _percent = Off(30, 215, 32, 12);
        _calculate = D.Button(this, "Calculate!", 222, 215, 49, 12, (_, _) => OnCalculate());
        _calculate.Enabled = false;
        D.Label(this, "% Of Max Exp ", 67, 217, 48, 9);
        _delete = D.Button(this, "Delete", 90, 243, 97, 13, (_, _) => OnDelete());
        _delete.Enabled = false;
        _update = D.Button(this, "Update", 190, 243, 97, 13, (_, _) => OnUpdate());
        _update.Enabled = false;
        RLabel("RemainGold", 17, 149, 53, 9);
        _gold = Off(82, 148, 94, 13);
        _newGold = Off(192, 148, 94, 13);
        RLabel("MaxLevel", 17, 74, 53, 9);
        _maxLevel = Off(82, 73, 94, 13);
        _newMaxLevel = Off(192, 73, 94, 13);
        _maxExp = Off(118, 215, 97, 13);
        _validate = D.Button(this, "Validate!", 243, 169, 44, 13, (_, _) => OnValidate());
        _validate.Enabled = false;
        D.Button(this, "Clear", 17, 243, 70, 13, (_, _) => OnClear());
        D.Label(this, "ValidateType", 108, 171, 46, 9);
        _validation = D.Combo(this, 154, 169, 82, 63);
        _validation.Enabled = false;
        Frame("ExpOffset", 18, 185, 270, 50);
        Frame(string.Empty, 7, 28, 293, 236);
        FillShards(_shards, 0);
        AddComboItem(_validation, "Severe Validate", 0);
        AddComboItem(_validation, "Simple Validate", 1);
        _validation.SelectedIndex = 0;
    }

    public void Destroy()
    {
        _shard = 0;
        _characterName = string.Empty;
    }

    public void ResetControls()
    {
        EnableQuery(true);
        EnableEditing(false);
        EnableExperience(false);
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Get Character Stat Information.");
            return;
        }
        _original = new Attributes
        {
            CurrentLevel = msg.ReadByte(),
            MaximumLevel = msg.ReadByte(),
            Strength = msg.ReadUInt16(),
            Intellect = msg.ReadUInt16(),
            RemainingStat = msg.ReadUInt16(),
            RemainingSkill = msg.ReadUInt32(),
            Gold = msg.ReadInt64(),
            Experience = msg.ReadInt64(),
        };
        msg.ReadByte();
        _edited = _original;
        _level.Text = EditNumber.Unsigned(_original.CurrentLevel);
        _maxLevel.Text = EditNumber.Unsigned(_original.MaximumLevel);
        _str.Text = EditNumber.Unsigned(_original.Strength);
        _int.Text = EditNumber.Unsigned(_original.Intellect);
        _stat.Text = EditNumber.Unsigned(_original.RemainingStat);
        _skill.Text = EditNumber.Unsigned(_original.RemainingSkill);
        string gold = _original.Gold.ToString();
        _gold.Text = gold;
        string experience = _original.Experience.ToString();
        _exp.Text = experience;
        _newLevel.Text = EditNumber.Unsigned(_edited.CurrentLevel);
        _newMaxLevel.Text = EditNumber.Unsigned(_edited.MaximumLevel);
        _newStr.Text = EditNumber.Unsigned(_edited.Strength);
        _newInt.Text = EditNumber.Unsigned(_edited.Intellect);
        _newStat.Text = EditNumber.Unsigned(_edited.RemainingStat);
        _newSkill.Text = EditNumber.Unsigned(_edited.RemainingSkill);
        _newGold.Text = gold;
        _newExp.Text = experience;
        EnableEditing(true);
        _validate.Enabled = true;
        _delete.Enabled = true;
    }

    private void EnableEditing(bool bEnable) =>
        Enable(bEnable, _newLevel, _newMaxLevel, _newStr, _newInt, _newStat, _newSkill, _newGold, _validation);

    private void EnableQuery(bool bEnable)
    {
        Enable(bEnable, _character, _query, _shards);
        _validate.Text = "Validate!";
    }

    private void EnableExperience(bool bEnable) => Enable(bEnable, _newExp, _percent, _calculate, _update);

    public void OnDeleteReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nResult = msg.ReadInt32();
        msg.ReadByte();
        if (nResult == 1)
        {
            Log(0, "Succeeded To Delete Character");
            EnableQuery(true);
            return;
        }
        string error = nResult switch
        {
            -1 => "Not Existing Name",
            -2 => "Not Existing User",
            -3 => "Invalid Character Slot",
            -4 => "Cannot Delete Guild Master Character",
            -10001 => "Failed To Delete Inventory Slots",
            -10002 => "Failed To Delete Cos Data",
            -10003 => "Failed To Delete From Guild",
            -10004 => "Failed To Delete From _DeletedChar",
            -10005 => "Failed To Delete From _User",
            -10006 => "Failed To Delete From _Char",
            _ => "Unknown Error!",
        };
        Fatal($"Failed To Delete Character: {error}");
    }

    public void OnUpdateReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nResult = msg.ReadInt32();
        msg.ReadByte();
        if (nResult == 1)
        {
            OnClear();
            EnableQuery(true);
            return;
        }
        Fatal($"Failed To Edit Character: {(nResult == -1 ? "Character NOT Exists" : "Unknown Error!")}");
    }

    private Msg? NewRequest(byte byOperation, byte byEditor)
    {
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return null;
        }
        Msg msg = EditMsg.New(shard, byOperation, byEditor);
        msg.WriteString(_characterName);
        return msg;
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
        Msg? msg = NewRequest(0, 3);
        if (msg == null)
            return;
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    // The experience at a percentage of the level's maximum.
    private void OnCalculate()
    {
        if (!EditNumber.Byte(_percent.Text, out byte byPercent) || byPercent > 100)
        {
            Warning("Invalid Percentage Value: 0~100");
            return;
        }
        if (!EditNumber.Int64(_maxExp.Text, out long maximum) || maximum <= 0)
            return;
        long value = maximum / 100 * byPercent + maximum % 100 * byPercent / 100;
        _newExp.Text = value.ToString();
    }

    private bool ValidateExperience()
    {
        if (!EditNumber.Int64(_maxExp.Text, out long maximum) || maximum <= 0)
            return false;
        if (!EditNumber.Int64(_newExp.Text, out long experience))
            return false;
        _edited.Experience = experience;
        return experience >= 0 && experience <= maximum;
    }

    private bool ValidateAttributes(bool bSevere)
    {
        if (_edited.CurrentLevel > MaxLevel)
        {
            Warning("Invalid Current Level!");
        }
        else if (_edited.MaximumLevel > MaxLevel)
        {
            Warning("Invalid Max Level!");
        }
        else if (_edited.CurrentLevel > _edited.MaximumLevel)
        {
            Warning("Current Level must be smaller than Max Level!");
        }
        else
        {
            int nRemaining = 5 * _edited.CurrentLevel - 5 + 40 - _edited.Strength - _edited.Intellect;
            if (!bSevere || _edited.RemainingStat == nRemaining)
                return true;
            Warning($"Remain Stat Point must be {nRemaining}!");
        }
        return false;
    }

    // Each field is kept as soon as it is read; the one that fails keeps its old value (as the
    // original).
    private bool ReadAttributes()
    {
        if (!EditNumber.Byte(_newLevel.Text, out byte byLevel))
            return false;
        _edited.CurrentLevel = byLevel;
        if (!EditNumber.Byte(_newMaxLevel.Text, out byte byMaxLevel))
            return false;
        _edited.MaximumLevel = byMaxLevel;
        if (!EditNumber.UInt16(_newStr.Text, out ushort wStr))
            return false;
        _edited.Strength = wStr;
        if (!EditNumber.UInt16(_newInt.Text, out ushort wInt))
            return false;
        _edited.Intellect = wInt;
        if (!EditNumber.UInt16(_newStat.Text, out ushort wStat))
            return false;
        _edited.RemainingStat = wStat;
        if (!EditNumber.UInt32(_newSkill.Text, out uint dwSkill))
            return false;
        _edited.RemainingSkill = dwSkill;
        if (!EditNumber.Int64(_newGold.Text, out long gold))
            return false;
        _edited.Gold = gold;
        return true;
    }

    private void Lock()
    {
        _validate.Text = "Unlock!";
        _validation.Enabled = false;
        EnableEditing(false);
        if (!ReadAttributes() || !ValidateAttributes(ComboData(_validation) == 0))
        {
            _validate.Text = "Validate!";
            EnableEditing(true);
            EnableExperience(false);
            return;
        }
        RefLevelExpOffset? level = GameRefData.Instance?.GetLevel(_edited.CurrentLevel);
        if (level == null || level.ExpC <= 1)
        {
            Unlock();
            return;
        }
        _maxExp.Text = (level.ExpC - 1).ToString();
        _percent.Text = "0";
        EnableExperience(true);
    }

    private void Unlock()
    {
        _validate.Text = "Validate!";
        Enable(true, _delete, _validate, _validation);
        EnableEditing(true);
        EnableExperience(false);
        _validation.SelectedIndex = 0;
    }

    private void OnValidate()
    {
        if (_validate.Text == "Unlock!")
            Unlock();
        else
            Lock();
    }

    private void OnDelete()
    {
        if (!Confirm("CAUTION: Do you want delete this character permanantly ?", "Character Delete"))
            return;
        Msg? msg = NewRequest(1, 2);
        if (msg == null)
            return;
        Net.SendMsg(msg);
        EnableEditing(false);
        EnableExperience(false);
        _delete.Enabled = false;
    }

    private void OnUpdate()
    {
        if (!ValidateExperience())
        {
            Warning("Invalid experience for the selected level");
            return;
        }
        Msg? msg = NewRequest(1, 3);
        if (msg == null)
            return;
        EnableExperience(false);
        msg.WriteByte(_edited.CurrentLevel);
        msg.WriteByte(_edited.MaximumLevel);
        msg.WriteUInt16(_edited.Strength);
        msg.WriteUInt16(_edited.Intellect);
        msg.WriteUInt16(_edited.RemainingStat);
        msg.WriteUInt32(_edited.RemainingSkill);
        msg.WriteInt64(_edited.Gold);
        msg.WriteInt64(_edited.Experience);
        Net.SendMsg(msg);
    }

    private void OnClear()
    {
        ClearText(_level, _maxLevel, _str, _int, _stat, _skill, _gold, _exp, _newLevel, _newMaxLevel, _newStr, _newInt, _newStat,
                  _newSkill, _newGold, _newExp, _percent, _maxExp);
        EnableEditing(false);
        EnableExperience(false);
        EnableQuery(true);
        _delete.Enabled = false;
        _validate.Text = "Validate!";
    }
}

// "Char PK" (editor 6, dialog 105): DailyPK, TotalPK and PKPenaltyPoint of a character.
//   query  {0, 6, string char} -> {BYTE has row, BYTE daily, WORD total, DWORD points, BYTE}
//   update {1, 6, string char, BYTE daily, WORD total, DWORD points}
public sealed class CharPKPage : EditPage
{
    private readonly ComboBox _shards;
    private readonly TextBox _character, _daily, _total, _penalty, _newDaily, _newPenalty, _newTotal;
    private readonly Button _query, _update;
    private ushort _shard;
    private string _characterName = string.Empty;
    private byte _editDaily;
    private ushort _editTotal;
    private uint _editPenalty;

    public CharPKPage(SmcContext context) : base(context)
    {
        Frame(string.Empty, 7, 23, 290, 105);
        RLabel("Daily PK", 9, 60, 49, 9);
        RLabel("PK Penalty Lvl", 9, 75, 49, 9);
        RLabel("PK Penalty Point", 9, 90, 49, 9);
        CLabel("Original", 70, 37, 93, 11);
        CLabel("New", 173, 37, 93, 11);
        _daily = Off(70, 59, 93, 13);
        _total = Off(70, 74, 93, 13);
        _penalty = Off(70, 89, 93, 13);
        _newDaily = Off(173, 59, 93, 13);
        _newPenalty = Off(173, 89, 93, 13);
        _newTotal = Off(173, 74, 93, 13);
        D.Label(this, "Shard", 7, 9, 24, 9);
        D.Label(this, "CharName", 118, 9, 35, 9);
        _shards = D.Combo(this, 31, 7, 82, 82);
        _character = D.Edit(this, 154, 7, 94, 13);
        _query = D.Button(this, "Query", 253, 7, 44, 13, (_, _) => OnQuery());
        _update = D.Button(this, "Update", 191, 109, 97, 13, (_, _) => OnUpdate());
        D.Button(this, "Clear", 137, 109, 51, 13, (_, _) => OnClear());
        FillShards(_shards, 0);
        EnableUpdate(false);
    }

    public void ResetControls()
    {
        EnableUpdate(false);
        EnableQuery(true);
    }

    public void Destroy()
    {
        _shard = 0;
        _characterName = string.Empty;
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Get PK Information.");
            return;
        }
        _editDaily = msg.ReadByte();
        _editTotal = msg.ReadUInt16();
        _editPenalty = msg.ReadUInt32();
        msg.ReadByte();
        _daily.Text = EditNumber.Unsigned(_editDaily);
        _total.Text = EditNumber.Unsigned(_editTotal);
        _penalty.Text = EditNumber.Unsigned(_editPenalty);
        _newDaily.Text = _daily.Text;
        _newTotal.Text = _total.Text;
        _newPenalty.Text = _penalty.Text;
        EnableUpdate(true);
        EnableQuery(false);
    }

    public void OnUpdateReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nResult = msg.ReadInt32();
        msg.ReadByte();
        if (nResult != 1)
        {
            Fatal($"Failed To Update Character PK Data: {(nResult == -1 ? "Not Existing Name" : "Unknown Error!")}");
            return;
        }
        _daily.Text = _newDaily.Text;
        _total.Text = _newTotal.Text;
        _penalty.Text = _newPenalty.Text;
        EnableUpdate(true);
        EnableQuery(true);
    }

    private void EnableQuery(bool bEnable) => Enable(bEnable, _character, _query, _shards);

    private void EnableUpdate(bool bEnable) => Enable(bEnable, _newDaily, _newTotal, _newPenalty, _update);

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
        Msg msg = EditMsg.New(shard, 0, 6);
        msg.WriteString(_characterName);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    private void OnUpdate()
    {
        if (!EditNumber.Byte(_newDaily.Text, out byte byDaily))
            return;
        _editDaily = byDaily;
        if (!EditNumber.UInt16(_newTotal.Text, out ushort wTotal))
            return;
        _editTotal = wTotal;
        if (!EditNumber.UInt32(_newPenalty.Text, out uint dwPenalty))
            return;
        _editPenalty = dwPenalty;
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 6);
        msg.WriteString(_characterName);
        msg.WriteByte(_editDaily);
        msg.WriteUInt16(_editTotal);
        msg.WriteUInt32(_editPenalty);
        Net.SendMsg(msg);
        EnableUpdate(false);
    }

    // Keeps the queried name (as the original).
    private void OnClear()
    {
        EnableUpdate(false);
        EnableQuery(true);
        ClearText(_character, _daily, _total, _penalty, _newDaily, _newTotal, _newPenalty);
        _editDaily = 0;
        _editTotal = 0;
        _editPenalty = 0;
    }
}

// "Char TimedJob" (editor 12, dialog 115): the timed jobs of a character; the right-click menu
// removes one.
//   query  {0, 12, string char} -> {BYTE has row, DWORD id, BYTE category, DWORD job ID,
//          LONG time to keep, LONG data[8]}... 0
//   remove {1, 12, BYTE 1, string char, DWORD id, BYTE category, DWORD job ID}
public sealed class CharTimedJobPage : EditPage
{
    private static readonly string[] s_categories =
    [
        "TIMEDJOB_CATEGORY_KEEP_SKILL", "TIMEDJOB_CATEGORY_RESTRICTION", "TIMEDJOB_CATEGORY_PENALTY",
        "TIMEDJOB_CATEGORY_PREMIUM_EXP_ITEM", "TIMEDJOB_CATEGORY_EXPDATE_LIMITED_JOB", "TIMEDJOB_CATEGORY_COMPOSITE_ITEM",
        "TIMEDJOB_CATEGORY_COOLTIME", "TIMEDJOB_CATEGORY_SPECIAL_TRADE", "TIMEDJOB_CATEGORY_PET_SKILL_ITEM",
        "TIMEDJOB_CATEGORY_PREMIUM_SP_ITEM", "TIMEDJOB_CATEGORY_CHAR_PARAM_KEEPER",
    ];

    private static readonly string[] s_penalties =
    [
        "PENALTY_TYPE_PK", "PENALTY_TYPE_GUILD_ENTRY", "PENALTY_TYPE_TRIJOB_ENTRY",
        "PENALTY_TYPE_COOLTIME_BY_CALL_GUILDMEMBERS_ITEM", "PENALTY_TYPE_MERCENARY_SUMMON_DISABLE",
        "PENALTY_TYPE_USE_SIEGE_PORTAL", "", "PENALTY_TYPE_TRAINING_CAMP_TIME_PENALTY_DISSOLVATION",
        "PENALTY_TYPE_TRAINING_CAMP_TIME_PENALTY_BAN_MEMBER", "PENALTY_TYPE_TRAINING_CAMP_TIME_PENALTY_APPRENTICE_SECEDE",
        "PENALTY_TYPE_TRAINING_CAMP_TIME_PENALTY_SUB_MENTOR_SECEDE", "PENALTY_TYPE_ERROR_COUPON",
    ];

    private sealed class Row
    {
        public byte Category;
        public uint JobId;
        public int TimeToKeep;
        public readonly int[] Data = new int[8];
    }

    private readonly ComboBox _shards;
    private readonly TextBox _character;
    private readonly Button _query;
    private readonly ListView _jobs;
    private readonly Dictionary<uint, Row> _rows = [];
    private ushort _shard;
    private string _characterName = string.Empty;

    public CharTimedJobPage(SmcContext context) : base(context)
    {
        _shards = D.Combo(this, 32, 15, 62, 82);
        _character = D.Edit(this, 155, 15, 71, 12);
        _query = D.Button(this, "Query", 232, 15, 33, 12, (_, _) => OnQuery());
        _jobs = PluginUtil.Anchor(D.List(this, 7, 33, 439, 219, ("ID", 50), ("Category", 150), ("JobID", 150), ("TimeToKeep", 100),
            ("Data1", 50), ("Data2", 50), ("Data3", 50), ("Data4", 50), ("Data5", 50), ("Data6", 50), ("Data7", 50), ("Data8", 50)));
        _jobs.MultiSelect = true;
        D.Label(this, "CharName", 117, 15, 36, 8);
        D.Label(this, "Shard", 10, 16, 22, 8);
        // The second shard is selected (as the original; none when there is only one).
        FillShards(_shards, 1);
        EditUi.OnRightClick(_jobs, OnContextMenu);
    }

    public void Destroy() => Clear();

    public void ResetControls() => EnableQuery(true);

    private void EnableQuery(bool bEnable) => Enable(bEnable, _character, _query, _shards);

    private void Clear()
    {
        _jobs.Items.Clear();
        _rows.Clear();
        _shard = 0;
        _characterName = string.Empty;
    }

    private void OnQuery()
    {
        Clear();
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
            Warning("Cannot find shard information");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 12);
        msg.WriteString(_characterName);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    // A row of an unknown category ends the reading (as the original).
    public void OnQueryReply(MassiveMsg msg)
    {
        ResetControls();
        _jobs.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                uint dwId = msg.ReadUInt32();
                Row row = new() { Category = msg.ReadByte() };
                if (row.Category >= s_categories.Length)
                    return;
                row.JobId = msg.ReadUInt32();
                row.TimeToKeep = msg.ReadInt32();
                for (int i = 0; i < 8; ++i)
                    row.Data[i] = msg.ReadInt32();
                ListViewItem item = Lists.AddRow(_jobs, dwId, (int)dwId, $"[{s_categories[row.Category]}]", $"[{DescribeJob(row)}]",
                                                 row.TimeToKeep);
                foreach (int nData in row.Data)
                    item.SubItems.Add(nData.ToString());
                // The first row of an ID is kept.
                _rows.TryAdd(dwId, row);
            }
        }
        finally
        {
            _jobs.EndUpdate();
        }
    }

    // The name of the job: a skill of SkillData (keep skill, a cooltime other than 100) or an item
    // of ItemData. A cooltime job other than 100 becomes job 200 (as the original, which then
    // sends 200 in a removal).
    private static string DescribeJob(Row row)
    {
        uint dwKey = row.JobId;
        bool bSkill = false;
        switch (row.Category)
        {
            case 0:
                bSkill = true;
                break;
            case 2:
                return dwKey < s_penalties.Length ? s_penalties[dwKey] : "Unknown";
            case 3 or 5 or 6 or 8 or 9 or 10:
                break;
            default:
                return "Unknown";
        }
        GameRefData? data = GameRefData.Instance;
        if (data != null)
        {
            if (row.Category == 6)
            {
                bSkill = dwKey != 100;
                if (bSkill)
                    row.JobId = 200;
                dwKey = (uint)row.Data[0];
            }
            if (bSkill)
            {
                RefSkill? skill = data.GetSkill(dwKey);
                if (skill != null)
                    return skill.BasicName;
            }
            else
            {
                RefObjItem? item = data.GetItem(dwKey);
                if (item != null)
                    return item.ObjName128;
            }
        }
        return $"JOBID[{(int)row.JobId}]";
    }

    private void OnContextMenu()
    {
        if (_jobs.SelectedItems.Count == 0)
            return;
        uint dwId = _jobs.SelectedItems[0].Tag is uint id ? id : 0;
        Row? row = _rows.GetValueOrDefault(dwId);
        EditUi.ShowMenu(this, ("Remove Selected Item", true, () =>
        {
            if (row == null || !Confirm("CAUTION: DELETE TimedJob. continue?", "SMC_WARNING"))
                return;
            CertShard? shard = Arch.FindShard(_shard);
            if (shard == null)
            {
                Warning("Cannot find shard information");
                return;
            }
            Msg msg = EditMsg.New(shard, 1, 12);
            msg.WriteByte(1);
            msg.WriteString(_characterName);
            msg.WriteUInt32(dwId);
            msg.WriteByte(row.Category);
            msg.WriteUInt32(row.JobId);
            Net.SendMsg(msg);
        }));
    }
}

// "Occupation" (editor 7, dialog 113): the job of a character.
//   query  {0, 7, string char} -> {BYTE has row, BYTE type, BYTE level, DWORD exp, DWORD
//          contribution, DWORD reward, BYTE}
//   update {1, 7, string char, BYTE type, BYTE level, DWORD exp, DWORD contribution, DWORD reward}
public sealed class CharTrijobPage : EditPage
{
    private readonly ComboBox _shards, _jobTypes, _levels;
    private readonly TextBox _character, _level, _exp, _newExp, _jobType, _contribution, _newContribution, _reward, _newReward;
    private readonly Button _query, _update;
    private ushort _shard;
    private string _characterName = string.Empty;
    private byte _editJobType, _editLevel;

    private static string TypeName(byte byType) => byType switch
    {
        0 => "None",
        1 => "Trader",
        2 => "Robber",
        3 => "Hunter",
        _ => string.Empty,
    };

    private static string LevelName(byte byLevel) => byLevel is >= 1 and <= 7 ? byLevel.ToString() : string.Empty;

    public CharTrijobPage(SmcContext context) : base(context)
    {
        D.Label(this, "Shard", 7, 9, 24, 9);
        D.Label(this, "CharName", 120, 9, 35, 9);
        _shards = D.Combo(this, 31, 7, 82, 63);
        _character = D.Edit(this, 156, 7, 94, 13);
        _query = D.Button(this, "Query", 251, 7, 47, 13, (_, _) => OnQuery());
        RLabel("Level", 22, 71, 53, 9);
        _level = Off(87, 69, 94, 13);
        CLabel("Original", 86, 34, 94, 11);
        CLabel("New", 197, 34, 94, 11);
        RLabel("Exp", 22, 86, 53, 9);
        _exp = Off(87, 84, 94, 13);
        _newExp = Off(197, 84, 94, 13);
        RLabel("JobType", 22, 56, 53, 9);
        _jobType = Off(87, 54, 94, 13);
        _levels = D.Combo(this, 197, 70, 94, 59);
        _jobTypes = D.Combo(this, 197, 55, 94, 74);
        RLabel("Contribution", 22, 101, 53, 9);
        _contribution = Off(87, 100, 94, 13);
        _newContribution = Off(197, 100, 94, 13);
        _update = D.Button(this, "Update", 195, 139, 97, 13, (_, _) => OnUpdate());
        D.Button(this, "Clear", 139, 139, 51, 13, (_, _) => OnClear());
        Frame(string.Empty, 7, 25, 291, 131);
        RLabel("Reward", 22, 117, 53, 9);
        _reward = Off(88, 116, 94, 13);
        _newReward = Off(198, 116, 94, 13);
        FillShards(_shards, 0);
        for (byte byType = 0; byType < 4; ++byType)
            AddComboItem(_jobTypes, TypeName(byType), byType);
        SelectPrefix(_jobTypes, TypeName(0));
        for (byte byLevel = 1; byLevel <= 7; ++byLevel)
            AddComboItem(_levels, LevelName(byLevel), byLevel);
        SelectPrefix(_levels, LevelName(1));
        EnableUpdate(false);
    }

    public void ResetControls()
    {
        EnableUpdate(false);
        EnableQuery(true);
    }

    public void Destroy()
    {
        _shard = 0;
        _characterName = string.Empty;
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Get Character Trijob Information.");
            return;
        }
        byte byType = msg.ReadByte(), byLevel = msg.ReadByte();
        uint dwExp = msg.ReadUInt32(), dwContribution = msg.ReadUInt32(), dwReward = msg.ReadUInt32();
        msg.ReadByte();
        _editJobType = byType;
        _editLevel = byLevel;
        _jobType.Text = TypeName(byType);
        _level.Text = EditNumber.Unsigned(byLevel);
        _exp.Text = EditNumber.Unsigned(dwExp);
        _contribution.Text = EditNumber.Unsigned(dwContribution);
        _reward.Text = EditNumber.Unsigned(dwReward);
        SelectPrefix(_jobTypes, TypeName(byType));
        SelectPrefix(_levels, LevelName(byLevel));
        _newExp.Text = EditNumber.Unsigned(dwExp);
        _newContribution.Text = EditNumber.Unsigned(dwContribution);
        _newReward.Text = EditNumber.Unsigned(dwReward);
        EnableUpdate(true);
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
            _jobType.Text = TypeName(_editJobType);
            _level.Text = LevelName(_editLevel);
            _exp.Text = _newExp.Text;
            _contribution.Text = _newContribution.Text;
            _reward.Text = _newReward.Text;
            EnableUpdate(true);
            EnableQuery(true);
            return;
        }
        Fatal($"Failed To Update Character Occupation: {(nStatus == -1 ? "Not Existing Name" : "Unknown Error!")}");
    }

    private void EnableQuery(bool bEnable) => Enable(bEnable, _character, _query, _shards);

    private void EnableUpdate(bool bEnable) => Enable(bEnable, _jobTypes, _levels, _newExp, _newContribution, _newReward, _update);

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
        // An unknown shard is refused (the original uses the NULL).
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return;
        }
        Msg msg = EditMsg.New(shard, 0, 7);
        msg.WriteString(_characterName);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    private void OnUpdate()
    {
        _editJobType = (byte)ComboData(_jobTypes);
        _editLevel = (byte)ComboData(_levels);
        if (!EditNumber.UInt32(_newExp.Text, out uint dwExp) || !EditNumber.UInt32(_newContribution.Text, out uint dwContribution)
            || !EditNumber.UInt32(_newReward.Text, out uint dwReward))
            return;
        // An unknown shard is refused (the original uses the NULL).
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 7);
        msg.WriteString(_characterName);
        msg.WriteByte(_editJobType);
        msg.WriteByte(_editLevel);
        msg.WriteUInt32(dwExp);
        msg.WriteUInt32(dwContribution);
        msg.WriteUInt32(dwReward);
        Net.SendMsg(msg);
        EnableUpdate(false);
    }

    private void OnClear()
    {
        EnableUpdate(false);
        EnableQuery(true);
        ClearText(_character, _jobType, _level, _exp, _contribution, _reward);
        SetSelection(_jobTypes, 0);
        SetSelection(_levels, 0);
        ClearText(_newExp, _newContribution, _newReward);
        _editJobType = 0;
        _editLevel = 0;
    }
}

// "Occupation Nick" (editor 14, dialog 118): the job nickname of a character.
//   query  {0, 14, string char} -> {BYTE has row, char[17] nickname, BYTE}
//   update {1, 14, string char, string nickname}
public sealed class TrijobNickPage : EditPage
{
    private readonly ComboBox _shards;
    private readonly TextBox _character, _currentNick, _newNick;
    private readonly Button _query, _update;
    private ushort _shard;
    private string _characterName = string.Empty, _nickname = string.Empty;

    public TrijobNickPage(SmcContext context) : base(context)
    {
        D.Label(this, "Shard", 7, 9, 24, 9);
        D.Label(this, "CharName", 120, 9, 35, 9);
        _shards = D.Combo(this, 31, 7, 82, 63);
        _character = D.Edit(this, 156, 7, 94, 13);
        _query = D.Button(this, "Query", 251, 7, 47, 13, (_, _) => OnQuery());
        RLabel("New Trijob NickName", 27, 52, 68, 9);
        _newNick = Off(103, 50, 131, 13);
        RLabel("Trijob Nickname", 27, 37, 68, 9);
        _currentNick = Off(103, 35, 131, 13);
        _update = D.Button(this, "Update", 179, 69, 56, 13, (_, _) => OnUpdate());
        D.Button(this, "Clear", 123, 69, 51, 13, (_, _) => OnClear());
        Frame(string.Empty, 7, 25, 291, 65);
        FillShards(_shards, 0);
        EnableUpdate(false);
    }

    public void ResetControls()
    {
        EnableUpdate(false);
        EnableQuery(true);
    }

    public void Destroy()
    {
        _shard = 0;
        _characterName = string.Empty;
        _nickname = string.Empty;
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Get Character Trijob Nickname.");
            return;
        }
        // Cut at its 17 bytes (the original does not terminate it).
        string nickname = msg.ReadFixedString(17);
        msg.ReadByte();
        _nickname = nickname;
        if (_nickname.Length == 0)
        {
            Warning("This character does not have any trijob nickname!");
            return;
        }
        _currentNick.Text = _nickname;
        _newNick.Text = _nickname;
        EnableUpdate(true);
        EnableQuery(false);
    }

    public void OnUpdateReply(MassiveMsg msg)
    {
        if (msg.ReadByte() == 0)
        {
            Fatal("Failed To Execute Query");
            return;
        }
        int nResult = msg.ReadInt32();
        msg.ReadByte();
        if (nResult == 1)
        {
            _currentNick.Text = _nickname;
            _newNick.Text = _nickname;
            EnableUpdate(true);
            EnableQuery(true);
            return;
        }
        string error = nResult switch
        {
            -2 => "Failed to update Nick Name",
            -1 => "Dulplicated Nick Name",
            _ => "Unknown Error!",
        };
        Fatal($"Failed To Update Character Trijob Nickname: {error}");
    }

    private void EnableQuery(bool bEnable) => Enable(bEnable, _character, _query, _shards);

    private void EnableUpdate(bool bEnable) => Enable(bEnable, _newNick, _update);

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
        Msg msg = EditMsg.New(shard, 0, 14);
        msg.WriteString(_characterName);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    private void OnUpdate()
    {
        _nickname = _newNick.Text;
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("please select shard");
            return;
        }
        Msg msg = EditMsg.New(shard, 1, 14);
        msg.WriteString(_characterName);
        msg.WriteString(_nickname);
        Net.SendMsg(msg);
        EnableUpdate(false);
    }

    private void OnClear()
    {
        EnableUpdate(false);
        EnableQuery(true);
        _characterName = string.Empty;
        _nickname = string.Empty;
        ClearText(_character, _currentNick, _newNick);
    }
}
