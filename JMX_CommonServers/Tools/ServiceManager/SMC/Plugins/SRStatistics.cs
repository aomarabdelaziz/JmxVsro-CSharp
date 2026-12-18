using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// The item and character reference data of SR_GameRefData that the statistics show (names of
// cash items, character types).
public sealed class StatisticsRefData
{
    private bool _loaded;
    private readonly Dictionary<uint, (string NameKey, bool Rare)> _items = [];
    private readonly Dictionary<uint, (string Code, bool Male)> _characters = [];
    private readonly Dictionary<string, string> _text = new(StringComparer.Ordinal);

    public void Load()
    {
        if (_loaded)
            return;
        bool bItems = LoadObjects("SR_GameRefData\\ItemData.txt", false);
        bool bCharacters = LoadObjects("SR_GameRefData\\CharacterData.txt", true);
        bool bNames = LoadText("SR_GameRefData\\TextDataName.txt");
        bool bSystem = LoadText("SR_GameRefData\\TextUISystem.txt");
        bool bQuests = LoadText("SR_GameRefData\\TextQuest.txt");
        _loaded = bItems && bCharacters && bNames && bSystem && bQuests;
        if (!_loaded)
        {
            Clear();
            SmcLog.Write(SmcLog.Fatal, "failed to initialize reference data !!!");
        }
    }

    public void Clear()
    {
        _text.Clear();
        _characters.Clear();
        _items.Clear();
        _loaded = false;
    }

    // The list file names the table files of its directory.
    private bool LoadObjects(string listPath, bool bCharacters)
    {
        RefDataParser list = new();
        if (!list.Open(listPath))
        {
            SmcLog.Write(SmcLog.Fatal, $"^2failed to load {listPath}");
            return false;
        }
        string directory = listPath[..(listPath.LastIndexOf('\\') + 1)];
        while (list.Next(out string file))
        {
            if (file.Length != 0 && !LoadObjectFile(directory + file, bCharacters))
                return false;
        }
        return true;
    }

    private bool LoadObjectFile(string path, bool bCharacters)
    {
        RefDataLineParser parser = new();
        if (!parser.Open(path))
        {
            SmcLog.Write(SmcLog.Warning, $"RefData file : {path} missing!");
            return false;
        }
        LineFields line = new();
        while (parser.Next(line))
        {
            uint dwId = (uint)ReferenceText.Atol(line[1]);
            if (bCharacters)
            {
                _characters.TryAdd(dwId, (line[2], ReferenceText.Atol(line[58]) != 0));
            }
            else
            {
                bool bRare = ReferenceText.Atol(line[8]) == 0 && ReferenceText.Atol(line[9]) == 3 &&
                             ReferenceText.Atol(line[10]) == 1 && ReferenceText.Atol(line[16]) == 2;
                _items.TryAdd(dwId, (line[5], bRare));
            }
        }
        return true;
    }

    private bool LoadText(string path)
    {
        if (ReferenceText.Load(path, _text))
            return true;
        SmcLog.Write(SmcLog.Warning, $"Text RefData file {path} missing!");
        return false;
    }

    public string ItemName(uint dwId)
    {
        Load();
        if (!_items.TryGetValue(dwId, out var item))
        {
            SmcLog.Write(SmcLog.Fatal, $"^2Cannot find Item !!! (Item ID : {(int)dwId})^0");
            return string.Empty;
        }
        if (item.NameKey.Length == 0)
        {
            SmcLog.Write(SmcLog.Fatal, $"^2Cannot find item code name !!! (Item ID : {(int)dwId})^0");
            return string.Empty;
        }
        string name = ReferenceText.Find(_text, item.NameKey);
        if (name.Length == 0)
            SmcLog.Write(SmcLog.Fatal, $"^2Cannot find item name !!! (Item Code Name : {item.NameKey})^0");
        if (item.Rare)
            name += "^2(RARE)^0";
        return name;
    }

