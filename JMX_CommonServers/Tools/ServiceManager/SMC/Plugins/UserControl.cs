using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// SYSTEMTIME of a message (16 bytes: year, month, day of week, day, hour, minute, second, ms).
public readonly record struct SystemTime(ushort Year, ushort Month, ushort DayOfWeek, ushort Day, ushort Hour,
                                         ushort Minute, ushort Second, ushort Milliseconds)
{
    public const int Size = 16;

    public static SystemTime Read(ReadOnlySpan<byte> s) => new(
        BinaryPrimitives.ReadUInt16LittleEndian(s), BinaryPrimitives.ReadUInt16LittleEndian(s[2..]),
        BinaryPrimitives.ReadUInt16LittleEndian(s[4..]), BinaryPrimitives.ReadUInt16LittleEndian(s[6..]),
        BinaryPrimitives.ReadUInt16LittleEndian(s[8..]), BinaryPrimitives.ReadUInt16LittleEndian(s[10..]),
        BinaryPrimitives.ReadUInt16LittleEndian(s[12..]), BinaryPrimitives.ReadUInt16LittleEndian(s[14..]));

    // "%04d-%02d-%02d %s %02d:%02d:%02d" with AM / PM (12:xx stays 12 and is PM, 0:xx is AM 00).
    public string FormatAmPm()
    {
        int nHour = Hour > 12 ? Hour - 12 : Hour;
        return $"{Year:D4}-{Month:D2}-{Day:D2} {(Hour < 12 ? "AM" : "PM")} {nHour:D2}:{Minute:D2}:{Second:D2}";
    }
}

// UserControl (SMPlugins\UserControl.dll): the users logged in to the game (the division
// manager's content users, by user ID with the GlobalManager's wildcards) and a ban. 0x7200
// {string user ID} queries them (massive 0xB200 {BYTE result, (BYTE 1, DWORD IP, DWORD JID,
// BYTE IP type, string ID, BYTE content, WORD shard, SYSTEMTIME login)..., BYTE 0}); 0x7201
// {string user ID} bans one (0xB201 {BYTE result, BYTE error if 2}). 0xB41D is taken and dropped.
public sealed class UserControl : PluginPage
{
    public const ushort MsgQueryUserReq = 0x7200;
    public const ushort MsgBanUserReq = 0x7201;
    public const ushort MsgQueryUserAck = 0xB200;
    public const ushort MsgBanUserAck = 0xB201;
    public const ushort MsgIgnored = 0xB41D;
    public const int UserIdMax = 128;

    public sealed record ContentUser(uint IP, uint JID, byte IPType, string UserId, byte ContentId, ushort ShardId,
                                     SystemTime Login);

    private readonly TextBox _userId;
    private readonly ListView _list;

    public override string Name => "UserControl";

    public UserControl(SmcContext context) : base(context)
    {
        RegisterMassiveHandler(MsgQueryUserAck, OnQueryUserAck);
        RegisterHandler(MsgBanUserAck, OnBanUserAck);
        RegisterHandler(MsgIgnored, (msg, massive) => msg?.SkipRemaining());

        // A tab window with the only page "UserControl": the edit (10, 10, 250 x 20), "Query"
        // and "Ban!!" (100 x 20) and the user list below.
        TabControl tabs = new() { Dock = DockStyle.Fill };
        TabPage page = new("UserControl");
        tabs.TabPages.Add(page);
        Controls.Add(tabs);
        Font font = new("Arial", 9f);
        _userId = new TextBox { Bounds = new Rectangle(10, 10, 250, 20), Text = "*", Font = font };
        Button query = new() { Bounds = new Rectangle(265, 10, 100, 20), Text = "Query", Font = font };
        Button ban = new() { Bounds = new Rectangle(370, 10, 100, 20), Text = "Ban!!", Font = font };
        query.Click += (_, _) => OnQuery();
        ban.Click += (_, _) => OnBan();
        _list = Lists.NewReport();
        _list.GridLines = false;
        _list.AllowColumnReorder = true;
        _list.Bounds = new Rectangle(10, 40, 540, 460);
        _list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        foreach ((string text, int nWidth) in new[] { ("Index[jid]", 70), ("UserID", 150), ("Content", 80), ("Shard", 80),
                                                      ("LoginTime", 150), ("IP", 150), ("UserGrade", 150) })
            _list.Columns.Add(text, nWidth);
        _list.SelectedIndexChanged += (_, _) =>
        {
            if (_list.SelectedItems.Count != 0)
                _userId.Text = _list.SelectedItems[0].SubItems[1].Text;
        };
        page.Controls.AddRange([_userId, query, ban, _list]);
        page.Resize += (_, _) => _list.Bounds = new Rectangle(10, 40, page.ClientSize.Width - 20, page.ClientSize.Height - 50);
    }

