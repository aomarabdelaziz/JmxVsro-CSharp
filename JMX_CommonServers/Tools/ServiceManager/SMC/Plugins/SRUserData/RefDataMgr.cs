using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.Plugins.UserDataRef;

// The text of a reference file of SR_GameRefData (RefText_LoadFile): the UTF-16 text after its
// first code unit (the byte order mark), converted to the system code page; null when the file
// cannot be read, has an odd size or is empty. The text ends at a NUL.
internal static class RefText
{
    public static string? Load(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        if (bytes.Length <= 2 || (bytes.Length & 1) != 0)
            return null;
        string text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        // WideCharToMultiByte(CP_ACP): characters the code page cannot show become '?'.
        text = Ansi.Encoding.GetString(Ansi.Encoding.GetBytes(text));
        int nNul = text.IndexOf('\0');
        if (nNul >= 0)
            text = text[..nNul];
        return text.Length != 0 ? text : null;
    }

    // RefText_NextField: the field at nPos (up to a tab or a CR LF) and the start of the next
    // one, -1 at the end of the text. (The original also stops a field at 1 MB.)
    public static string NextField(string text, int nPos, out int nNext)
    {
        if (nPos >= text.Length || text[nPos] == '\0')
        {
            nNext = -1;
            return string.Empty;
        }
        if (text[nPos] == '\t')
        {
            nNext = nPos + 1 < text.Length ? nPos + 1 : -1;
            return string.Empty;
        }
        int nStart = nPos;
        while (nPos < text.Length && !(text[nPos] == '\r' && nPos + 1 < text.Length && text[nPos + 1] == '\n'))
        {
            ++nPos;
            if (nPos < text.Length && text[nPos] == '\t')
            {
                nNext = nPos + 1 < text.Length ? nPos + 1 : -1;
                return text[nStart..nPos];
            }
        }
        string field = text[nStart..nPos];
        nNext = nPos < text.Length && nPos + 2 < text.Length ? nPos + 2 : -1;
        return field;
    }
}

// CRefDataParser: the fields of a reference text one after the other, without regard to lines
// (each record reads its number of columns).
internal sealed class RefFieldReader
{
    private string? _text;
    private int _cursor = -1;

    public bool Open(string path)
    {
        _text = RefText.Load(path);
        _cursor = _text != null ? 0 : -1;
        return _text != null;
    }

    public bool IsValid => _cursor >= 0;

    // ReadString: the next field; false when there is none.
    public bool Next(out string field)
    {
        if (_text == null || _cursor < 0)
        {
            field = string.Empty;
            return false;
        }
        field = RefText.NextField(_text, _cursor, out _cursor);
        return true;
    }

    // The next nCount fields into row; false when one is missing (a Parse that fails).
    public bool ReadRow(string[] row, int nCount)
    {
        for (int i = 0; i < nCount; ++i)
        {
            if (!Next(out row[i]))
                return false;
        }
        return true;
    }

    // atol of a field.
    public static int Atol(string text) => ReferenceText.Atol(text);
}

// CRefDataParser2 / CLineParser: the lines of a reference text, each split into its fields
// (by column index; a line ending in a tab has no empty last field).
internal sealed class RefLineReader
{
    private string? _text;
    private int _cursor;

    public bool Open(string path)
    {
        _text = RefText.Load(path);
        _cursor = 0;
        return _text != null;
    }

    public bool ReadLine(List<string> fields)
    {
        fields.Clear();
        if (_text == null || _cursor >= _text.Length)
            return false;
        int nEnd = _text.IndexOf("\r\n", _cursor, StringComparison.Ordinal);
        string line = nEnd < 0 ? _text[_cursor..] : _text.Substring(_cursor, nEnd - _cursor + 2);
        _cursor = nEnd < 0 ? _text.Length : nEnd + 2;
        int nPos = 0;
        while (nPos >= 0)
            fields.Add(RefText.NextField(line, nPos, out nPos));
        return true;
    }
}

