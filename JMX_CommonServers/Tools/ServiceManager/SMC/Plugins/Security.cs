using System.Buffers.Binary;
using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// An account of the console as _QueryUser gives it and 0x7401 / 0x7403 send it (0x206 bytes; the
// GlobalManager's SM_USER_RECORD). The hashes are 32 hex digits without terminator.
public sealed class SmcUserRecord
{
    public const int Size = 0x206;

    public byte[] Raw { get; } = new byte[Size];

    public uint Id => BinaryPrimitives.ReadUInt32LittleEndian(Raw);
    public string UserId { get => Text(4, 128); set => SetText(4, 128, value); }
    public string Name { get => Text(0xA4, 16); set => SetText(0xA4, 16, value); }
    public string Organization { get => Text(0xF4, 128); set => SetText(0xF4, 128, value); }
    public string Role { get => Text(0x174, 128); set => SetText(0x174, 128, value); }
    public byte PrimaryGroup { get => Raw[0x1F4]; set => Raw[0x1F4] = value; }
    public byte ContentGroup { get => Raw[0x1F5]; set => Raw[0x1F5] = value; }
    public string GrantedIP => Text(0x1F6, 16);

    public void SetPasswordMD5(string text) => SetMD5(0x84, text);
    public void SetSSNumber1MD5(string text) => SetMD5(0xB4, text);
    public void SetSSNumber2MD5(string text) => SetMD5(0xD4, text);

    private string Text(int nOffset, int nLen) => Ansi.GetFixedString(Raw.AsSpan(nOffset, nLen));
    private void SetText(int nOffset, int nLen, string text) => Ansi.SetFixedString(Raw.AsSpan(nOffset, nLen), text);

    // The 32 hex digits of the text's MD5 (no terminator).
    private void SetMD5(int nOffset, string text) =>
        Encoding.ASCII.GetBytes(Program.Md5Hex(text)).CopyTo(Raw.AsSpan(nOffset, 32));
}

// The dialog "User Property" (template 105): add an account, change its security groups, or
// change its password (and the second part of the SS number).
public sealed class UserPropertyForm : Form
{
    public const int ModeAdd = 0;
    public const int ModeChangeGroup = 1;
    public const int ModeChangePassword = 2;

    private readonly SmcArchitecture _arch;
    private readonly int _nMode;
    private readonly TextBox _userId, _password, _retype, _name, _ss1, _ss2, _organization, _role, _grantedIP;
    private readonly ComboBox _primary, _content;

    public SmcUserRecord User { get; }

    public UserPropertyForm(SmcArchitecture arch, int nMode, SmcUserRecord? user)
    {
        _arch = arch;
        _nMode = nMode;
        User = user ?? new SmcUserRecord();
        Dlu d = Dlu.Default;
        Text = "User Property";
        Font = Dlu.DefaultFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = d.Size(247, 199);
        _userId = d.Edit(this, 84, 7, 156, 14);
        _password = d.Edit(this, 84, 24, 107, 14, bPassword: true);
        _retype = d.Edit(this, 84, 41, 107, 14, bPassword: true);
        _name = d.Edit(this, 84, 58, 156, 14);
        _ss1 = d.Edit(this, 84, 75, 67, 14);
        _ss2 = d.Edit(this, 170, 75, 70, 14, bPassword: true);
        _organization = d.Edit(this, 84, 93, 156, 14);
        _role = d.Edit(this, 84, 110, 156, 14);
        _primary = d.Combo(this, 84, 127, 156, 214);
        _content = d.Combo(this, 84, 142, 156, 227);
        Button ok = d.Button(this, "OK", 138, 178, 50, 14, (_, _) => OnOK());
        Button cancel = d.Button(this, "Cancel", 190, 178, 50, 14);
        cancel.DialogResult = DialogResult.Cancel;
        d.Label(this, "UserID", 7, 7, 72, 8);
        d.Label(this, "Password", 7, 24, 72, 8);
        d.Label(this, "Retype Password", 7, 41, 72, 8);
        d.Label(this, "SSNumber", 7, 75, 72, 8);
        d.Label(this, "-", 157, 75, 9, 8);
        d.Label(this, "Organization", 7, 93, 72, 8);
        d.Label(this, "Role", 7, 110, 72, 8);
        d.Label(this, "PrimarySecurityGroup", 7, 127, 72, 8);
        d.Label(this, "ContentSecurityGroup", 7, 142, 72, 8);
        d.Label(this, "Granted IP Address", 7, 158, 72, 8);
        d.Label(this, "Name", 7, 58, 72, 8);
        _grantedIP = d.Edit(this, 84, 158, 105, 15);
        AcceptButton = ok;
        CancelButton = cancel;

        foreach (CertDataGroup group in arch.SecurityGroups)
        {
            _primary.Items.Add(new PluginPage.ComboItem(group.Name, group.Id));
            _content.Items.Add(new PluginPage.ComboItem(group.Name, group.Id));
        }
        if (nMode == ModeAdd)
            return;
        _userId.Text = User.UserId;
        _name.Text = User.Name;
        _organization.Text = User.Organization;
        _role.Text = User.Role;
        _grantedIP.Text = User.GrantedIP;
        foreach (Control control in new Control[] { _userId, _name, _organization, _role, _grantedIP, _ss1 })
            control.Enabled = false;
        if (nMode == ModeChangeGroup)
        {
            _ss2.Enabled = false;
            _retype.Enabled = false;
            _password.Enabled = false;
        }
        else
        {
            _primary.Enabled = false;
            _content.Enabled = false;
        }
        SelectGroup(_primary, User.PrimaryGroup);
        SelectGroup(_content, User.ContentGroup);
    }

