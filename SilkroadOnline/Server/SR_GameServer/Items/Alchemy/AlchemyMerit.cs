using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Alchemy;

/// <summary>
/// The alchemy merit of an item (GObjPC.cpp:10954 AlchemyMeritOp, 11066 CGObjPC::CalcAlchemyMerit;
/// RefInstanceGenerator.cpp:84 CReferenceData::GetAlchemyMerit). The seven operations of the
/// original's player (m_vecAlchemyMeritOp, one per group) are the group switches here.
/// </summary>
public static class AlchemyMerit
{
    /// <summary>ALCHEMY_GROUP_RARITY.</summary>
    public const int GroupRarity = 0;
    /// <summary>ALCHEMY_GROUP_OPTLV.</summary>
    public const int GroupOptLv = 1;
    /// <summary>ALCHEMY_GROUP_ATTR.</summary>
    public const int GroupAttr = 2;
    /// <summary>ALCHEMY_GROUP_3: the weight of the attributes.</summary>
    public const int Group3 = 3;
    /// <summary>ALCHEMY_GROUP_MAGPARAM: the weight of the magic parameters.</summary>
    public const int GroupMagParam = 4;
    /// <summary>ALCHEMY_GROUP_RESULT.</summary>
    public const int GroupResult = 5;
    /// <summary>ALCHEMY_GROUP_CLASS.</summary>
    public const int GroupClass = 6;
    /// <summary>ALCHEMY_GROUP_COUNT.</summary>
    public const int GroupCount = 7;

    private const int AttrValueBits = 5;
    private const int AttrValueEnd = 0x3C;
    private const double AttrValueMax = 31.0;
    private const byte ItemMaxMagParam = 12;

    /// <summary>
    /// CReferenceData::GetAlchemyMerit (RefInstanceGenerator.cpp:84): af20[category] of the first
    /// row of the group's map at or above the value (the last row past the end); 0 for a category
    /// outside 0 .. 3, an unknown group or an empty map.
    /// </summary>
    public static float GetMerit(ReferenceData refData, int nCategory, int nGroup, byte byValue)
    {
        if (nCategory < 0 || nCategory >= 4 || nGroup < 0 || nGroup >= refData.AlchemyMerits.Count)
            return 0.0f;
        IReadOnlyDictionary<byte, RefAlchemyMerit> map = refData.AlchemyMerits[nGroup];
        if (map.Count == 0)
            return 0.0f;
        RefAlchemyMerit? merit = null;
        foreach (byte byKey in map.Keys.Order())
        {
            merit = map[byKey];
            if (byKey >= byValue)
                break;
        }
        return merit!.Floats[nCategory];
    }

    /// <summary>
    /// AlchemyMeritOp::GetCategory (vf03, 0x4F2530): 0 weapon, 1 armor, 2 accessory, 3 shield; any
    /// other item is asserted and 4.
    /// </summary>
    public static int GetCategory(InventoryItem item)
    {
        if (item.IsWeapon)
            return 0;
        if (item.IsArmor)
            return 1;
        if (item.IsAccessory)
            return 2;
        if (item.IsShield)
            return 3;
        Diagnostics.AssertFail("AlchemyMeritOp::GetCategory: no category");
        return 4;
    }

    /// <summary>
    /// The value of the group's operation (vf00): Rarity (0), the total plus (1, GetOptLevel(1, 0)),
    /// the Variance (2), the class within the degree (6, ItemClass - ((ItemClass + 2) / 3 - 1) x 3 in
    /// BYTE arithmetic); 0 for the other groups and without a reference.
    /// </summary>
    public static long GetValue(ReferenceData refData, int nGroup, InventoryItem item)
    {
        RefObjItem? reference = item.RefItem;
        switch (nGroup)
        {
            case GroupRarity:
                return reference?.Rarity ?? 0;
            case GroupOptLv:
                return item.GetOptLevel(refData, true, 0);
            case GroupAttr:
                return item.Record.Variance;
            case GroupClass:
                if (reference == null)
                    return 0;
                byte byClass = reference.ItemClass;
                return (byte)(byClass - (byte)(((byClass + 2) / 3 - 1) * 3));
            default:
                return 0;
        }
    }

    /// <summary>
    /// AlchemyMeritOp::GetItemMerit (vf02, 0x4F25B0): the merit of the item's value (as a byte) in
    /// the group's table, 0 for an item without a category; always 0 for the attribute group (ATTRGroupOp).
    /// </summary>
    public static float GetItemMerit(ReferenceData refData, int nGroup, InventoryItem item)
    {
        if (nGroup == GroupAttr)
            return 0.0f;
        int nCategory = GetCategory(item);
        if (nCategory == 4)
            return 0.0f;
        return GetMerit(refData, nCategory, nGroup, unchecked((byte)GetValue(refData, nGroup, item)));
    }