// The packed type columns of a _RefObjCommon row (REF_TYPEID): CashItem 1 bit, Bionic 1, TID1 3,
// TID2 2, TID3 4, TID4 5.
internal readonly record struct RefTypeId(int CashItem, int Bionic, int TID1, int TID2, int TID3, int TID4)
{
    public static RefTypeId Parse(string[] row, int nFirst) => new(
        RefFieldReader.Atol(row[nFirst]) & 1, RefFieldReader.Atol(row[nFirst + 1]) & 1,
        RefFieldReader.Atol(row[nFirst + 2]) & 7, RefFieldReader.Atol(row[nFirst + 3]) & 3,
        RefFieldReader.Atol(row[nFirst + 4]) & 0xF, RefFieldReader.Atol(row[nFirst + 5]) & 0x1F);
}

// A row of a reference file: its column count and the fields the plugin uses (the other
// columns are read and dropped).
internal interface IRefRecord
{
    uint Key { get; }
    int ColumnCount { get; }
    void Parse(string[] row);
}

// _RefObjCommon (57 columns) of ItemData / CharacterData.
internal abstract class RefObjCommon : IRefRecord
{
    public const int CommonColumns = 57;

    public byte Service;
    public uint Id;
    public string CodeName128 = string.Empty;
    public string ObjName128 = string.Empty;
    public string NameStrID128 = string.Empty;
    public RefTypeId TypeId;
    public uint Rarity;

    public uint Key => Id;
    public abstract int ColumnCount { get; }

    public virtual void Parse(string[] row)
    {
        Service = (byte)RefFieldReader.Atol(row[0]);
        Id = (uint)RefFieldReader.Atol(row[1]);
        CodeName128 = row[2];
        ObjName128 = row[3];
        NameStrID128 = row[5];
        TypeId = RefTypeId.Parse(row, 7);
        Rarity = (uint)RefFieldReader.Atol(row[15]);
    }
}

// An ItemData row: _RefObjCommon and _RefObjItem (160 columns).
internal sealed class RefObjItem : RefObjCommon
{
    public byte ItemClass;

    public override int ColumnCount => CommonColumns + 103;

    public override void Parse(string[] row)
    {
        base.Parse(row);
        ItemClass = (byte)RefFieldReader.Atol(row[CommonColumns + 4]);
    }

    // A rare (SOX) equipment: Bionic 0, TID1 3, TID2 1 and Rarity 2.
    public bool IsRare => TypeId.Bionic == 0 && TypeId.TID1 == 3 && TypeId.TID2 == 1 && Rarity == 2;
}

// A CharacterData row: _RefObjCommon and _RefObjChar (104 columns).
internal sealed class RefObjChar : RefObjCommon
{
    public uint Lvl;

    public override int ColumnCount => CommonColumns + 47;

    public override void Parse(string[] row)
    {
        base.Parse(row);
        Lvl = (uint)RefFieldReader.Atol(row[CommonColumns]);
    }
}

// A SkillData row, _RefSkill (118 columns).
internal sealed class RefSkill : IRefRecord
{
    public uint Id;
    public string BasicName = string.Empty;
    public byte BasicLevel;
    public string UISkillName = string.Empty;

    public uint Key => Id;
    public int ColumnCount => 118;

    public void Parse(string[] row)
    {
        Id = (uint)RefFieldReader.Atol(row[1]);
        BasicName = row[4];
        BasicLevel = (byte)RefFieldReader.Atol(row[7]);
        UISkillName = row[62];
    }

    // The text code of the name: the UI name unless it is the placeholder "xxx".
    public string NameCode => UISkillName == "xxx" ? BasicName : UISkillName;
}

// A SkillMasteryData row (13 columns).
internal sealed class RefSkillMastery : IRefRecord
{
    public uint Id;
    public string NameCode = string.Empty;

    public uint Key => Id;
    public int ColumnCount => 13;