    private void SelectGroup(ComboBox combo, byte byGroupId)
    {
        CertDataGroup? group = _arch.FindSecurityGroup(byGroupId);
        combo.SelectedIndex = group == null ? -1 : combo.FindStringExact(group.Name);
    }

    private bool GetSelectedGroup(ComboBox combo, out byte byGroupId)
    {
        byGroupId = 0;
        if ((combo.SelectedItem as PluginPage.ComboItem)?.Data is not byte by || _arch.FindSecurityGroup(by) == null)
            return false;
        byGroupId = by;
        return true;
    }

    private static bool Fits(string text, int nMax) => text.Length != 0 && Ansi.Encoding.GetByteCount(text) <= nMax;

    // Checks the fields of the mode and writes them into the account (the password and the SS
    // numbers as MD5 hex digits). The granted IP is not read (as the original).
    private void OnOK()
    {
        if (!Fits(_userId.Text, 127))
        {
            Invalid();
            return;
        }
        User.UserId = _userId.Text;
        if (_nMode == ModeChangePassword || _nMode == ModeAdd)
        {
            if (!Fits(_password.Text, 31))
            {
                Invalid();
                return;
            }
            User.SetPasswordMD5(_password.Text);
            if (!Fits(_retype.Text, 31))
            {
                Invalid();
                return;
            }
            if (_password.Text != _retype.Text)
            {
                MessageBox.Show(this, "password and retyped password is different", "warnning", MessageBoxButtons.OK,
                                MessageBoxIcon.Exclamation);
                return;
            }
            if (!Fits(_ss2.Text, 31))
            {
                Invalid();
                return;
            }
            User.SetSSNumber2MD5(_ss2.Text);
        }
        if (_nMode == ModeAdd)
        {
            if (!Fits(_name.Text, 15) || !Fits(_ss1.Text, 31) || !Fits(_ss2.Text, 31) || !Fits(_organization.Text, 127) ||
                !Fits(_role.Text, 127))
            {
                Invalid();
                return;
            }
            User.Name = _name.Text;
            User.SetSSNumber1MD5(_ss1.Text);
            User.SetSSNumber2MD5(_ss2.Text);
            User.Organization = _organization.Text;
            User.Role = _role.Text;
        }
        if (_nMode == ModeAdd || _nMode == ModeChangeGroup)
        {
            if (!GetSelectedGroup(_primary, out byte byPrimary) || !GetSelectedGroup(_content, out byte byContent))
            {
                Invalid();
                return;
            }
            User.PrimaryGroup = byPrimary;
            User.ContentGroup = byContent;
        }
        DialogResult = DialogResult.OK;
    }