    /// <summary>
    /// CGObjPC::CalcAlchemyMerit (GObjPC.cpp:11066): 0 for an item that cannot be traded or has no
    /// category. The merits of the groups (not 2 / 5); each 5-bit value of the variance (as a part
    /// of 31) weighs the attribute merit in percent by group 3; each magic parameter its value in
    /// units of its maximum times Param10 of its option, weighed by group 4. The sum OptLv + magic
    /// parameters + ATTR + Class x Rarity (255 or more asserts) is looked up in the result table.
    /// </summary>
    public static float Calc(ReferenceData refData, InventoryItem item)
    {
        if (!item.CanTrade)
            return 0.0f;
        int nCategory = GetCategory(item);
        if (nCategory >= 4)
            return 0.0f;
        float[] merits = new float[GroupCount];
        for (int i = 0; i < GroupCount; ++i)
        {
            if (i != GroupResult && i != GroupAttr)
                merits[i] = GetItemMerit(refData, i, item);
        }

        float fWeight3 = merits[Group3];
        long nVariance = GetValue(refData, GroupAttr, item);
        int nAttr = 0;
        for (int nShift = 0; nShift < AttrValueEnd; nShift += AttrValueBits)
        {
            int nValue = (byte)(nVariance >> nShift) & 0x1F;
            float fRatio = (float)(nValue / AttrValueMax);
            if (fRatio != 0.0)
            {
                float fAttrMerit = GetMerit(refData, nCategory, GroupAttr, (byte)nAttr);
                merits[GroupAttr] = (float)(fRatio / 100.0 * fAttrMerit * fWeight3 + merits[GroupAttr]);
            }
            ++nAttr;
        }

        float fMagParam = 0.0f;
        float fWeight4 = merits[GroupMagParam];
        byte byNum = item.Record.MagParamNum;
        if (byNum > ItemMaxMagParam)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byNum}) is out of range");
            Diagnostics.AssertFail("CGObjPC::CalcAlchemyMerit: MagParamNum");
        }
        for (int i = 0; i < byNum; ++i)
        {
            RefMagicOptFunc? desc = item.GetMagParamDesc(refData, i, out _, out uint dwValue, out _);
            if (desc == null)
                continue;
            RefMagicOptGroupByName? option = refData.MagicOpt.FindMagicOptById(desc.Code);
            uint dwParam10 = option?.Param10 ?? 0;
            uint dwMax = desc.GetMax();
            if (dwValue != 0 && dwMax != 0 && dwParam10 != 0)
            {
                uint dwUnits = unchecked(dwParam10 * (dwValue / dwMax));
                fMagParam = (float)((double)dwUnits * fWeight4 + fMagParam);
            }
        }

        merits[GroupResult] = merits[1] + fMagParam + merits[2] + merits[6] * merits[0];
        if (merits[GroupResult] >= 255.0)
            Diagnostics.AssertFail("CGObjPC::CalcAlchemyMerit: 255 or more");
        return GetMerit(refData, nCategory, GroupResult, unchecked((byte)(int)merits[GroupResult]));
    }

    /// <summary>
    /// CReferenceData::FindGradeItem (RefInstanceGenerator.cpp:69) of RefObjItem::GetGradeInfo
    /// (sub_6BF190) of the reference with <paramref name="byExtra"/>: the first special item that
    /// is the grade item of the info (RefObjItem::IsGradeItemOf: CheckGradeKind 1, the kind is its
    /// Rarity, the grade + 1 its ItemClass, the extra byte its Params[7]); null for none.
    /// </summary>
    public static RefObjItem? FindGradeItem(ReferenceData refData, RefObjItem reference, byte byExtra)
    {
        Enchant.EnchantUpperReinforce.GetGradeInfo(reference, out byte byGrade, out byte byKind, out ushort wTypeID);
        foreach (RefObjCommon special in refData.SpecialItems)
        {
            if (special is not RefObjItem candidate)
                continue;
            if (Enchant.EnchantUpperReinforce.CheckGradeKind(candidate, wTypeID) == 1
                && byKind == candidate.Rarity
                && byGrade + 1 == candidate.ItemClass
                && byExtra == unchecked((byte)candidate.Params[7].Param))
                return candidate;
        }
        return null;
    }
}