    public void Parse(string[] row)
    {
        Id = (uint)RefFieldReader.Atol(row[0]);
        NameCode = row[2];
    }
}

// A QuestData row (11 columns).
internal sealed class RefQuest : IRefRecord
{
    public uint Id;
    public string CodeName = string.Empty;
    public string NameString = string.Empty;

    public uint Key => Id;
    public int ColumnCount => 11;

    public void Parse(string[] row)
    {
        Id = (uint)RefFieldReader.Atol(row[1]);
        CodeName = row[2];
        NameString = row[5];
    }
}

// A MagicOption row, _RefMagicOpt (49 columns).
internal sealed class RefMagicOption : IRefRecord
{
    public byte Service;
    public uint Id;
    public string MOptName128 = string.Empty;

    public uint Key => Id;
    public int ColumnCount => 49;

    public void Parse(string[] row)
    {
        Service = (byte)RefFieldReader.Atol(row[0]);
        Id = (uint)RefFieldReader.Atol(row[1]);
        MOptName128 = row[2];
    }
}

// A MagicOptionAssign row (29 columns): the race, TID3, TID4 and 25 option names ("xxx" when
// unused). Key Race | TID3 << 16 | TID4 << 24.
internal sealed class RefMagicOptAssign : IRefRecord
{
    public byte Race, TID3, TID4;
    public readonly string[] AvailMOpt = new string[25];

    public uint Key => Race | ((uint)(TID3 | (TID4 << 8)) << 16);
    public int ColumnCount => 29;

    public void Parse(string[] row)
    {
        Race = (byte)RefFieldReader.Atol(row[1]);
        TID3 = (byte)RefFieldReader.Atol(row[2]);
        TID4 = (byte)RefFieldReader.Atol(row[3]);
        for (int i = 0; i < AvailMOpt.Length; ++i)
            AvailMOpt[i] = row[4 + i];
    }
}

// A LevelData row (9 columns; Exp_M, Cost_M, Cost_ST and GUST_Mob_Exp dropped).
internal sealed class RefLevelExpOffset : IRefRecord
{
    public byte Lvl;
    public long ExpC;
    public uint JobExpTrader, JobExpRobber, JobExpHunter;

    public uint Key => Lvl;
    public int ColumnCount => 9;

    public void Parse(string[] row)
    {
        Lvl = (byte)RefFieldReader.Atol(row[0]);
        ExpC = RefFieldReader.Atol(row[1]);
        JobExpTrader = (uint)RefFieldReader.Atol(row[6]);
        JobExpRobber = (uint)RefFieldReader.Atol(row[7]);
        JobExpHunter = (uint)RefFieldReader.Atol(row[8]);
    }
}

// A SiegeFortress row (15 columns).
internal sealed class RefSiegeFortress : IRefRecord
{
    public byte Service;
    public uint FortressId;
    public string CodeName128 = string.Empty;

    public uint Key => FortressId;
    public int ColumnCount => 15;

    public void Parse(string[] row)
    {
        Service = (byte)RefFieldReader.Atol(row[0]);
        FortressId = (uint)RefFieldReader.Atol(row[1]);
        CodeName128 = row[2];
    }
}

// A RefServerEventID row: its ID.
internal sealed class RefServerEventID : IRefRecord
{
    public uint Id;

    public uint Key => Id;
    public int ColumnCount => 1;

    public void Parse(string[] row) => Id = (uint)RefFieldReader.Atol(row[0]);
}

// CRefDataMgr: the SR_GameRefData\*.txt files the pages turn IDs into names with, loaded on
// first use (GetRefDataMgr). A load that fails is logged and tried again later.
internal sealed class RefDataMgr
{
    private static RefDataMgr? s_instance;
    private static bool s_bFailedThisPass;

