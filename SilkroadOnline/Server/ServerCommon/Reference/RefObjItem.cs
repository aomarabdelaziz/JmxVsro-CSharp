using System.Globalization;
using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>A lower / upper bound column pair and its increment column (RefObjItemRange; Inc 0 for the ranges without one).</summary>
public readonly record struct RefObjItemRange(float L, float U, float Inc);

/// <summary>One ParamN / DescN column pair (RefParam, 0x20 bytes, ctor 0x515260).</summary>
public sealed class RefParam
{
    /// <summary>Param.</summary>
    public int Param { get; internal set; }
    /// <summary>Desc (as written; "xxx" for none).</summary>
    public string Desc { get; internal set; } = string.Empty;
}

/// <summary>
/// RefObjItem (vftable 0x78c820, 0x540 bytes; RefDataObj.h): the _RefObjCommon row of an item and
/// its _RefObjItem row (the row whose ID is <see cref="RefObjCommon.Link"/>).
/// </summary>
public class RefObjItem : RefObjCommon
{
    /// <summary>PARAM_COUNT.</summary>
    public const int ParamCount = 20;

    private readonly byte[] _ammoTID4 = new byte[5];
    private readonly RefParam[] _params = CreateParams();
    private readonly SortedSet<byte> _slots = [];

    private static RefParam[] CreateParams()
    {
        RefParam[] a = new RefParam[ParamCount];
        for (int i = 0; i < a.Length; ++i)
            a[i] = new RefParam();
        return a;
    }

    /// <summary>MaxStack (+198).</summary>
    public int MaxStack { get; internal set; }
    /// <summary>ReqGender (+19C).</summary>
    public byte ReqGender { get; internal set; }
    /// <summary>ReqStr (+1A0).</summary>
    public int ReqStr { get; internal set; }
    /// <summary>ReqInt (+1A4).</summary>
    public int ReqInt { get; internal set; }
    /// <summary>ItemClass (+1A8).</summary>
    public byte ItemClass { get; internal set; }
    /// <summary>SetID (+1AC).</summary>
    public int SetID { get; internal set; }
    /// <summary>Dur_L / Dur_U (+1B0).</summary>
    public RefObjItemRange Dur { get; internal set; }
    /// <summary>PD_L / PD_U / PDInc (+1BC).</summary>
    public RefObjItemRange PD { get; internal set; }
    /// <summary>ER (+1C8).</summary>
    public RefObjItemRange ER { get; internal set; }
    /// <summary>PAR (+1D4).</summary>
    public RefObjItemRange PAR { get; internal set; }
    /// <summary>BR (+1E0), no Inc column.</summary>
    public RefObjItemRange BR { get; internal set; }
    /// <summary>MD (+1EC).</summary>
    public RefObjItemRange MD { get; internal set; }
    /// <summary>MAR (+1F8).</summary>
    public RefObjItemRange MAR { get; internal set; }
    /// <summary>PDStr (+204): / 1000, no Inc column.</summary>
    public RefObjItemRange PDStr { get; internal set; }
    /// <summary>MDInt (+210): / 1000, no Inc column.</summary>
    public RefObjItemRange MDInt { get; internal set; }
    /// <summary>Quivered (+21C).</summary>
    public byte Quivered { get; internal set; }
    /// <summary>Ammo1_TID4 .. Ammo5_TID4 (+21D).</summary>
    public IReadOnlyList<byte> AmmoTID4 => _ammoTID4;
    /// <summary>SpeedClass (+222).</summary>
    public byte SpeedClass { get; internal set; }
    /// <summary>TwoHanded (+223).</summary>
    public byte TwoHanded { get; internal set; }
    /// <summary>Range (+224).</summary>
    public ushort Range { get; internal set; }
    /// <summary>PAttackMin (+228), no Inc column.</summary>
    public RefObjItemRange PAttackMin { get; internal set; }
    /// <summary>PAttackMax (+234) with PAttackInc.</summary>
    public RefObjItemRange PAttackMax { get; internal set; }
    /// <summary>MAttackMin (+240), no Inc column.</summary>
    public RefObjItemRange MAttackMin { get; internal set; }
    /// <summary>MAttackMax (+24C) with MAttackInc.</summary>
    public RefObjItemRange MAttackMax { get; internal set; }
    /// <summary>PAStrMin (+258): / 1000.</summary>
    public RefObjItemRange PAStrMin { get; internal set; }
    /// <summary>PAStrMax (+264): / 1000.</summary>
    public RefObjItemRange PAStrMax { get; internal set; }
    /// <summary>MAIntMin (+270): / 1000.</summary>
    public RefObjItemRange MAIntMin { get; internal set; }
    /// <summary>MAIntMax (+27C): / 1000.</summary>
    public RefObjItemRange MAIntMax { get; internal set; }
    /// <summary>HR (+288).</summary>
    public RefObjItemRange HR { get; internal set; }
    /// <summary>CHR (+294), no Inc column.</summary>
    public RefObjItemRange CHR { get; internal set; }
    /// <summary>Param1 / Desc1_128 .. Param20 / Desc20_128 (+2A0).</summary>
    public IReadOnlyList<RefParam> Params => _params;
    /// <summary>CoolTimeID (+520): the ID of a "cooltime:&lt;id&gt;" parameter.</summary>
    public int CoolTimeID { get; internal set; }
    /// <summary>CoolTime (+524): the Param of that parameter.</summary>
    public int CoolTime { get; internal set; }
    /// <summary>m_dw528: the column after ChildItemCount.</summary>
    public uint Dw528 { get; internal set; }
    /// <summary>pLinkTables (+52C): the data streams of a 3/3/13/14 or 3/3/13/15 item, null otherwise.</summary>
    public RefObjItemLinkTables? LinkTables { get; internal set; }
    /// <summary>m_setSlot (+530): FixedTermCosItem (3/3/3/2): 1, the slot values of Desc2, 0xFF.</summary>
    public IReadOnlySet<byte> Slots => _slots;
    /// <summary>MaxMagicOptCount (+53C).</summary>
    public byte MaxMagicOptCount { get; internal set; }
    /// <summary>ChildItemCount (+53D).</summary>
    public byte ChildItemCount { get; internal set; }