    public bool Character(uint dwId, out string code, out string type, out bool bMale)
    {
        Load();
        type = string.Empty;
        if (!_characters.TryGetValue(dwId, out var character))
        {
            code = string.Empty;
            bMale = false;
            return false;
        }
        code = character.Code;
        bMale = character.Male;
        string key;
        if (bMale)
            key = "UIO_NEWCHAR_MAN" + (code.Length > 11 ? code[11..] : string.Empty);
        else if (code == "CHAR_CH_WOMAN_NECROMENCERB")
            key = "UIO_NEWCHAR_FEMALE_NECROMANCERB";
        else if (code == "CHAR_CH_WOMAN_NECROMENCERW")
            key = "UIO_NEWCHAR_FEMALE_NECROMANCERW";
        else
            key = "UIO_NEWCHAR_FEMALE" + (code.Length > 13 ? code[13..] : string.Empty);
        type = ReferenceText.Find(_text, key);
        return true;
    }
}

// SR_Statistics (SMPlugins\SR_Statistics.dll): statistics of a shard's database, asked from
// the shard manager: 0x7203 {WORD manager body, WORD 0x4005, BYTE target, target arguments};
// the massive answer 0x8005 {BYTE status (2: BYTE error), BYTE target, (BYTE 1, row)...,
// BYTE 0} comes back unwrapped from 0xB203. Needs "Shard_Statistics".
public sealed class SRStatistics : PluginPage
{
    public const ushort MsgStatisticsReq = 0x4005;
    public const ushort MsgStatisticsAck = 0x8005;

    private sealed record Target(byte Id, string Name, (string Column, int Width)[] Columns);

    private static readonly Target[] s_targets =
    [
        new(1, "GoldAmount", [("GoldAmount", 150), ("Avg ( GoldAmount ) ", 150)]),
        new(2, "Level Distribution", [("Begin", 50), ("End", 50), ("Count", 150)]),
        new(3, "Char LastLogout", [("Begin Time", 150), ("End Time", 150), ("Begin Level", 80), ("End Level", 80),
                                   ("Logout Count", 150), ("Total Count", 150)]),
        new(4, "Level Ranking(Top100)", [("Ranking", 60), ("CharName", 150), ("CurLevel", 80), ("MaxLevel", 80),
                                         ("Exp Offset", 150)]),
        new(25, "Training Camp Ranking", [("Ranking", 50), ("Mentor Name", 150), ("Buff Rank", 50)]),
        new(5, "GoldAmount by LevelBound", [("Begin", 50), ("End", 50), ("GoldAmount", 150), ("GoldAverage", 150),
                                            ("CharCount", 100)]),
        new(6, "Guild", [("Num", 40), ("GuildName", 200), ("GuildMemberCount", 150)]),
        new(7, "Char Gold Ranking(Top100)", [("Ranking", 60), ("CharName", 150), ("GoldAmount", 150)]),
        new(10, "User Gold Ranking(Top100)", [("Ranking", 60), ("AccountID", 150), ("GoldAmount", 150)]),
        new(8, "Cash Item Ranking", [("Ranking", 60), ("CashItemName", 200), ("Sold Amount", 150)]),
        new(9, "Char Type Distribution", [("Ranking", 60), ("CharType", 100), ("CodeName", 250), ("Sex", 50), ("Count", 50)]),
        new(11, "Current Trijob Rewards", [("JobGuild", 150), ("Reward", 200)]),
        new(13, "Gold Increment by Trade", [("Begin Time", 150), ("End Time", 150), ("Paid", 100), ("Income", 100),
                                            ("HunterProfit", 100), ("Increment", 100)]),
    ];

    private static readonly string[] s_jobs = ["None", "Trader", "Robber", "Hunter"];

    private readonly ComboBox _shard;
    private readonly ComboBox _target;
    private readonly Button _query;
    private readonly ListView _list;
    private readonly DateTimePicker _startDate;
    private readonly DateTimePicker _startTime;
    private readonly DateTimePicker _endDate;
    private readonly DateTimePicker _endTime;
    private readonly NumericUpDown _distribution;
    private readonly TextBox _resolution;
    private readonly Label _start;
    private readonly Label _end;
    private readonly Label _distributionLabel;
    private readonly Label _resolutionLabel;
    private readonly StatisticsRefData _refData = new();

    public override string Name => "SR_Statistics";

