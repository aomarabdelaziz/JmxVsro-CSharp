using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The gacha tables (slots 0x06, 0x46, 0x47; RefRecords.h, RefDataMisc.h, RefDataGacha.cpp).

/// <summary>_RefGachaNpcMap (slot 0x06, RefGachaNpcMapData): the gacha sets of an NPC.</summary>
public sealed class RefGachaNpcMap
{
    /// <summary>Service: copied, not checked.</summary>
    public byte Service { get; internal set; }
    public int NpcID { get; internal set; }
    public int SelectionGachaID { get; internal set; }
    public int WasteGachaID { get; internal set; }

    /// <summary>RefGachaNpcMap_CopyRow (0x497e80): the columns; NPC_ID.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        NpcID = row.ReadInt32();
        SelectionGachaID = row.ReadInt32();
        WasteGachaID = row.ReadInt32();
        return NpcID;
    }
}

/// <summary>_RefGachaCode (slot 0x46, 32 bytes): the kind of a gacha set ("WIN..." or "LOSE...").</summary>
public sealed class RefGachaCode
{
    public string CodeName128 { get; internal set; } = string.Empty;
    public int GachaSetID { get; internal set; }

    /// <summary>sub_4CCA10: the code name is "WIN" (case ignored).</summary>
    public bool IsWin => RefText.EqualsNoCase(CodeName128, "WIN");

    /// <summary>sub_4CC780: the code name is "LOSE" (case ignored).</summary>
    public bool IsLose => RefText.EqualsNoCase(CodeName128, "LOSE");

    /// <summary>RefData_CopyGachaCode (0x4978e0): CodeName128 and GachaSetID; GachaSetID.</summary>
    internal int Read(ref RefRowReader row)
    {
        CodeName128 = row.ReadString();
        GachaSetID = row.ReadInt32();
        return GachaSetID;
    }
}

/// <summary>The kind of a free parameter part (CGachaFreeParamEntry::TYPE_*).</summary>
public enum GachaFreeParamType : byte
{
    /// <summary>'D': D:value.</summary>
    Durability = (byte)'D',
    /// <summary>'M': M:code,level,value.</summary>
    MagicOption = (byte)'M',
    /// <summary>'O': O:value.</summary>
    OptLevel = (byte)'O',
    /// <summary>'V': V:value.</summary>
    Value = (byte)'V',
}

/// <summary>One "&lt;T:...&gt;" part of a "[BIIV]" free parameter (CGachaFreeParamEntry, 16 bytes).</summary>
public sealed class GachaFreeParamEntry
{
    /// <summary>bValid: true once parsed.</summary>
    public bool Valid { get; internal set; }
    /// <summary>btType: the first character of the part (an unknown one asserts and is kept).</summary>
    public GachaFreeParamType Type { get; internal set; }
    /// <summary>btLevel: 'M', the MLevel.</summary>
    public byte Level { get; internal set; }
    /// <summary>dwCode: 'M', the parameter code (<see cref="GachaFreeParam.PackFourCC"/>).</summary>
    public uint Code { get; internal set; }
    /// <summary>nValue.</summary>
    public long Value { get; internal set; }

    /// <summary>
    /// The checks of the part against the item (CGachaFreeParamEntry::CheckEntry, a rewrite helper
    /// of RefGachaItemSet::Read): a durability or opt level out of range asserts and is clamped; a
    /// magic option the item cannot take asserts.
    /// </summary>
    internal void Check(RefObjItem item, ReferenceData data)
    {
        if (!Valid)
            return;
        switch (Type)
        {
            case GachaFreeParamType.Durability:
                if (!item.IsValidDurabilityOrStack(unchecked((uint)Value)))
                {
                    ServerCommonDiagnostics.AssertFail("gacha durability " + Value);
                    long nMin = (long)item.Dur.L;
                    long nMax = (long)item.Dur.U;
                    if (nMin > nMax)
                    {
                        ServerCommonDiagnostics.LogPrintf(0x2000001, FormattableString.Invariant(
                            $"CLAMP() ==> min({(double)nMin:F3}) exceeded max({(double)nMax:F3}) value), File: D:\\WORK2005\\Source\\SilkroadOnline\\Server\\ServerCommon\\ReferenceData.cpp, Line: 4329"));
                        Value = nMin;
                    }
                    if (Value < nMin)
                        Value = nMin;
                    else if (Value >= nMax)
                        Value = nMax;
                }
                break;
            case GachaFreeParamType.MagicOption:
                CheckMagicOption(item, data);
                break;
            case GachaFreeParamType.OptLevel:
                if (!item.IsValidSlotForItem((byte)Value))
                {
                    ServerCommonDiagnostics.AssertFail("gacha opt level " + Value);
                    if (Value < 0)
                        Value = 0;
                    else if (Value >= 12)
                        Value = 12;
                }
                break;
        }
    }