    /// <summary>L and U; the increment column when <paramref name="bInc"/>; the bounds / 1000 when <paramref name="bPermill"/> (CRefRow::ReadRange).</summary>
    private static RefObjItemRange ReadRange(ref RefRowReader row, bool bInc, bool bPermill)
    {
        float l = row.ReadSingle();
        float u = row.ReadSingle();
        if (bPermill)
        {
            l = (float)(l / 1000.0);
            u = (float)(u / 1000.0);
        }
        float inc = bInc ? row.ReadSingle() : 0.0f;
        return new RefObjItemRange(l, u, inc);
    }

    /// <summary>
    /// A "cooltime:&lt;id&gt;" parameter (lower case; the ID decimal or "0x" hex): CoolTimeID, CoolTime;
    /// false (assert + log) without a ':' or a value that cannot be read.
    /// </summary>
    private bool ReadCoolTime(string strDesc, RefParam param)
    {
        int nColon = strDesc.IndexOf(':', StringComparison.Ordinal);
        if (nColon >= 0)
        {
            string strValue = strDesc[(nColon + 1)..];
            int nValue;
            bool bRead = true;
            bool bOverflow = false;
            if (strValue.Contains("0x", StringComparison.Ordinal))
                bRead = RefText.TryScanHex(strValue, out nValue);
            else
                nValue = RefText.Atoi(strValue, out bOverflow);
            // errno EINVAL / ERANGE of the original: the overflow of atoi.
            if (bRead && !bOverflow)
            {
                CoolTimeID = nValue;
                CoolTime = param.Param;
                return true;
            }
        }
        ServerCommonDiagnostics.AssertFail("RefObjItem::ReadCoolTime");
        ServerCommonDiagnostics.LogPrintf(0x2000000,
            $"invalid parameter has been assigned for item cooltime: {CodeName128}, {param.Desc}");
        return false;
    }