    public SRStatistics(SmcContext context) : base(context)
    {
        // Dialog 107 (586 x 309)
        _shard = D.Combo(this, 32, 7, 87, 136);
        _target = D.Combo(this, 144, 7, 156, 143);
        _query = D.Button(this, "Query", 7, 29, 50, 14, (_, _) => OnQuery());
        D.Button(this, "CopyToClipboard", 61, 29, 65, 14, (_, _) => OnCopy());
        _list = PluginUtil.Anchor(D.List(this, 7, 55, 559, 247));
        _list.OwnerDraw = true;
        _list.DrawColumnHeader += (_, e) => e.DrawDefault = true;
        _list.DrawSubItem += OnDrawSubItem;
        _startDate = D.Date(this, 339, 7, 59, 12);
        _startTime = D.Date(this, 401, 7, 64, 12, bTime: true);
        _endDate = D.Date(this, 339, 20, 59, 12);
        _endTime = D.Date(this, 401, 20, 64, 12, bTime: true);
        _distribution = D.Place(this, new NumericUpDown { Minimum = 0, Maximum = 999999 }, 339, 7, 51, 12);
        D.Label(this, "Shard", 7, 8, 20, 8);
        D.Label(this, "Target", 122, 8, 22, 8);
        _start = D.Label(this, "Start", 320, 9, 15, 8);
        _end = D.Label(this, "End", 322, 21, 14, 8);
        _distributionLabel = D.Label(this, "Distribution", 301, 9, 36, 8);
        _resolutionLabel = D.Label(this, "Resolution", 470, 10, 34, 8);
        _resolution = D.Edit(this, 504, 8, 26, 12);
        _resolutionLabel.Visible = false;
        _resolution.Visible = false;
        _startTime.Visible = false;
        _endTime.Visible = false;

        foreach (CertShard shard in Arch.Shards)
            AddComboItem(_shard, shard.Name, shard.Id);
        foreach (Target target in s_targets)
            AddComboItem(_target, target.Name, target.Id);
        if (_shard.Items.Count != 0)
            _shard.SelectedIndex = 0;
        _target.SelectedIndex = 0;
        _target.SelectedIndexChanged += (_, _) => OnTargetChanged();
        ShowTargetControls(1);
        _refData.Load();
    }

    private byte SelectedTarget => SelectedData(_target) is byte by ? by : (byte)0;

    // The date of the starts and ends (targets 3, 8, 13), the distribution step (2), the time
    // resolution (13).
    private void ShowTargetControls(byte byTarget)
    {
        bool bRange = byTarget == 8 || byTarget == 13;
        bool bStart = bRange || byTarget == 3;
        _start.Visible = bStart;
        _startDate.Visible = bStart;
        _startTime.Visible = bRange;
        _end.Visible = bRange;
        _endDate.Visible = bRange;
        _endTime.Visible = bRange;
        _distributionLabel.Visible = byTarget == 2;
        _distribution.Visible = byTarget == 2;
        _resolutionLabel.Visible = byTarget == 13;
        _resolution.Visible = byTarget == 13;
    }

    private void OnTargetChanged()
    {
        byte byTarget = SelectedTarget;
        ShowTargetControls(byTarget);
        if (byTarget == 2)
            _distribution.Value = 5;
        else if (byTarget == 13)
            _resolution.Text = "10";
    }

    private void SetQueryEnabled(bool bEnabled)
    {
        _shard.Enabled = bEnabled;
        _target.Enabled = bEnabled;
        _query.Enabled = bEnabled;
    }

