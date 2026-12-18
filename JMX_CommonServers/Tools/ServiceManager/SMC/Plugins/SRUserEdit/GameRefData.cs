using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// The object type of the client (RefTypeID): CashItem, Bionic and TypeID1..4, each cut to its bit
// width (1, 1, 3, 2, 4, 5).
public readonly record struct RefTypeId(int CashItem, int Bionic, int TypeId1, int TypeId2, int TypeId3, int TypeId4)
{
    public static RefTypeId From(string[] c, int nFirst) => new(
        RefColumns.Atol(c[nFirst]) & 1, RefColumns.Atol(c[nFirst + 1]) & 1, RefColumns.Atol(c[nFirst + 2]) & 7,
        RefColumns.Atol(c[nFirst + 3]) & 3, RefColumns.Atol(c[nFirst + 4]) & 15, RefColumns.Atol(c[nFirst + 5]) & 31);

    // Equipment: TypeID1 3, TypeID2 1, not bionic.
    public bool IsEquip => Bionic == 0 && TypeId1 == 3 && TypeId2 == 1;
}

// The columns of a reference file row. The original reads them one by one with the field types
// of its records (atol, _atoi64, atof); the plugin keeps only the fields its pages use, but every
// row still needs all its columns (a missing one fails the file).
public static class RefColumns
{
    public static int Atol(string text) => ReferenceText.Atol(text);

    // _atoi64.
    public static long Atoi64(string text)
    {
        int i = 0;
        while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            ++i;
        bool bNegative = false;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            bNegative = text[i++] == '-';
        ulong value = 0;
        bool bOverflow = false;
        while (i < text.Length && text[i] >= '0' && text[i] <= '9')
        {
            ulong next = value * 10 + (ulong)(text[i++] - '0');
            if (next / 10 != value || next > (ulong)long.MaxValue + 1)
                bOverflow = true;
            value = next;
        }
        if (bOverflow)
            return bNegative ? long.MinValue : long.MaxValue;
        if (bNegative)
            return value > (ulong)long.MaxValue ? long.MinValue : -(long)value;
        return value > long.MaxValue ? long.MaxValue : (long)value;
    }

    // The next nCount columns; false when the file ends before (the original's Read fails on the
    // first missing column). bFirst tells whether the first column was read: a file that ends
    // before a row starts is not an error.
    public static bool Read(RefDataParser parser, string[] columns, out bool bFirst)
    {
        bFirst = false;
        for (int i = 0; i < columns.Length; ++i)
        {
            if (!parser.Next(out columns[i]))
                return false;
            bFirst = true;
        }
        return true;
    }
}

public sealed class RefObjItem
{
    public const int ColumnCount = 160;

    public byte Service;
    public RefTypeId TypeId;
    public int Id;
    public string CodeName128 = string.Empty, ObjName128 = string.Empty, NameStrId128 = string.Empty;
    public byte Country;
    public int Rarity;
    public int MaxStack, ReqGender;
    public byte ItemClass;
    public int DurL, DurU;

    public static RefObjItem Read(string[] c) => new()
    {
        Service = (byte)RefColumns.Atol(c[0]),
        Id = RefColumns.Atol(c[1]),
        CodeName128 = c[2],
        ObjName128 = c[3],
        NameStrId128 = c[5],
        TypeId = RefTypeId.From(c, 7),
        Country = (byte)RefColumns.Atol(c[14]),
        Rarity = RefColumns.Atol(c[15]),
        MaxStack = RefColumns.Atol(c[57]),
        ReqGender = RefColumns.Atol(c[58]),
        ItemClass = (byte)RefColumns.Atol(c[61]),
        DurL = RefColumns.Atol(c[63]),
        DurU = RefColumns.Atol(c[64]),
    };
}

public sealed class RefSkill
{
    public const int ColumnCount = 118;

    public int Id;
    public string BasicName = string.Empty;

    public static RefSkill Read(string[] c) => new() { Id = RefColumns.Atol(c[1]), BasicName = c[4] };
}

public sealed class RefMagicOption
{
    public const int ColumnCount = 49;

    public byte Service;
    public int Id;
    public string MOptName128 = string.Empty, AttrType = string.Empty;
    public int MLevel;
    public readonly int[] Param = new int[16];
    public readonly string[] AvailItemGroup = new string[10];
    public readonly int[] ReqClass = new int[10];

    public static RefMagicOption Read(string[] c)
    {
        RefMagicOption option = new()
        {
            Service = (byte)RefColumns.Atol(c[0]),
            Id = RefColumns.Atol(c[1]),
            MOptName128 = c[2],
            AttrType = c[3],
            MLevel = RefColumns.Atol(c[4]),
        };
        for (int i = 0; i < 16; ++i)
            option.Param[i] = RefColumns.Atol(c[7 + i]);
        for (int i = 0; i < 10; ++i)
        {
            option.AvailItemGroup[i] = c[29 + 2 * i];
            option.ReqClass[i] = RefColumns.Atol(c[30 + 2 * i]);
        }
        return option;
    }