    /// <summary>
    /// The skill of an item skill / fortress item (0x48fa80 part): Params[0].Desc is the skill code
    /// name, its ID goes into Params[0].Param. An empty name or an unknown skill only shows a box.
    /// </summary>
    private void BindSkill(ReferenceData data, string strNotSet, string strUnknown)
    {
        string strSkill = _params[0].Desc;
        if (strSkill.Length == 0)
        {
            ServerCommonDiagnostics.MessageBox(strNotSet.Replace("%s", CodeName128, StringComparison.Ordinal));
            return;
        }
        RefSkill? skill = data.FindSkillByCodeName(strSkill);
        if (skill == null)
        {
            ServerCommonDiagnostics.MessageBox(strUnknown.Replace("%s", strSkill, StringComparison.Ordinal));
            return;
        }
        _params[0].Param = skill.ID;
    }

    /// <summary>FixedTermCosItem: 1, the comma separated slot values of Params[1].Desc, 0xFF; a value 0 ends the list with a box.</summary>
    private void ReadFixedTermSlots()
    {
        string strDesc = _params[1].Desc;
        _slots.Add(1);
        int nPos = 0;
        for (;;)
        {
            int nComma = nPos <= strDesc.Length ? strDesc.IndexOf(',', nPos) : -1;
            if (nComma < 0 && strDesc.Length <= nPos)
                break;
            // atoi stops at the comma.
            byte btSlot = (byte)RefText.Atoi(strDesc[nPos..]);
            if (btSlot == 0)
            {
                ServerCommonDiagnostics.MessageBox("FreeParam2_Desc is error, at FixedTermCosItem");
                break;
            }
            _slots.Add(btSlot);
            if (nComma < 0)
                break;
            nPos = nComma + 1;
        }
        _slots.Add(0xFF);
    }

    /// <summary>
    /// RefObjItem::RegisterSpecialItem (0x4a1210): the IDs of quest / event items go into the set.
    /// </summary>
    internal static void RegisterSpecialItem(ushort wTypeID, HashSet<int> setID, int nID, string strCodeName)
    {
        ushort w = wTypeID;
        if (RefTypeID.Is(w, 0, 3, 3, 8) || RefTypeID.Is(w, 0, 3, 2)
            || RefTypeID.IsItemEtcType13(w)
            || RefText.StartsWithNoCase(strCodeName, "ITEM_QNO")
            || RefText.StartsWithNoCase(strCodeName, "ITEM_QTUTORIAL")
            || RefText.StartsWithNoCase(strCodeName, "ITEM_QSP")
            || RefText.StartsWithNoCase(strCodeName, "ITEM_QCX")
            || RefText.StartsWithNoCase(strCodeName, "ITEM_ETC_E")
            || RefText.StartsWithNoCase(strCodeName, "SN_ITEM_EVENT")
            || RefText.StartsWithNoCase(strCodeName, "SN_ITEM_ETC_TAIWAN_50000_GOLD"))
        {
            setID.Add(nID);
        }
    }