    private void OnQuery()
    {
        if (!Arch.HasPermission("Shard_Statistics"))
        {
            Fatal("permission denied!!");
            return;
        }
        ushort wShard = SelectedData(_shard) is ushort w ? w : (ushort)0;
        byte byTarget = SelectedTarget;
        if (byTarget == 0)
        {
            Warning("please select target");
            return;
        }
        CertShard? shard = Arch.FindShard(wShard);
        if (shard == null)
            return;
        Msg request = new(SmcNet.MsgRelayToBody);
        request.WriteUInt16(shard.ManagerId);
        request.WriteUInt16(MsgStatisticsReq);
        request.WriteByte(byTarget);
        switch (byTarget)
        {
            case 2:
            {
                int nValue = (int)_distribution.Value;
                if (nValue < 1 || nValue > 127)
                {
                    MessageBox.Show(this, "Distribution value is 1 ~ 127", string.Empty);
                    return;
                }
                request.WriteByte((byte)nValue);
                break;
            }
            case 3:
                request.WriteString(PluginUtil.FormatDateTime(_startDate.Value.Date));
                request.WriteByte(5);
                break;
            case 4:
            case 7:
            case 10:
                request.WriteByte(100);
                break;
            case 5:
                request.WriteByte(5);
                break;
            case 8:
            case 13:
                if (byTarget == 13)
                {
                    byte byMinutes = (byte)ServerConfig.Atol(_resolution.Text);
                    if (byMinutes < 10 || byMinutes > 60)
                    {
                        MessageBox.Show(this, "Time Resolution must be 10 ~ 60.", "Time Resolution error");
                        return;
                    }
                    request.WriteByte(byMinutes);
                }
                request.WriteString(PluginUtil.FormatDateTime(_startDate, _startTime));
                request.WriteString(PluginUtil.FormatDateTime(_endDate, _endTime));
                break;
        }
        Net.SendMsg(request);
        SetQueryEnabled(false);
    }

    private void OnCopy()
    {
        if (_list.Columns.Count != 0 && _list.Items.Count != 0)
        {
            Lists.CopyAll(_list);
            Notify("result data copyed to clipboard");
        }
        else
        {
            Warning("there is no data at result");
        }
    }