    // IsUserEditMagicOption.
    public bool Is(string name) => MOptName128 == name;
}

public sealed class RefMagicOptAssign
{
    public const int ColumnCount = 29;

    public byte Race, Tid3, Tid4;
    public readonly string[] AvailMOpt = new string[25];

    // MAKELONG(Race, MAKEWORD(TID3, TID4)).
    public uint Key => Race | ((uint)Tid3 << 16) | ((uint)Tid4 << 24);

    public static RefMagicOptAssign Read(string[] c)
    {
        RefMagicOptAssign assign = new()
        {
            Race = (byte)RefColumns.Atol(c[1]),
            Tid3 = (byte)RefColumns.Atol(c[2]),
            Tid4 = (byte)RefColumns.Atol(c[3]),
        };
        Array.Copy(c, 4, assign.AvailMOpt, 0, 25);
        return assign;
    }
}

public sealed class RefLevelExpOffset
{
    public const int ColumnCount = 9;

    public byte Lvl;
    public long ExpC;

    public static RefLevelExpOffset Read(string[] c) => new() { Lvl = (byte)RefColumns.Atol(c[0]), ExpC = RefColumns.Atoi64(c[1]) };
}

// The game's reference data the pages use (CGameRefData): the files of SR_GameRefData\ next to
// the console (paths relative to the working folder, as the original). One store, created and
// loaded the first time it is asked for; when the loading fails it logs "failed to initialize
// reference data !!!" and the next request tries again (as the original).
//
// Besides the tables the pages read (items, skills, magic options and their assignments, levels,
// texts), the original loads QuestData, CharacterData, SkillMasteryData, SiegeFortress and
// RefServerEventID without using them; they are still read here (their rows checked for their
// column counts) because a missing or broken one fails the whole store.
public sealed class GameRefData
{
    private static GameRefData? s_instance;

    public readonly SortedDictionary<uint, RefObjItem> Items = [];
    public readonly Dictionary<uint, RefSkill> Skills = [];
    public readonly Dictionary<uint, RefMagicOption> MagicOptions = [];
    public readonly Dictionary<uint, RefMagicOptAssign> MagicOptAssigns = [];
    public readonly Dictionary<uint, RefLevelExpOffset> Levels = [];
    public readonly Dictionary<byte, SortedSet<ushort>> MagicOptionSets = [];
    public readonly Dictionary<string, string> Texts = new(StringComparer.Ordinal);

    public static GameRefData? Instance
    {
        get
        {
            if (s_instance != null)
                return s_instance;
            GameRefData data = new();
            if (!data.LoadAll())
            {
                SmcLog.Write(SmcLog.Fatal, "failed to initialize reference data !!!");
                return null;
            }
            s_instance = data;
            return s_instance;
        }
    }

    public static void Release() => s_instance = null;

    public RefObjItem? GetItem(uint dwId) => Items.GetValueOrDefault(dwId);
    public RefSkill? GetSkill(uint dwId) => Skills.GetValueOrDefault(dwId);
    public RefLevelExpOffset? GetLevel(uint dwLevel) => Levels.GetValueOrDefault(dwLevel);
    public RefMagicOption? GetMagicOption(uint dwId) => MagicOptions.GetValueOrDefault(dwId);
    public string GetText(string key) => Texts.GetValueOrDefault(key) ?? string.Empty;

    // The items in service, in ID order, whose "cash item" (CashItem, not bionic, TypeID1 3)
    // is bCashItem and whose TypeID2 / TypeID3 are the ones given.
    public List<RefObjItem> GetItemList(bool bCashItem, int nTypeId2, int nTypeId3)
    {
        List<RefObjItem> items = [];
        foreach (RefObjItem item in Items.Values)
        {
            if (item.Service == 0)
                continue;
            RefTypeId type = item.TypeId;
            bool bIsCash = type.Bionic == 0 && type.TypeId1 == 3 && type.CashItem != 0;
            if (bIsCash == bCashItem && type.TypeId2 == nTypeId2 && type.TypeId3 == nTypeId3)
                items.Add(item);
        }
        return items;
    }

    public SortedSet<ushort>? GetMagicOptionSet(byte byRace) =>
        MagicOptionSets.TryGetValue(byRace, out SortedSet<ushort>? set) ? new SortedSet<ushort>(set) : null;