    private void CheckMagicOption(RefObjItem item, ReferenceData data)
    {
        if (!item.IsEquipItem)
            ServerCommonDiagnostics.AssertFail("gacha magic option on no equipment");
        RefMagicOptGroupByName? group = data.MagicOpt.FindMagicOptById(Code);
        RefMagicOptLevel? level = group?.FindByMLevel(Level);
        if (group == null || level == null)
        {
            ServerCommonDiagnostics.AssertFail("gacha magic option " + Code);
            return;
        }
        if (!level.CountApplicableParams(item))
        {
            ServerCommonDiagnostics.AssertFail("gacha magic option not applicable " + Code);
            return;
        }
        uint dwValue = unchecked((uint)Value);
        RefMagicOptFunc? desc = group.FindByMLevel(level.MLevel)?.Desc;
        if (desc == null || desc.GetMin() > dwValue || desc.GetMax() < dwValue)
            ServerCommonDiagnostics.AssertFail("gacha magic option value " + dwValue);
    }
}

/// <summary>The free parameters of a gacha item (CGachaFreeParam, ctor 0x48ccd0).</summary>
public sealed class GachaFreeParam
{
    private readonly List<GachaFreeParamEntry> _entries = [];

    /// <summary>m_vecEntry: the parts in text order.</summary>
    public IReadOnlyList<GachaFreeParamEntry> Entries => _entries;

    /// <summary>
    /// CGachaFreeParam::Parse (0x48ce90): the "&lt;...&gt;" parts of a text that contains "[BIIV]"
    /// are appended. A sixth part asserts and is appended; a second part of one type (of one code
    /// for 'M') asserts and is dropped. A '&lt;' without its '&gt;' ends the parse (the original
    /// starts over and never ends).
    /// </summary>
    internal void Parse(string desc)
    {
        if (!desc.Contains("[BIIV]", StringComparison.Ordinal))
            return;
        int nPos = desc.IndexOf('<');
        while (nPos >= 0)
        {
            if (_entries.Count >= 5)
                ServerCommonDiagnostics.AssertFail("gacha free param count");
            ++nPos;
            int nEnd = desc.IndexOf('>', nPos);
            if (nEnd < 0)
                break;
            GachaFreeParamEntry entry = ParseToken(desc[nPos..nEnd]);
            if (IsDuplicate(entry))
                ServerCommonDiagnostics.AssertFail("gacha free param duplicate " + (char)entry.Type);
            else
                _entries.Add(entry);
            nPos = desc.IndexOf('<', nEnd + 1);
        }
    }