    private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        Color back = e.Item!.Selected ? Color.FromArgb(255, 255, 200) : Color.White;
        using (SolidBrush brush = new(back))
            e.Graphics.FillRectangle(brush, e.Bounds);
        ColorText.Draw(e.Graphics, _list.Font, e.SubItem?.Text ?? string.Empty, new Point(e.Bounds.Left + 5, e.Bounds.Top));
    }

    public override bool OnMsg(Msg? msg, MassiveMsg? massive)
    {
        if (msg != null)
        {
            if (msg.Opcode != 0xB203)
                return false;
            // Only the failure of a statistics request ({2, body, opcode}) unlocks Query.
            ReadOnlySpan<byte> payload = msg.PayloadSpan;
            bool bOurs = payload.Length >= 5 && BinaryPrimitives.ReadUInt16LittleEndian(payload[3..]) == MsgStatisticsReq;
            msg.SkipRemaining();
            if (bOurs)
                SetQueryEnabled(true);
            return true;
        }
        if (massive != null)
        {
            if (massive.Opcode != MsgStatisticsAck)
                return false;
            ReadReply(massive);
        }
        return true;
    }

    public static string QueryErrorText(byte byError) => byError switch
    {
        2 => "unknown",
        3 => "invalid operation",
        4 => "cannot find target",
        5 or 7 => "db query failed",
        6 => "cannot find character",
        8 => "invalid session id",
        9 => "invalid overlap id",
        12 => "invalid storage type",
        _ => $"invalid Error Code({byError})",
    };

    private void ResetColumns(byte byTarget)
    {
        _list.Items.Clear();
        _list.Columns.Clear();
        Target? target = s_targets.FirstOrDefault(t => t.Id == byTarget);
        if (target == null)
            return;
        foreach ((string column, int nWidth) in target.Columns)
            _list.Columns.Add(column, nWidth);
    }

    private static string Name64(ReadOnlySpan<byte> field) => Ansi.GetFixedString(field);

    private void ReadReply(MassiveMsg reply)
    {
        byte byStatus = reply.ReadByte();
        SetQueryEnabled(true);
        if (byStatus == 2)
        {
            Fatal($"query error : ^2{QueryErrorText(reply.ReadByte())}");
            return;
        }
        byte byTarget = reply.ReadByte();
        ResetColumns(byTarget);
        if (_list.Columns.Count == 0)
            return;
        _list.BeginUpdate();
        long nTotal = 0, nStart = 0, nEnd = 0, nExpense = 0;
        while (reply.ReadByte() != 0)
        {
            int n = _list.Items.Count;
            switch (byTarget)
            {
                case 8:
                case 9:
                {
                    uint dwRefId = reply.ReadUInt32();
                    int nCount = reply.ReadInt32();
                    if (byTarget == 8)
                    {
                        Lists.AddRow(_list, null, n + 1, _refData.ItemName(dwRefId), nCount);
                    }
                    else if (dwRefId != 0 && _refData.Character(dwRefId, out string code, out string type, out bool bMale))
                    {
                        Lists.AddRow(_list, null, n + 1, type, code, bMale ? "Male" : "Female", nCount);
                    }
                    break;
                }
                case 1:
                {
                    byte[] row = reply.ReadBytes(16);
                    Lists.AddRow(_list, null, I64(row, 0), I64(row, 8));
                    break;
                }
                case 2:
                {
                    byte[] row = reply.ReadBytes(6);
                    int nCount = BinaryPrimitives.ReadInt32LittleEndian(row.AsSpan(2));
                    Lists.AddRow(_list, null, row[0], row[1], nCount);
                    nTotal += nCount;
                    break;
                }
                case 3:
                {
                    byte[] row = reply.ReadBytes(42);
                    Lists.AddRow(_list, null, SqlTimestamp.Read(row), SqlTimestamp.Read(row.AsSpan(16)), row[32], row[33],
                                 I32(row, 34), I32(row, 38));
                    break;
                }
                case 4:
                {
                    byte[] row = reply.ReadBytes(74);
                    Lists.AddRow(_list, null, n + 1, Name64(row.AsSpan(0, 64)), row[64], row[65], I64(row, 66));
                    break;
                }
                case 5:
                {
                    byte[] row = reply.ReadBytes(22);
                    Lists.AddRow(_list, null, row[0], row[1], I64(row, 2), I64(row, 10), I32(row, 18));
                    break;
                }
                case 6:
                {
                    byte[] row = reply.ReadBytes(68);
                    int nCount = I32(row, 64);
                    Lists.AddRow(_list, null, n + 1, Name64(row.AsSpan(0, 64)), nCount);
                    nTotal += nCount;
                    break;
                }
                case 7:
                {
                    byte[] row = reply.ReadBytes(72);
                    Lists.AddRow(_list, null, n + 1, Name64(row.AsSpan(0, 64)), I64(row, 64));
                    break;
                }
                case 10:
                {
                    byte[] row = reply.ReadBytes(136);
                    Lists.AddRow(_list, null, n + 1, Name64(row.AsSpan(0, 128)), I64(row, 128));
                    break;
                }
                case 11:
                {
                    byte[] row = reply.ReadBytes(9);
                    Lists.AddRow(_list, null, row[0] < s_jobs.Length ? s_jobs[row[0]] : string.Empty, I64(row, 1));
                    break;
                }
                case 13:
                {
                    byte[] row = reply.ReadBytes(56);
                    long nRowStart = I64(row, 32), nRowEnd = I64(row, 40), nRowExpense = I64(row, 48);
                    Lists.AddRow(_list, null, SqlTimestamp.Read(row), SqlTimestamp.Read(row.AsSpan(16)), nRowStart, nRowEnd,
                                 nRowExpense, nRowEnd + nRowExpense - nRowStart);
                    nStart += nRowStart;
                    nEnd += nRowEnd;
                    nExpense += nRowExpense;
                    break;
                }
                case 25:
                {
                    byte[] row = reply.ReadBytes(69);
                    Lists.AddRow(_list, null, I32(row, 0), Name64(row.AsSpan(4, 64)), row[68]);
                    break;
                }
            }
        }
        if (byTarget == 2 || byTarget == 6)
            Lists.AddRow(_list, null, string.Empty, "^4Total", $"^4{nTotal}");
        if (byTarget == 13)
            Lists.AddRow(_list, null, "TOTAL", "--->", nStart, nEnd, nExpense, nEnd + nExpense - nStart);
        _list.EndUpdate();
    }

    private static long I64(byte[] row, int nOffset) => BinaryPrimitives.ReadInt64LittleEndian(row.AsSpan(nOffset));
    private static int I32(byte[] row, int nOffset) => BinaryPrimitives.ReadInt32LittleEndian(row.AsSpan(nOffset));
}