    private void OnQuery()
    {
        string userId = _userId.Text;
        if (userId.Length == 0)
        {
            Warning("pleaze type query string : ex) *");
            return;
        }
        if (Ansi.Encoding.GetByteCount(userId) > UserIdMax)
        {
            Warning("user id is under 128");
            return;
        }
        _list.Items.Clear();
        Msg msg = new(MsgQueryUserReq);
        msg.WriteString(userId);
        Net.SendMsg(msg);
    }

    // Needs "ConcurrentUser_BAN"; asks for confirmation.
    private void OnBan()
    {
        if (!Arch.HasPermission("ConcurrentUser_BAN"))
        {
            Warning("permission denied");
            return;
        }
        string userId = _userId.Text;
        if (userId.Length == 0)
        {
            Warning("please type user id");
            return;
        }
        if (Ansi.Encoding.GetByteCount(userId) > UserIdMax)
        {
            Warning("user id is under 128");
            return;
        }
        if (MessageBox.Show($"ban user : {userId}\nthis operation cannot undo\nare you sure?", "confirm ban user",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        Msg msg = new(MsgBanUserReq);
        msg.WriteString(userId);
        Net.SendMsg(msg);
    }

    public static string IPTypeName(byte byType) => byType switch
    {
        0 => "invalid",
        1 => "official",
        2 => "charged",
        3 => "franchised (pcbang)",
        4 => "gratis (free)",
        _ => "unknown T_T",
    };

    private void OnQueryUserAck(MassiveMsg msg)
    {
        if (msg.ReadByte() != 1)
        {
            msg.ReadByte();
            return;
        }
        _list.BeginUpdate();
        _list.Items.Clear();
        int nCount = 0;
        while (msg.ReadByte() != 0)
        {
            uint dwIP = msg.ReadUInt32();
            uint dwJID = msg.ReadUInt32();
            byte byIPType = msg.ReadByte();
            string userId = PluginUtil.ReadString(msg);
            byte byContent = msg.ReadByte();
            ushort wShard = msg.ReadUInt16();
            SystemTime login = SystemTime.Read(msg.ReadBytes(SystemTime.Size));
            ContentUser user = new(dwIP, dwJID, byIPType, userId, byContent, wShard, login);
            Lists.AddRow(_list, user, dwJID, userId, Arch.FindContent(byContent)?.Name ?? string.Empty,
                         Arch.FindShard(wShard)?.Name ?? string.Empty, login.FormatAmPm(),
                         $"{(byte)dwIP}.{(byte)(dwIP >> 8)}.{(byte)(dwIP >> 16)}.{(byte)(dwIP >> 24)}",
                         IPTypeName(byIPType));
            ++nCount;
        }
        _list.EndUpdate();
        Notify($"^4{nCount} users found");
    }

    private void OnBanUserAck(Msg msg)
    {
        if (msg.ReadByte() != 2)
        {
            Notify("successfully user banned !!");
            return;
        }
        byte byError = msg.ReadByte();
        if (byError == 1)
            Fatal("content user ban failed : ^2cannot find user");
        else if (byError == 2)
            Fatal("content user ban failed : ^2relay failed");
    }
}