    private void Invalid() =>
        MessageBox.Show(this, "error at some field (empty or text size exceeded)\n\n please input all field", "warnning",
                        MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
}

// Security (SMPlugins\Security.dll): "User Security" lists the console's accounts (0x7400) and
// adds, deletes or edits one (0x7401..0x7403); "Security Description" shows the security
// descriptions, the groups and the descriptions assigned to the selected group, and adds,
// deletes, edits, assigns or unassigns a description (0x7300, 0x7301, 0x7307, 0x7304, 0x7305).
// Adding or deleting a group is blocked. The division manager answers each job and sends the
// refreshed security data (0x3306).
public sealed class Security : PluginPage
{
    public const ushort MsgAddDescReq = 0x7300;
    public const ushort MsgDeleteDescReq = 0x7301;
    public const ushort MsgAddAssignReq = 0x7304;
    public const ushort MsgDeleteAssignReq = 0x7305;
    public const ushort MsgModifyDescReq = 0x7307;
    public const ushort MsgSecurityData = 0x3306;
    public const ushort MsgQueryUserReq = 0x7400;
    public const ushort MsgAddUserReq = 0x7401;
    public const ushort MsgDeleteUserReq = 0x7402;
    public const ushort MsgModifyUserReq = 0x7403;
    public const ushort MsgQueryUserAck = 0xB400;

    private static readonly Dictionary<ushort, string> s_jobNames = new()
    {
        [0xB300] = "Add SecurityDescription",
        [0xB301] = "Delete SecurityDescription",
        [0xB302] = "Add SecurityDescriptionGroup",
        [0xB303] = "Delete SecurityDescriptionGroup",
        [0xB304] = "Add SecurityDescriptionGroupAssign",
        [0xB305] = "Delete SecurityDescriptionGroupAssign",
        [0xB307] = "Modify SecurityDescription",
    };

    private readonly ListView _descList;
    private readonly ListView _groupList;
    private readonly ListView _assignList;
    private readonly TextBox _query;
    private readonly ListView _userList;
    private readonly TabPage _userPage;
    private readonly List<SmcUserRecord> _users = [];
    private bool _bJobPending;
    private int _nGroupSelection = -1;

    public override string Name => "Security";

    public Security(SmcContext context) : base(context)
    {
        foreach (ushort wOpcode in s_jobNames.Keys)
            RegisterHandler(wOpcode, OnJobAck);
        RegisterMassiveHandler(MsgSecurityData, _ => OnSecurityData());
        RegisterMassiveHandler(MsgQueryUserAck, OnQueryUserAck);
        RegisterHandler(0xB401, msg => LogUserJobAck(msg, "^4add user^0 succeeded", "add user fail"));
        RegisterHandler(0xB402, msg => LogUserJobAck(msg, "^4delete user^0 succeeded", "delete user fail"));
        RegisterHandler(0xB403, msg => LogUserJobAck(msg, "^4modify user^0 succeeded", "modify user fail"));

        TabControl tabs = new() { Dock = DockStyle.Fill };
        Controls.Add(tabs);

        // "User Security" (IDD_USER_SECURITY_GROUP, 543 x 306)
        _userPage = new TabPage("User Security") { Font = Font };
        tabs.TabPages.Add(_userPage);
        _query = D.Edit(_userPage, 7, 7, 84, 12);
        D.Button(_userPage, "Query", 93, 7, 50, 13, (_, _) => OnQuery());
        _userList = PluginUtil.Anchor(D.List(_userPage, 7, 22, 527, 277,
            ("Serial", 50), ("UserID", 100), ("Password", 50), ("Name", 80), ("SSNumber1", 50), ("SSNumber2", 50),
            ("Organization", 90), ("RoleDesc", 110), ("PrimarySecurityID", 130), ("ContentSecurityID", 130),
            ("GrantedSecurityIP", 130)));
        _userList.GridLines = false;
        _userList.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                OnUserMenu(e.Location);
        };
        D.Button(_userPage, "CopyToClipboard", 145, 7, 63, 13, (_, _) => OnCopy());