    /// <summary>RefObjItem::vf01 (0x48fa80): the common row, then the _RefObjItem row of Link.</summary>
    internal override int Read(ref RefRowReader row, ReferenceData data)
    {
        int nID = base.Read(ref row, data);
        if (Country == 2)
        {
            ServerCommonDiagnostics.MessageBox(RefDataTexts.CountryItem);
            ServerCommonDiagnostics.AssertFail("RefObjItem::Read Country 2");
        }
        if (nID == 0 || Link == 0)
            ServerCommonDiagnostics.AssertFail("RefObjItem::Read nID && m_dwLink");
        DBRecord? itemRow = data.FindRowInTableByID(0xC, Link);
        if (itemRow == null)
        {
            ServerCommonDiagnostics.LogPrintf(0x2000000,
                $"Can't find associated item data [RefObjCommon ID: {nID}, RefItem ID: {Link}]");
            ServerCommonDiagnostics.AssertFail("RefObjItem::Read no _RefObjItem row");
            return 0;
        }

        RefRowReader item = new(itemRow);
        int nItemID = item.ReadInt32();
        if (nItemID != Link)
        {
            ServerCommonDiagnostics.MessageBox("ItemID don't differ with Link from RefObjItem");
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(461): dwItemID == m_dwLink");
        }
        MaxStack = item.ReadInt32();
        ReqGender = item.ReadByte();
        ReqStr = item.ReadInt32();
        ReqInt = item.ReadInt32();
        ItemClass = item.ReadByte();
        SetID = item.ReadInt32();
        if (ItemClass == 0)
        {
            ServerCommonDiagnostics.MessageBox("ItemClass must be not zero");
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(484): m_btItemClass > 0");
        }
        Dur = ReadRange(ref item, false, false);
        PD = ReadRange(ref item, true, false);
        ER = ReadRange(ref item, true, false);
        PAR = ReadRange(ref item, true, false);
        BR = ReadRange(ref item, false, false);
        MD = ReadRange(ref item, true, false);
        MAR = ReadRange(ref item, true, false);
        PDStr = ReadRange(ref item, false, true);
        MDInt = ReadRange(ref item, false, true);
        Quivered = item.ReadByte();
        for (int i = 0; i < 5; ++i)
            _ammoTID4[i] = item.ReadByte();
        SpeedClass = item.ReadByte();
        TwoHanded = item.ReadByte();
        Range = item.ReadUInt16();
        PAttackMin = ReadRange(ref item, false, false);
        PAttackMax = ReadRange(ref item, true, false);
        MAttackMin = ReadRange(ref item, false, false);
        MAttackMax = ReadRange(ref item, true, false);
        PAStrMin = ReadRange(ref item, false, true);
        PAStrMax = ReadRange(ref item, false, true);
        MAIntMin = ReadRange(ref item, false, true);
        MAIntMax = ReadRange(ref item, false, true);
        HR = ReadRange(ref item, true, false);
        CHR = ReadRange(ref item, false, false);

        CoolTimeID = 0;
        CoolTime = 0;
        for (int i = 0; i < ParamCount; ++i)
        {
            RefParam param = _params[i];
            param.Param = item.ReadInt32();
            param.Desc = item.ReadString();
            string strDesc = DBTable.LowerMbcs(param.Desc);
            if (strDesc == RefText.Unused)
                continue;
            if (strDesc.Contains("cooltime", StringComparison.Ordinal))
            {
                if (!ReadCoolTime(strDesc, param))
                    return 0;
                continue;
            }
            if (RefTypeID.Is(TypeID, 0, 3, 3, 3, 1) || RefTypeID.Is(TypeID, 0, 3, 3, 3, 3))
            {
                if (i == 0)
                    _params[0].Param /= 1000;
            }
            else if (RefTypeID.Is(TypeID, 0, 3, 3, 13))
            {
                int nTID4 = TypeID >> 11;
                if (i == 0 && nTID4 >= 1 && nTID4 <= 3)
                    BindSkill(data, "Ooops! Item skill is not set..!! [%s]", "Ooops! Can't find Item bound skill [%s]");
            }
            else if (RefTypeID.Is(TypeID, 0, 3, 3, 1, 10) || RefTypeID.Is(TypeID, 0, 3, 3, 6, 2))
            {
                if (i == 0)
                    BindSkill(data, "Ooops! Fortress Item skill is not set..!! [%s]", "Ooops! Can't find Fortress Item bound skill [%s]");
            }
        }
        MaxMagicOptCount = item.ReadByte();

        int nMaxMagicOpt = 9;
        if (RefTypeID.Is(TypeID, 0, 3, 1, 13, 1))
            nMaxMagicOpt = 2;
        else if (RefTypeID.Is(TypeID, 0, 3, 1, 13, 2))
            nMaxMagicOpt = 4;
        else if (RefTypeID.Is(TypeID, 0, 3, 1, 13, 3))
            nMaxMagicOpt = 1;
        else if (RefTypeID.Is(TypeID, 0, 3, 1, 13, 4))
            nMaxMagicOpt = 2;
        if (MaxMagicOptCount > nMaxMagicOpt)
        {
            ServerCommonDiagnostics.MessageBox(string.Format(CultureInfo.InvariantCulture, RefDataTexts.MagicOptCount,
                MaxMagicOptCount, MaxMagicOptCount, nMaxMagicOpt));
            ServerCommonDiagnostics.AssertFail("RefObjItem::Read MaxMagicOptCount");
            return 0;
        }
        ChildItemCount = item.ReadByte();
        if (RefTypeID.Is(TypeID, 0, 3, 1, 13) && ChildItemCount > 1)
        {
            ServerCommonDiagnostics.MessageBox(string.Format(CultureInfo.InvariantCulture, RefDataTexts.AvatarItemCount,
                ChildItemCount, ChildItemCount, 1));
            ServerCommonDiagnostics.AssertFail("RefObjItem::Read ChildItemCount");
            return 0;
        }
        Dw528 = item.ReadUInt32();

        // The data stream parameters: Params[1..4] of 3/3/13/14, Params[1..2] of 3/3/13/15, those
        // whose Param is 1.
        bool bLimitItem = RefTypeID.Is(TypeID, 0, 3, 3, 13, 15);
        if (RefTypeID.Is(TypeID, 0, 3, 3, 13, 14) || bLimitItem)
        {
            LinkTables = new RefObjItemLinkTables();
            int nCount = bLimitItem ? 3 : 5;
            for (int i = 1; i < nCount; ++i)
            {
                if (_params[i].Param == 1)
                    LinkTables.ParseDataStreams(_params[i].Desc);
            }
        }

        RegisterSpecialItem(TypeID, data.SpecialItemIDSet, nID, CodeName128);
        RefSpecialCodeList.Item.ApplyToItem(this);

        // FixedTermCosItem (3/3/3/2): the slot values of Params[1].Desc.
        if (RefTypeID.Is(TypeID, 0, 3, 3, 3, 2) && _params[1].Desc != RefText.Unused)
            ReadFixedTermSlots();

        if (RefTypeID.Is(TypeID, 0, 3, 1, 7, 4))
        {
            ServerCommonDiagnostics.MessageBox(
                $"Ooops! Check TypeID! Applyed Avatar Item system. Why exist this event item! [{CodeName128}]");
            ServerCommonDiagnostics.AssertFail("RefObjItem::Read 3/1/7/4");
            return 0;
        }
        return nID;
    }