    public readonly SortedDictionary<uint, RefObjItem> Items = [];
    public readonly SortedDictionary<uint, RefObjChar> Chars = [];
    public readonly SortedDictionary<uint, RefSkill> Skills = [];
    public readonly SortedDictionary<uint, RefSkillMastery> SkillMasteries = [];
    public readonly SortedDictionary<uint, RefQuest> Quests = [];
    public readonly SortedDictionary<uint, RefMagicOption> MagicOptions = [];
    public readonly SortedDictionary<uint, RefMagicOptAssign> MagicOptAssigns = [];
    public readonly SortedDictionary<uint, RefLevelExpOffset> LevelExpOffsets = [];
    public readonly SortedDictionary<uint, RefSiegeFortress> SiegeFortresses = [];
    public readonly SortedDictionary<byte, SortedSet<ushort>> MagicOptionGroups = [];
    public readonly SortedDictionary<uint, RefServerEventID> ServerEventIds = [];
    public readonly Dictionary<string, string> Texts = new(StringComparer.Ordinal);

    // GetRefDataMgr: the manager, created and loaded on the first call; null when a file
    // failed. The original tries the whole load again on every call after a failure (once per
    // row of an answer); here a failed load is tried again only on the next pass (each answer
    // or page action begins one).
    public static RefDataMgr? Get()
    {
        if (s_instance != null)
            return s_instance;
        if (s_bFailedThisPass)
            return null;
        RefDataMgr mgr = new();
        if (!mgr.Load())
        {
            SmcLog.Write(SmcLog.Fatal, "failed to initialize reference data !!!");
            s_bFailedThisPass = true;
            return null;
        }
        s_instance = mgr;
        return s_instance;
    }

    public static void BeginPass() => s_bFailedThisPass = false;

    // ReleaseRefDataMgr (CMainWindow::Destroy).
    public static void Release()
    {
        s_instance?.Texts.Clear();
        s_instance = null;
    }

    private bool Load()
    {
        bool bResult = true;
        void Check(bool bLoaded, string file)
        {
            if (!bLoaded)
            {
                SmcLog.Write(SmcLog.Fatal, $"^2failed to load {file}");
                bResult = false;
            }
        }
        Check(LoadRefData(@"SR_GameRefData\QuestData.txt", Quests), @"SR_GameRefData\QuestData.txt");
        Check(LoadRefDataIndex(@"SR_GameRefData\ItemData.txt", Items), @"SR_GameRefData\ItemData.txt");
        Check(LoadRefDataIndex(@"SR_GameRefData\CharacterData.txt", Chars), @"SR_GameRefData\CharacterData.txt");
        Check(LoadRefDataIndex(@"SR_GameRefData\SkillData.txt", Skills), @"SR_GameRefData\SkillData.txt");
        Check(LoadRefData(@"SR_GameRefData\SkillMasteryData.txt", SkillMasteries), @"SR_GameRefData\SkillMasteryData.txt");
        Check(LoadRefData(@"SR_GameRefData\MagicOption.txt", MagicOptions), @"SR_GameRefData\MagicOption.txt");
        Check(LoadRefData(@"SR_GameRefData\MagicOptionAssign.txt", MagicOptAssigns), @"SR_GameRefData\MagicOptionAssign.txt");
        Check(LoadRefData(@"SR_GameRefData\LevelData.txt", LevelExpOffsets), @"SR_GameRefData\LevelData.txt");
        Check(LoadRefData(@"SR_GameRefData\SiegeFortress.txt", SiegeFortresses), @"SR_GameRefData\SiegeFortress.txt");
        Check(LoadTextData(@"SR_GameRefData\TextDataName.txt"), @"SR_GameRefData\TextDataName.txt");
        Check(LoadTextData(@"SR_GameRefData\TextUISystem.txt"), @"SR_GameRefData\TextUISystem.txt");
        Check(LoadTextData(@"SR_GameRefData\TextQuest.txt"), @"SR_GameRefData\TextQuest.txt");
        Check(LoadRefData(@"SR_GameRefData\RefServerEventID.txt", ServerEventIds), @"SR_GameRefData\RefServerEventID.txt");
        MakeMagicOptionGroup();
        return bResult;
    }