        // "Security Description" (IDD_SECURITY_DESCRIPTION, 586 x 257)
        TabPage descPage = new("Security Description") { Font = Font };
        tabs.TabPages.Add(descPage);
        _groupList = D.List(descPage, 7, 19, 220, 231, ("Index", 50), ("Name", 120), ("Description", 150));
        _groupList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        _assignList = D.List(descPage, 231, 19, 99, 231, ("Description", 160));
        _assignList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        _descList = D.List(descPage, 335, 19, 244, 231, ("Index", 50), ("Name", 150), ("Description", 200));
        _descList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        foreach (ListView list in new[] { _groupList, _assignList, _descList })
            list.GridLines = false;
        D.Label(descPage, "Security Description Group", 7, 7, 100, 8);
        D.Label(descPage, "Assigned Description", 231, 7, 99, 8);
        D.Label(descPage, "Security Description", 335, 7, 125, 8);
        _groupList.SelectedIndexChanged += (_, _) =>
        {
            if (Lists.SelectedTag<CertDataGroup>(_groupList) is CertDataGroup group)
                FillAssignList(group);
        };
        _groupList.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) OnGroupMenu(e.Location); };
        _assignList.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) OnAssignMenu(e.Location); };
        _descList.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) OnDescriptionMenu(e.Location); };
        FillDescriptionList();
        FillGroupList();
    }

    // The description page's handler first, then the user page's (as the original).
    public override bool OnMsg(Msg? msg, MassiveMsg? massive) => base.OnMsg(msg, massive);

    // ---------------------------------------------------------------------------------------
    // Security Description

    private void FillDescriptionList()
    {
        _descList.Items.Clear();
        foreach (CertDataSetting desc in Arch.SecurityDescs)
            Lists.AddRow(_descList, desc, desc.Value, desc.Name, desc.Desc);
    }

    private void FillGroupList()
    {
        _groupList.Items.Clear();
        foreach (CertDataGroup group in Arch.SecurityGroups)
            Lists.AddRow(_groupList, group, group.Id, group.Name, group.Desc);
    }

    private void FillAssignList(CertDataGroup group)
    {
        _assignList.Items.Clear();
        foreach (CertDataGroupIP assign in Arch.SecurityGroupAssigns.Where(a => a.GroupId == group.Id))
        {
            CertDataSetting? desc = Arch.SecurityDescs.FirstOrDefault(d => d.Value == assign.IP);
            if (desc == null)
            {
                Fatal($"cannot find security description [{assign.IP}]");
                continue;
            }
            Lists.AddRow(_assignList, assign, desc.Name);
        }
    }

    private bool JobPending()
    {
        if (!_bJobPending)
            return false;
        Warning("antoher operation is in progress : ^2wait response");
        return true;
    }

    private void OnDescriptionMenu(Point location)
    {
        ContextMenuStrip menu = new();
        menu.Items.Add("Add SecurityDesciprtion", null, (_, _) => AddDescription());
        if (Lists.SelectedTag<CertDataSetting>(_descList) is CertDataSetting desc)
        {
            menu.Items.Add($"Delete [{desc.Name}]", null, (_, _) => DeleteDescription(desc));
            menu.Items.Add($"Edit Description [{desc.Name}]", null, (_, _) => EditDescription(desc));
            if (Lists.SelectedTag<CertDataGroup>(_groupList) is CertDataGroup group)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add($"Assign [{desc.Name}] ==> [{group.Name}]", null, (_, _) => Assign(desc, group));
            }
        }
        menu.Show(_descList, location);
    }

    private void AddDescription()
    {
        using FieldDialog dlg = new("Add SecurityDescription", 187, [("Name", null, false), ("Description", null, false)]);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;
        if (Arch.SecurityDescs.Any(d => string.Equals(d.Name, dlg["Name"], StringComparison.OrdinalIgnoreCase)))
        {
            Warning("cannot add security description : ^2same name exists");
            return;
        }
        if (JobPending())
            return;
        Msg msg = new(MsgAddDescReq);
        msg.WriteString(dlg["Name"]);
        msg.WriteString(dlg["Description"]);
        Net.SendMsg(msg);
        _bJobPending = true;
    }

    private void DeleteDescription(CertDataSetting desc)
    {
        if (MessageBox.Show("are you sure?", "warnnig", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        CertDataGroupIP? assigned = Arch.SecurityGroupAssigns.FirstOrDefault(a => a.IP == desc.Value);
        if (assigned != null)
        {
            Warning("cannot delete security description : ^2description is assigned by security group [^4" +
                    $"{Arch.FindSecurityGroup(assigned.GroupId)?.Name ?? string.Empty}^2]");
            return;
        }
        if (JobPending())
            return;
        Msg msg = new(MsgDeleteDescReq);
        msg.WriteUInt32(desc.Value);
        Net.SendMsg(msg);
        _bJobPending = true;
    }

    private void Assign(CertDataSetting desc, CertDataGroup group)
    {
        if (Arch.IsSecurityGroupAllowed(group.Id, desc.Value))
        {
            Warning("cannot append security description : ^2description already assigned");
            return;
        }
        if (JobPending())
            return;
        Msg msg = new(MsgAddAssignReq);
        msg.WriteByte(group.Id);
        msg.WriteUInt32(desc.Value);
        Net.SendMsg(msg);
        _bJobPending = true;
        _nGroupSelection = _groupList.SelectedIndices.Count != 0 ? _groupList.SelectedIndices[0] : -1;
    }

    // Only the description can change; the name is shown disabled. The pending job is not
    // checked here (as the original).
    private void EditDescription(CertDataSetting desc)
    {
        using FieldDialog dlg = new("Add SecurityDescription", 187, [("Name", desc.Name, true), ("Description", desc.Desc, false)]);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;
        Msg msg = new(MsgModifyDescReq);
        msg.WriteUInt32(desc.Value);
        msg.WriteString(dlg["Description"]);
        Net.SendMsg(msg);
        _bJobPending = true;
    }

    private void OnGroupMenu(Point location)
    {
        ContextMenuStrip menu = new();
        void Blocked() => MessageBox.Show("this operation is blocked\n\nask to server developer for manual oeration", "warnning",
                                          MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
        menu.Items.Add("Add Group", null, (_, _) => Blocked());
        if (_groupList.SelectedItems.Count != 0)
            menu.Items.Add("Delete Group", null, (_, _) => Blocked());
        menu.Show(_groupList, location);
    }

    private void OnAssignMenu(Point location)
    {
        if (_groupList.Items.Count == 0 || Lists.SelectedTag<CertDataGroupIP>(_assignList) is not CertDataGroupIP assign)
            return;
        ContextMenuStrip menu = new();
        menu.Items.Add("Delete Assign", null, (_, _) =>
        {
            if (MessageBox.Show("are you sure?", "warnnig", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            if (JobPending())
                return;
            Msg msg = new(MsgDeleteAssignReq);
            msg.WriteByte(assign.GroupId);
            msg.WriteUInt32(assign.IP);
            Net.SendMsg(msg);
            _bJobPending = true;
            _nGroupSelection = _groupList.SelectedIndices.Count != 0 ? _groupList.SelectedIndices[0] : -1;
        });
        menu.Show(_assignList, location);
    }

    // {BYTE result; 2: BYTE error}.
    private void OnJobAck(Msg msg)
    {
        _bJobPending = false;
        byte byResult = msg.ReadByte();
        byte byError = byResult == 2 ? msg.ReadByte() : (byte)0;
        string job = s_jobNames.GetValueOrDefault(msg.Opcode, string.Empty);
        if (byResult == 1)
            Notify($"job success [^4{job}^0]");
        else
            Fatal($"^2job failed [^4{job}^2] : ^4{byError}");
    }

    // The console has the refreshed security data: the lists again; the assignment list is
    // emptied and the selection mark goes back to the group of the last assignment job.
    private void OnSecurityData()
    {
        _assignList.Items.Clear();
        FillDescriptionList();
        FillGroupList();
        Notify("security description data ^4refreshed");
        if (_nGroupSelection >= 0 && _nGroupSelection < _groupList.Items.Count)
            _groupList.FocusedItem = _groupList.Items[_nGroupSelection];
    }

    // ---------------------------------------------------------------------------------------
    // User Security

    private string GroupName(byte byGroupId) => Arch.FindSecurityGroup(byGroupId)?.Name ?? string.Empty;

    private void OnQuery()
    {
        string query = _query.Text;
        if (query.Length == 0)
        {
            Warning("pleaze type query statement");
            return;
        }
        Msg msg = new(MsgQueryUserReq);
        msg.WriteString(query);
        Net.SendMsg(msg);
        _userPage.Enabled = false;
    }

    private void OnUserMenu(Point location)
    {
        ContextMenuStrip menu = new();
        menu.Items.Add("Add User", null, (_, _) => EditUser(MsgAddUserReq, UserPropertyForm.ModeAdd, null));
        if (Lists.SelectedTag<SmcUserRecord>(_userList) is SmcUserRecord user)
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add($"Delete User [{user.UserId}]", null, (_, _) =>
            {
                if (!Ask("are you sure?", "warnning"))
                    return;
                Msg msg = new(MsgDeleteUserReq);
                msg.WriteUInt32(user.Id);
                Net.SendMsg(msg);
            });
            menu.Items.Add($"ChangePassword User [{user.UserId}]", null,
                           (_, _) => EditUser(MsgModifyUserReq, UserPropertyForm.ModeChangePassword, user));
            menu.Items.Add($"ChangeSecurityGroup User [{user.UserId}]", null,
                           (_, _) => EditUser(MsgModifyUserReq, UserPropertyForm.ModeChangeGroup, user));
        }
        menu.Show(_userList, location);
    }

    // When editing, the dialog writes into the list's own record (as the original).
    private void EditUser(ushort wOpcode, int nMode, SmcUserRecord? user)
    {
        using UserPropertyForm dlg = new(Arch, nMode, user);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;
        Msg msg = new(wOpcode);
        msg.WriteBytes(dlg.User.Raw);
        Net.SendMsg(msg);
    }

    // Every account, the hashes as "###", colour codes dropped.
    private void OnCopy()
    {
        if (_users.Count == 0)
        {
            Warning("there is no data to copy to clipboard");
            return;
        }
        StringBuilder text = new("Serial\tUserID\tPassword\tName\tSSNumber1\tSSNumber2\tOrganization\tRole\tPrimarySecurityGroup" +
                                 "\tContentSecurityGroup\tGrantedSecurityIP\r\n");
        foreach (SmcUserRecord user in _users)
        {
            text.Append($"{(int)user.Id}\t{user.UserId}\t###\t{user.Name}\t###\t###\t{user.Organization}\t{user.Role}\t" +
                        $"{GroupName(user.PrimaryGroup)}\t{GroupName(user.ContentGroup)}\t{user.GrantedIP}\r\n");
        }
        Clipboard.SetText(ColorText.Strip(text.ToString()));
        Notify("user list copy to clipboard");
    }

    // {BYTE result; 2: BYTE error; then (BYTE 1, account)..., BYTE 0}.
    private void OnQueryUserAck(MassiveMsg msg)
    {
        _users.Clear();
        _userList.Items.Clear();
        if (msg.ReadByte() == 2)
        {
            Fatal($"query user fail [{msg.ReadByte()}]");
            return;
        }
        _userList.BeginUpdate();
        while (msg.ReadByte() != 0)
        {
            SmcUserRecord user = new();
            msg.Read(user.Raw);
            Lists.AddRow(_userList, user, (int)user.Id, user.UserId, "###", user.Name, "###", "###", user.Organization, user.Role,
                         GroupName(user.PrimaryGroup), GroupName(user.ContentGroup), user.GrantedIP);
            _users.Add(user);
        }
        _userList.EndUpdate();
        if (_users.Count == 100)
            Warning("query user count is limited : ^2100");
        Notify($"^4{_users.Count}^0 user found");
        _userPage.Enabled = true;
    }

    private static void LogUserJobAck(Msg msg, string success, string failure)
    {
        if (msg.ReadByte() != 2)
        {
            Notify(success);
            return;
        }
        Fatal($"{failure} [{msg.ReadByte()}]");
    }
}
