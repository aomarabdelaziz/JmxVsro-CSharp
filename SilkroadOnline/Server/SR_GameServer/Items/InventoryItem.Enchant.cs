using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The parts of CGItem / CGItemEquip the enchantments use (GItem.cpp, GItemEquip.cpp,
/// GameWorldContextEX.cpp, OpenMarketAgent.cpp): the magic parameters that change, the degree,
/// the reinforce item kinds, the variance and the sockets (the type 1 binding options).
/// </summary>
public partial class InventoryItem
{
    /// <summary>The binding option type of the sockets.</summary>
    public const byte SocketBindingOptionType = 1;

    /// <summary>CGObj::IsReinforceRecipe (slot 43, 0x4836C0): an elixir (TypeID 3-3-10-1).</summary>
    public bool IsReinforceRecipe => RefTypeID.Is(TypeID, 0, 3, 3, 10, 1);
    /// <summary>CGObj::IsReinforceProbUP (slot 44, 0x4837B0): a probability item (TypeID 3-3-10-2).</summary>
    public bool IsReinforceProbUP => RefTypeID.Is(TypeID, 0, 3, 3, 10, 2);
    /// <summary>CGObj::IsReinforceType4 (slot 268, 0x483710): an upper reinforce stone (TypeID 3-3-10-4).</summary>
    public bool IsReinforceType4 => RefTypeID.Is(TypeID, 0, 3, 3, 10, 4);
    /// <summary>A storage item 3-2-3-1 (InstanceItem_IsTypeID (TypeID, 2, 3, 1), the magic cube).</summary>
    public bool IsLinkedStorageItem => RefTypeID.Is(TypeID, 0, 3, 2, 3, 1);
    /// <summary>CGObj::IsCashItem (slot 47, 0x483890): an item (TypeID1 3, not bionic) with the cash bit (bit 0).</summary>
    public bool IsCashItem => (TypeID & 2) == 0 && (TypeID & 0x1C) == 0xC && (TypeID & 1) != 0;

    /// <summary>
    /// CGItem::GetDegree (0x4775A0): 0 for ItemClass 0; an equipment's degree is
    /// (ItemClass - 1) / 3 + 1, any other item's its ItemClass.
    /// </summary>
    public int GetDegree()
    {
        int nClass = RefItem?.ItemClass ?? 0;
        if (nClass == 0)
            return 0;
        if (IsEquip)
            return (nClass - 1) / 3 + 1;
        return nClass;
    }

    /// <summary>
    /// CGItem::GetMagParamCapacity (GItem.cpp:1056): 0 for no equipment; MaxMagicOptCount plus one
    /// per 'dura' / 'nrep' parameter, at most 12. A count above 12 and an unknown option are
    /// logged and asserted.
    /// </summary>
    public byte GetMagParamCapacity(ReferenceData refData)
    {
        if (!IsEquip)
            return 0;
        byte byNum = Record.MagParamNum;
        byte byMax = RefItem?.MaxMagicOptCount ?? 0;
        if (byNum > InstanceItem.MagParamCount)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byNum}) is out of range");
            Diagnostics.AssertFail("CGItem::GetMagParamCapacity");
        }
        byte byExtra = 0;
        // The original reads past the 12 parameters of an out-of-range count; the port stops at 12.
        int nCount = Math.Min((int)byNum, InstanceItem.MagParamCount);
        for (int i = 0; i < nCount; ++i)
        {
            ushort wID = (ushort)Record.GetMagParam(i);
            RefMagicOptFunc? desc = refData.MagicOpt.FindMagicOption(wID, out _);
            if (desc == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Magopt ID = {wID} is not exist!!");
                Diagnostics.AssertFail("CGItem::GetMagParamCapacity");
            }
            else if (desc.Code == MagParamCode.Dura || desc.Code == MagParamCode.NRep)
            {
                ++byExtra;
            }
        }
        byte byCapacity = (byte)(byMax + byExtra);
        if (byCapacity >= InstanceItem.MagParamCount)
            byCapacity = InstanceItem.MagParamCount;
        return byCapacity;
    }

    /// <summary>
    /// CGItem::AddMagParam (GItem.cpp:998): a new parameter (<paramref name="dwHigh"/> the value,
    /// <paramref name="dwLow"/> the ID) after the others, MagParamNum + 1 (group 5); false for no
    /// equipment or a full item.
    /// </summary>
    public bool AddMagParam(ReferenceData refData, uint dwLow, uint dwHigh)
    {
        if (!IsEquip)
            return false;
        byte byNum = GetMagParamNum();
        if (byNum >= GetMagParamCapacity(refData))
            return false;
        Record.SetMagParam(byNum, MakeMagParam(dwLow, dwHigh));
        Record.MagParamNum = (byte)(Record.MagParamNum + 1);
        return true;
    }

    /// <summary>
    /// CGItem::SetMagParam (GItem.cpp:1013): the parameter <paramref name="nIndex"/> gets the ID
    /// and value; false for no equipment or an index out of the capacity or the count.
    /// </summary>
    public bool SetMagParam(ReferenceData refData, int nIndex, uint dwLow, uint dwHigh)
    {
        if (!IsEquip || nIndex < 0 || nIndex >= GetMagParamCapacity(refData) || nIndex >= GetMagParamNum())
            return false;
        Record.SetMagParam(nIndex, MakeMagParam(dwLow, dwHigh));
        return true;
    }

    /// <summary>
    /// CGItem::RemoveMagParam (GItem.cpp:1024): the parameters after <paramref name="nIndex"/>
    /// move down, the last becomes 0 and MagParamNum - 1 (group 5); false as
    /// <see cref="SetMagParam"/>.
    /// </summary>
    public bool RemoveMagParam(ReferenceData refData, int nIndex)
    {
        if (!IsEquip || nIndex < 0 || nIndex >= GetMagParamCapacity(refData) || nIndex >= GetMagParamNum())
            return false;
        int nNum = GetMagParamNum();
        for (int i = nIndex + 1; i < nNum; ++i)
            Record.SetMagParam(i - 1, Record.GetMagParam(i));
        Record.SetMagParam(nNum - 1, 0);
        Record.MagParamNum = (byte)(Record.MagParamNum - 1);
        return true;
    }

    /// <summary>
    /// CGItem::GetMagParamAt (GItem.cpp:921): the descriptor of the parameter
    /// <paramref name="nIndex"/> with its ID, high WORD and value; null (the outs untouched, here 0)
    /// out of range.
    /// </summary>
    public RefMagicOptFunc? GetMagParamAt(ReferenceData refData, int nIndex, out ushort wID, out ushort wHigh, out uint dwValue)
    {
        wID = 0;
        wHigh = 0;
        dwValue = 0;
        if (nIndex < 0 || nIndex >= GetMagParamNum())
            return null;
        ulong nParam = (ulong)Record.GetMagParam(nIndex);
        dwValue = (uint)(nParam >> 32);
        wID = (ushort)nParam;
        wHigh = (ushort)((uint)nParam >> 16);
        return refData.MagicOpt.FindMagicOption(wID, out _);
    }

    /// <summary>
    /// CGItem::FindMagParamByCode (sub_4991B0, GItemEquip.cpp:1159): the index of the first
    /// parameter whose level has the code <paramref name="dwCode"/> and the ID
    /// <paramref name="wFindID"/>; -1 without one (the outs keep the last parameter read). A count
    /// above 12 is logged and asserted each time it is read.
    /// </summary>
    public int FindMagParamByCode(ReferenceData refData, out ushort wID, uint dwCode, ushort wFindID, out ushort wHigh, out uint dwValue)
    {
        wID = 0;
        wHigh = 0;
        dwValue = 0;
        for (int i = 0; ; ++i)
        {
            byte byNum = Record.MagParamNum;
            if (byNum > InstanceItem.MagParamCount)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byNum}) is out of range");
                Diagnostics.AssertFail("CGItem::FindMagParamByCode");
            }
            // The original reads past the 12 parameters of an out-of-range count; the port stops at 12.
            if (i >= byNum || i >= InstanceItem.MagParamCount)
                return -1;
            ulong nParam = (ulong)Record.GetMagParam(i);
            dwValue = (uint)(nParam >> 32);
            wID = (ushort)nParam;
            wHigh = (ushort)((uint)nParam >> 16);
            RefMagicOptFunc? desc = refData.MagicOpt.FindMagicOptLevelEntry(wID)?.Desc;
            if (desc != null && desc.Code == dwCode && wFindID == wID)
                return i;
        }
    }

    /// <summary>
    /// CGItemEquip::SetVariance (sub_4973F0, GItemEquip.cpp:607): the 5 bits
    /// <paramref name="nIndex"/> of the Variance get <paramref name="nValue"/> (group 4), the stats
    /// are rebuilt and the dirty groups go to the database (<paramref name="postBrutalQuery"/>,
    /// AQ_BrutalQuery::Post). An index out of 0 .. 12 or a value above 31 asserts (false).
    /// </summary>
    public bool SetVariance(ReferenceData refData, int nIndex, int nValue, Func<string, bool> postBrutalQuery)
    {
        if (nIndex < 0 || nIndex > 12 || nValue > 31)
        {
            Diagnostics.AssertFail("CGItemEquip::SetVariance");
            return false;
        }
        int nShift = 5 * nIndex;
        ulong nMask = ~(0x1FUL << nShift);
        ulong nBits = (ulong)(long)(nValue & 0x1F) << nShift;
        Record.Variance = (long)(((ulong)Record.Variance & nMask) | nBits);
        UpdateStats(refData, 0);
        Record.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
            postBrutalQuery(sql);
        return true;
    }

    /// <summary>CGItem::GetBindingOption1 (sub_4925D0): the size of the type 1 list (the sockets).</summary>
    public int GetBindingOption1() => Record.FindBindingOptions(SocketBindingOptionType)?.Count ?? 0;

    /// <summary>
    /// CGItem::GetSocketState (GItem.cpp:1237): 0 without the socket <paramref name="bySlot"/>,
    /// 1 for an empty socket, 2 for a socket that holds a stone.
    /// </summary>
    public byte GetSocketState(byte bySlot)
    {
        var list = Record.FindBindingOptions(SocketBindingOptionType);
        if (list == null)
            return 0;
        foreach (InstanceBindingOptionWithItem? option in list)
        {
            if (option!.nSlot == bySlot)
                return (byte)((option.nOptID != 0 ? 1 : 0) + 1);
        }
        return 0;
    }

    /// <summary>
    /// CGItem::GetBindOption (GItem.cpp:1208): the socket <paramref name="bySlot"/>; without it
    /// the invalid arguments are logged (with the original's source path and line) and null.
    /// </summary>
    public InstanceBindingOptionWithItem? GetBindOption(byte bySlot)
    {
        InstanceBindingOptionWithItem? option = Record.FindBindingOption(bySlot);
        if (option != null)
            return option;
        Diagnostics.Log(LogFlags.Warning,
            $"##Invalid arguments used!![ItemDBID:{ID64}][OptType:{1}][idx:{bySlot}]## D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GItem.cpp CGItem::GetBindOption 2105");
        return null;
    }

    private static long MakeMagParam(uint dwLow, uint dwHigh) => (long)(((ulong)dwHigh << 32) | dwLow);
}