    // One reference file into the map, record by record. A record that cannot be read ends the
    // file with a failure (the original asserts, SR_GameRefData.h line 894); the first record
    // of an ID wins.
    private static bool LoadRefData<T>(string file, SortedDictionary<uint, T> map) where T : IRefRecord, new()
    {
        RefFieldReader parser = new();
        if (!parser.Open(file))
        {
            SmcLog.Write(SmcLog.Warning, $"RefData file : {file} missing!");
            return false;
        }
        string[] row = new string[new T().ColumnCount];
        while (parser.IsValid)
        {
            T record = new();
            if (!parser.ReadRow(row, record.ColumnCount))
                return false;
            record.Parse(row);
            map.TryAdd(record.Key, record);
        }
        return true;
    }

    // An index file (ItemData.txt...) whose fields are the names of the part files, in the
    // index's folder. (The C++ source misses the braces of its "part name not found" test and
    // so fails after the first name; the index is read as intended here.)
    private static bool LoadRefDataIndex<T>(string file, SortedDictionary<uint, T> map) where T : IRefRecord, new()
    {
        RefFieldReader parser = new();
        if (!parser.Open(file))
        {
            SmcLog.Write(SmcLog.Fatal, $"^2failed to load {file}");
            return false;
        }
        int nPos = file.LastIndexOf('\\');
        if (nPos < 0)
        {
            SmcLog.Write(SmcLog.Fatal, $"2failed to load {file}");
            return false;
        }
        string folder = file[..(nPos + 1)];
        while (parser.IsValid)
        {
            if (!parser.Next(out string part))
                return false;
            string partFile = folder + part;
            if (!LoadRefData(partFile, map))
            {
                SmcLog.Write(SmcLog.Fatal, $"^2failed to load {partFile}");
                return false;
            }
        }
        return true;
    }

    // A text table: code in column 1, text in column 8. A line without one of the columns keeps
    // the previous line's value of it (as the original); the first text of a code wins.
    private bool LoadTextData(string file)
    {
        RefLineReader parser = new();
        if (!parser.Open(file))
        {
            SmcLog.Write(SmcLog.Warning, $"Text RefData file {file} missing!");
            return false;
        }
        List<string> fields = [];
        string code = string.Empty, text = string.Empty;
        while (parser.ReadLine(fields))
        {
            if (fields.Count > 1)
                code = fields[1];
            if (fields.Count > 8)
                text = fields[8];
            Texts.TryAdd(code, text);
        }
        return true;
    }

    // The option IDs in service per race, from MagicOptionAssign (the names end at the first
    // "xxx"; only the options of each name go into the race's set — the original's end test
    // never matches and it puts every option in service into every set).
    private void MakeMagicOptionGroup()
    {
        foreach (RefMagicOptAssign assign in MagicOptAssigns.Values)
        {
            if (!MagicOptionGroups.TryGetValue(assign.Race, out SortedSet<ushort>? options))
            {
                options = [];
                MagicOptionGroups.Add(assign.Race, options);
            }
            foreach (string name in assign.AvailMOpt)
            {
                if (name == "xxx")
                    break;
                foreach (RefMagicOption option in MagicOptions.Values)
                {
                    if (option.Service == 1 && option.MOptName128 == name)
                        options.Add((ushort)option.Id);
                }
            }
        }
    }

    // GetText: the text of the code, "" when it has none.
    public string GetText(string code) => Texts.GetValueOrDefault(code) ?? string.Empty;

    // GetSiegeFortressList: the fortresses in service, by ID.
    public List<RefSiegeFortress> GetSiegeFortressList() => [.. SiegeFortresses.Values.Where(f => f.Service != 0)];

    public RefObjItem? FindItem(uint dwId) => Items.GetValueOrDefault(dwId);
    public RefSkill? FindSkill(uint dwId) => Skills.GetValueOrDefault(dwId);
}