    private bool LoadAll()
    {
        bool bLoaded = true;
        void Check(bool bOk, string file)
        {
            if (bOk)
                return;
            SmcLog.Write(SmcLog.Fatal, $"^2failed to load {file}");
            bLoaded = false;
        }

        Check(LoadFile("SR_GameRefData\\QuestData.txt", 11, null), "SR_GameRefData\\QuestData.txt");
        Check(LoadList("SR_GameRefData\\ItemData.txt", RefObjItem.ColumnCount,
                       c => { RefObjItem item = RefObjItem.Read(c); Items.TryAdd((uint)item.Id, item); }),
              "SR_GameRefData\\ItemData.txt");
        Check(LoadList("SR_GameRefData\\CharacterData.txt", 104, null), "SR_GameRefData\\CharacterData.txt");
        Check(LoadList("SR_GameRefData\\SkillData.txt", RefSkill.ColumnCount,
                       c => { RefSkill skill = RefSkill.Read(c); Skills.TryAdd((uint)skill.Id, skill); }),
              "SR_GameRefData\\SkillData.txt");
        Check(LoadFile("SR_GameRefData\\SkillMasteryData.txt", 13, null), "SR_GameRefData\\SkillMasteryData.txt");
        Check(LoadFile("SR_GameRefData\\MagicOption.txt", RefMagicOption.ColumnCount,
                       c => { RefMagicOption option = RefMagicOption.Read(c); MagicOptions.TryAdd((uint)option.Id, option); }),
              "SR_GameRefData\\MagicOption.txt");
        Check(LoadFile("SR_GameRefData\\MagicOptionAssign.txt", RefMagicOptAssign.ColumnCount,
                       c => { RefMagicOptAssign assign = RefMagicOptAssign.Read(c); MagicOptAssigns.TryAdd(assign.Key, assign); }),
              "SR_GameRefData\\MagicOptionAssign.txt");
        Check(LoadFile("SR_GameRefData\\LevelData.txt", RefLevelExpOffset.ColumnCount,
                       c => { RefLevelExpOffset level = RefLevelExpOffset.Read(c); Levels.TryAdd(level.Lvl, level); }),
              "SR_GameRefData\\LevelData.txt");
        Check(LoadFile("SR_GameRefData\\SiegeFortress.txt", 14, null), "SR_GameRefData\\SiegeFortress.txt");
        Check(LoadText("SR_GameRefData\\TextDataName.txt"), "SR_GameRefData\\TextDataName.txt");
        Check(LoadText("SR_GameRefData\\TextUISystem.txt"), "SR_GameRefData\\TextUISystem.txt");
        Check(LoadText("SR_GameRefData\\TextQuest.txt"), "SR_GameRefData\\TextQuest.txt");
        Check(LoadFile("SR_GameRefData\\RefServerEventID.txt", 1, null), "SR_GameRefData\\RefServerEventID.txt");
        BuildMagicOptionSets();
        return bLoaded;
    }

    // A file of records of nColumns columns each; the first record of a key wins. The original
    // stops at a broken record with an assertion dialog; here the file just fails.
    private static bool LoadFile(string path, int nColumns, Action<string[]>? add)
    {
        RefDataParser parser = new();
        if (!parser.Open(path))
        {
            SmcLog.Write(SmcLog.Warning, $"RefData file : {path} missing!");
            return false;
        }
        string[] columns = new string[nColumns];
        for (;;)
        {
            if (!RefColumns.Read(parser, columns, out bool bFirst))
                return !bFirst;
            add?.Invoke(columns);
        }
    }

    // A list file (ItemData.txt, ...): each column names a record file of the same folder.
    // Fixed: the C++ port's loop returned after the first name without loading anything (a
    // missing pair of braces); every listed file is loaded, as the original binary does.
    private static bool LoadList(string path, int nColumns, Action<string[]>? add)
    {
        RefDataParser parser = new();
        if (!parser.Open(path))
        {
            SmcLog.Write(SmcLog.Fatal, $"^2failed to load {path}");
            return false;
        }
        int nSlash = path.LastIndexOf('\\');
        if (nSlash < 0)
        {
            SmcLog.Write(SmcLog.Fatal, $"^2failed to load {path}");
            return false;
        }
        string folder = path[..(nSlash + 1)];
        while (parser.Next(out string name))
        {
            string file = folder + name;
            if (!LoadFile(file, nColumns, add))
            {
                SmcLog.Write(SmcLog.Fatal, $"^2failed to load {file}");
                return false;
            }
        }
        return true;
    }

    // Column 8 of each row by the key of column 1 (the first of a key wins).
    private bool LoadText(string path)
    {
        if (ReferenceText.Load(path, Texts))
            return true;
        SmcLog.Write(SmcLog.Warning, $"Text RefData file {path} missing!");
        return false;
    }

    // The magic options of each race (MagicOptionAssign.Race): for every assignment, the options
    // in service named by its slots up to the first "xxx".
    private void BuildMagicOptionSets()
    {
        foreach (RefMagicOptAssign assign in MagicOptAssigns.Values)
        {
            if (!MagicOptionSets.TryGetValue(assign.Race, out SortedSet<ushort>? set))
            {
                set = [];
                MagicOptionSets[assign.Race] = set;
            }
            foreach (string slot in assign.AvailMOpt)
            {
                if (slot == "xxx")
                    break;
                foreach (RefMagicOption option in MagicOptions.Values)
                {
                    if (option.Service == 1 && option.MOptName128 == slot)
                        set.Add((ushort)option.Id);
                }
            }
        }
    }
}