    private bool IsDuplicate(GachaFreeParamEntry entry)
    {
        foreach (GachaFreeParamEntry old in _entries)
        {
            if (old.Valid && old.Type == entry.Type &&
                (old.Type != GachaFreeParamType.MagicOption || old.Code == entry.Code))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>CGachaFreeParam::ParseToken (0x48c9a0): "T:..." into a part; an unknown type asserts.</summary>
    internal static GachaFreeParamEntry ParseToken(string token)
    {
        GachaFreeParamEntry entry = new() { Valid = true, Type = (GachaFreeParamType)(token.Length > 0 ? (byte)token[0] : 0) };
        int nColon = token.Length > 1 ? token.IndexOf(':', 1) : -1;
        if (nColon < 0)
            ServerCommonDiagnostics.AssertFail("gacha free param without ':'");
        int nPos = nColon + 1;              // npos + 1 is 0 in the original
        switch (entry.Type)
        {
            case GachaFreeParamType.MagicOption:
            {
                // A missing ',' is npos (-1 here): its substr takes the rest of the text and the
                // next search starts over at npos + 1 = 0, as in the original.
                int nComma1 = token.IndexOf(',', nPos);
                if (nComma1 < 0)
                    ServerCommonDiagnostics.AssertFail("gacha magic option without ','");
                entry.Code = PackFourCC(Field(token, nPos, nComma1));
                int nComma2 = token.IndexOf(',', nComma1 + 1);
                entry.Level = (byte)RefText.Atoi(Field(token, nComma1 + 1, nComma2));
                int nComma3 = token.IndexOf(',', nComma2 + 1);
                entry.Value = RefText.Atoi64(Field(token, nComma2 + 1, nComma3));
                break;
            }
            case GachaFreeParamType.Durability:
            case GachaFreeParamType.OptLevel:
            case GachaFreeParamType.Value:
                entry.Value = RefText.Atoi64(token[Math.Min(nPos, token.Length)..]);
                break;
            default:
                ServerCommonDiagnostics.AssertFail("gacha free param type " + (int)entry.Type);
                break;
        }
        return entry;
    }

    // substr(start, end - start) where end may be npos (the rest of the text); an end before the
    // start (a search that started over at 0) is a length that wraps, so also the rest.
    private static string Field(string text, int nStart, int nEnd)
    {
        if (nStart >= text.Length)
            return string.Empty;
        return nEnd < nStart ? text[nStart..] : text[nStart..nEnd];
    }

    /// <summary>
    /// Util_PackFourCC (0x48ce00): up to 4 characters, right aligned, the first one in the high byte
    /// ("intv" = 0x696E7476); an empty or longer text asserts (the original writes out of bounds
    /// for a longer one: only its first 4 characters count here).
    /// </summary>
    public static uint PackFourCC(string text)
    {
        if (text.Length == 0 || text.Length > 4)
            ServerCommonDiagnostics.AssertFail("PackFourCC " + text);
        int nCount = Math.Min(text.Length, 4);
        uint dwValue = 0;
        for (int i = 0; i < nCount; ++i)
            dwValue = dwValue << 8 | (byte)text[i];
        return dwValue;
    }
}

/// <summary>
/// _RefGachaItemSet (slot 0x47, RefGachaItemSetRow 0x9C bytes): one item of a gacha set. Only the
/// object and its count have known column names.
/// </summary>
public sealed class RefGachaItemSet
{
    private readonly RefParam[] _params = [new(), new(), new(), new()];

    public byte Service { get; internal set; }
    /// <summary>dw04: the gacha set.</summary>
    public uint SetID { get; internal set; }
    public uint RefItemID { get; internal set; }
    /// <summary>w0C: the weight of the row in a LOSE set.</summary>
    public ushort Weight { get; internal set; }
    public ushort Count { get; internal set; }
    /// <summary>dw10: the key of the row in a WIN set.</summary>
    public uint WinKey { get; internal set; }
    public byte B14 { get; internal set; }
    /// <summary>Param1..4 with their Desc.</summary>
    public IReadOnlyList<RefParam> Params => _params;
    /// <summary>pFreeParam: the "[BIIV]" parts of the Desc columns whose Param is set.</summary>
    public GachaFreeParam FreeParam { get; } = new();

    /// <summary>
    /// RefGachaItemSet::Read (0x497980): Service, the columns, the four Param / Desc pairs, then the
    /// checks against the item. False for a row out of service or of an unknown object (the
    /// original goes on with the null object and crashes; the row is dropped).
    /// </summary>
    internal bool Read(ref RefRowReader row, ReferenceData data)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return false;
        SetID = row.ReadUInt32();
        RefItemID = row.ReadUInt32();
        Weight = row.ReadUInt16();
        Count = row.ReadUInt16();
        WinKey = row.ReadUInt32();
        B14 = row.ReadByte();
        foreach (RefParam param in _params)
        {
            param.Param = row.ReadInt32();
            param.Desc = row.ReadString();
        }

        if (data.FindRefObj(unchecked((int)RefItemID)) is not RefObjItem item)
        {
            ServerCommonDiagnostics.AssertFail("gacha item " + RefItemID);
            return false;
        }
        if (Count == 0)
            ServerCommonDiagnostics.AssertFail("gacha count 0");
        if (Count > (uint)item.MaxStack)
            ServerCommonDiagnostics.AssertFail("gacha count above the stack");
        ushort wTypeID = item.TypeID;
        if ((wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0xC && (wTypeID & 0x60) == 0x20 && Count != 1)
            ServerCommonDiagnostics.AssertFail("gacha equipment count");
        foreach (RefParam param in _params)
        {
            if (param.Param == 0)
                continue;
            // The parts of the earlier Desc columns are checked again, as the original does.
            FreeParam.Parse(param.Desc);
            foreach (GachaFreeParamEntry entry in FreeParam.Entries)
                entry.Check(item, data);
        }
        return true;
    }
}