    /// <summary>RefObjItem::IsWithinMaxStack (0x51ac70).</summary>
    public bool IsWithinMaxStack(ushort wCount) => wCount <= MaxStack;

    /// <summary>
    /// RefObjItem::GetDurabilityRange (0x51ae20): accessories 1..1, 3/1/13/4 0..0, other equipment
    /// the Dur bounds (truncated); 0..0 for an object that is no equipment.
    /// </summary>
    public void GetDurabilityRange(out int nMin, out int nMax)
    {
        if (!IsEquipItem)
        {
            nMin = 0;
            nMax = 0;
            return;
        }
        if (RefTypeID.IsAccessoryType(TypeID))
        {
            nMin = 1;
            nMax = 1;
        }
        else if (RefTypeID.Is(TypeID, 0, 3, 1, 13, 4))
        {
            nMin = 0;
            nMax = 0;
        }
        else
        {
            nMin = (int)(long)Dur.L;
            nMax = (int)(long)Dur.U;
        }
    }

    /// <summary>RefObjItem::IsValidDurability (0x51aef0).</summary>
    public bool IsValidDurability(uint dwValue)
    {
        if (!RefTypeID.Is(TypeID, 0, 3, 1))
            return false;
        bool bEquip = IsEquipItem;
        GetDurabilityRange(out int nMin, out int nMax);
        if (!bEquip)
            return dwValue == (uint)nMin;
        if (RefTypeID.IsAccessoryType(TypeID) || RefTypeID.Is(TypeID, 0, 3, 1, 13, 4))
            return dwValue == (uint)nMin;
        return (uint)nMin <= dwValue && (uint)nMax >= dwValue;
    }

    /// <summary>RefObjItem::IsValidDurabilityOrStack (0x51adc0): stack for ETC items, durability for equipment, 0 otherwise.</summary>
    public bool IsValidDurabilityOrStack(uint dwValue)
    {
        ushort w = TypeID;
        if ((w & 2) != 0)
            return dwValue == 0;
        if (RefTypeID.Is(w, 0, 3, 3))
            return IsWithinMaxStack((ushort)dwValue);
        if (!RefTypeID.Is(w, 0, 3, 1))
            return dwValue == 0;
        return IsValidDurability(dwValue);
    }
}
