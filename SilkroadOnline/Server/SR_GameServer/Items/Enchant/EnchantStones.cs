using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// The stone / avatar enchantments of Enchant_EnchantAvatarItem.cpp: what the three classes share
/// (sub_503EE0, sub_503D30, 0x506380).
/// </summary>
public abstract class StoneEnchant : Enchant
{
    /// <summary>The inlined CEnchant constructor.</summary>
    protected StoneEnchant(Game game, PlayerCharacter player) : base(game, player)
    {
    }

    /// <summary>0x506380: 1.</summary>
    public override ushort Slot05() => 1;

    /// <summary>sub_503D30: slot 6 plus the player's parameter 172.</summary>
    public override int SumSuccessRatio() => GetSuccessRatio() + Enchanting.GetParam(Player, 172);

    /// <summary>
    /// sub_503EE0 (CEnchant_EnchantMagicStone / CEnchant_EnchantAvatarItem slot 0): an equipment
    /// goes to entry 0, a 3-3-11-1 or 3-3-11-7 item to entry 1; a taken entry is refused.
    /// </summary>
    protected ushort SetEquipOrMagicStone(uint dwSlot, InventoryItem? item)
    {
        if (item == null)
            return 2;
        int nIndex;
        if (item.IsEquip)
        {
            nIndex = 0;
        }
        else
        {
            if (!RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 1) && !IsTypeID_3_3_11_7(item.TypeID))
                return EnchantError.WrongItem;
            nIndex = 1;
        }
        MakeStuffEntry entry = GetEntries()[nIndex];
        if (entry.Item != null)
            return EnchantError.EntryUsed;
        entry.Slot = dwSlot;
        entry.Item = item;
        entry.Count = 1;
        return 1;
    }

    /// <summary>RefTID_Is_3_3_11_7 (0x51dd60, RefDataMisc.cpp:622).</summary>
    private static bool IsTypeID_3_3_11_7(ushort w) =>
        (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 0x60) == 0x60 && (w & 0x780) == 0x580 && (w & 0xF800) == 0x3800;

    /// <summary>
    /// The shared body of the magic stone and avatar enchantments (CEnchant_EnchantMagicStone::vf09
    /// / CEnchant_EnchantAvatarItem::vf09) from the level on: the parameter of the level is found,
    /// the 'rep' / 'astr' rules, the new value (+1 up to 6 or 7 for the counters, else a roll) and
    /// the parameter is set or added. <paramref name="bAdded"/> is true when the item changed.
    /// </summary>
    protected ushort ApplyMagicLevel(InventoryItem target, byte byMagParamNum, RefMagicOptLevel level, int nIndex,
                                     ushort wFoundID, uint dwValue, bool bApe, out bool bAdded, out uint dwNew)
    {
        bAdded = false;
        dwNew = 0;
        ushort wID = nIndex == -1 ? level.ID : wFoundID;
        RefMagicOptFunc desc = level.Desc!;
        uint dwCode = desc.Code;
        if (dwCode == EnchantMagCode.Rep && nIndex == -1)
            return EnchantError.NoRep;
        if (dwCode == EnchantMagCode.Astr)
        {
            if (target.FindMagParam(RefData, EnchantMagCode.Atha, out _, out uint dwAtha, out _, out _) == -1 || dwAtha <= dwValue)
                return EnchantError.AstrAboveAtha;
        }
        if (dwCode is EnchantMagCode.Atha or EnchantMagCode.Luck or EnchantMagCode.Soli or EnchantMagCode.Astr
            || (bApe && dwCode == EnchantMagCode.Ape))
        {
            dwNew = dwValue + 1;
            if (dwNew > 6)
                return EnchantError.MaxValue;
        }
        else if (dwCode == EnchantMagCode.Rep)
        {
            dwNew = dwValue + 1;
            if (dwNew > 7)
                return EnchantError.MaxValue;
        }
        else
        {
            dwNew = desc.Random();
        }
        dwNew = ClampParamValue(dwNew);
        if (nIndex == -1)
        {
            if (byMagParamNum < target.GetMagParamCapacity(RefData))
                bAdded = target.AddMagParam(RefData, wID, dwNew);
        }
        else
        {
            bAdded = target.SetMagParam(RefData, nIndex, wID, dwNew);
        }
        return 1;
    }

    /// <summary>The MagParamNum check of the bless slots: above 12 is logged and asserted (the slot goes on).</summary>
    protected static void CheckMagParamNum(byte byMagParamNum, string where)
    {
        if (byMagParamNum > 12)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byMagParamNum}) is out of range");
            Diagnostics.AssertFail(where);
        }
    }
}

/// <summary>
/// CEnchant_EnchantAttrStone (Enchant_EnchantAvatarItem.cpp): an attribute stone (3-3-11-2)
/// gives the attribute it names a new variance; then the assimilation may change another
/// attribute or magic parameter.
/// </summary>
public sealed class EnchantAttrStone : StoneEnchant
{
    // The attribute codes of an equipment kind (sub_502C80).
    private static readonly string[] s_armorAttr = ["NATTR_DUR", "NATTR_PDSTR", "NATTR_MDINT", "NATTR_PD", "NATTR_MD", "NATTR_ER"];
    private static readonly string[] s_weaponAttr = ["NATTR_DUR", "NATTR_PASTR", "NATTR_MAINT", "NATTR_HR", "NATTR_PA", "NATTR_MA", "NATTR_CRITICAL"];
    private static readonly string[] s_shieldAttr = ["NATTR_DUR", "NATTR_PDSTR", "NATTR_MDINT", "NATTR_BR", "NATTR_PD", "NATTR_MD"];
    private static readonly string[] s_accessoryAttr = ["NATTR_PAR", "NATTR_MAR"];

    /// <summary>The CEnchant_EnchantAttrStone constructor.</summary>
    public EnchantAttrStone(Game game, PlayerCharacter player) : base(game, player)
    {
    }

    /// <summary>An equipment to entry 0, a 3-3-11-2 stone to entry 1; a taken entry is refused.</summary>
    public override ushort SetItem(uint dwSlot, InventoryItem item)
    {
        int nIndex;
        if (item.IsEquip)
            nIndex = 0;
        else if (RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 2))
            nIndex = 1;
        else
            return EnchantError.WrongItem;
        MakeStuffEntry entry = GetEntries()[nIndex];
        if (entry.Item != null)
            return EnchantError.EntryUsed;
        entry.Slot = dwSlot;
        entry.Item = item;
        entry.Count = 1;
        return 1;
    }

    /// <summary>Slot 1: <see cref="Enchant.ExecuteStoneEnchant"/> with the failure log 0x86.</summary>
    public override ushort Execute(ref uint dwFlags) => ExecuteStoneEnchant(ref dwFlags, EnchantLogOp.AttrStoneFail, false);

    /// <summary>
    /// CEnchant::CheckItems, then the target's degree is the stone's Params[0] and the kind of
    /// Params[3].Desc ("weapon", "armor", "accessory", "shield", "armor,shield"; any other text
    /// fits every equipment) matches the target.
    /// </summary>
    public override ushort CheckItems()
    {
        ushort wResult = base.CheckItems();
        if (wResult != 1)
            return wResult;
        InventoryItem target = GetTarget()!;
        int nDegree = target.GetDegree();
        if (nDegree != GetRefParam(GetStone(), 0))
            return EnchantError.AttrMismatch;
        string strKind = GetStone()!.RefItem?.Params[3].Desc ?? string.Empty;
        if (strKind.Length == 0)
            return 2;
        bool bMatch;
        if (EqualsNoCase(strKind, "weapon"))
            bMatch = target.IsWeapon;
        else if (EqualsNoCase(strKind, "armor"))
            bMatch = target.IsArmor;
        else if (EqualsNoCase(strKind, "accessory"))
            bMatch = target.IsAccessory;
        else if (EqualsNoCase(strKind, "shield"))
            bMatch = target.IsShield;
        else if (EqualsNoCase(strKind, "armor,shield"))
            bMatch = target.IsShield || target.IsArmor;
        else
            bMatch = true;
        return bMatch ? (ushort)1 : EnchantError.AttrMismatch;
    }

    /// <summary>Slot 6: Params[3] of the stone (0 without one).</summary>
    public override int GetSuccessRatio() => GetStone()?.RefItem?.Params[3].Param ?? 0;

    /// <summary>
    /// The attribute of the stone's Params[0].Desc in the attribute list of the target's kind; -1
    /// without the target, the stone or the name.
    /// </summary>
    private int GetStoneAttrIndex()
    {
        InventoryItem? target = GetTarget();
        InventoryItem? stone = GetStone();
        if (target == null || stone == null)
            return -1;
        string strName = stone.RefItem?.Params[0].Desc ?? string.Empty;
        if (strName.Length == 0)
            return -1;
        string[] attrs = target.IsArmor ? s_armorAttr
            : target.IsWeapon ? s_weaponAttr
            : target.IsShield ? s_shieldAttr
            : target.IsAccessory ? s_accessoryAttr
            : [];
        for (int i = 0; i < attrs.Length; ++i)
        {
            if (EqualsNoCase(strName, attrs[i]))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Slot 9: the attribute of the stone gets a new variance (logged 0x85 with the value before
    /// and after); then, when a roll of 0 .. 100 is below the stone's plus, an 'ape' parameter is
    /// used up, or else one other attribute or one magic parameter is assimilated.
    /// </summary>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem? target = GetTarget();
        if (target == null)
            return 2;
        int nValue = RollAttrVariance(target);
        int nAttr = GetStoneAttrIndex();
        if (nAttr < 0 || nValue < 0)
            return 2;
        int nBefore = GetAttrValue((byte)nAttr);
        target.SetVariance(RefData, nAttr, nValue, Enchanting.PostBrutalQuery);
        int nAfter = GetAttrValue((byte)nAttr);
        Log.LogItem(Player, null, EnchantLogOp.AttrStone, (byte)GetEntry(0).Slot, (byte)nAttr, unchecked((uint)nBefore),
                    (long)(uint)nAfter, null, null, 0);
        InventoryItem? stone = GetStone();
        if (stone == null)
            return 2;
        int nRoll = Rand() % 101;
        if (GetOptLevel(stone) <= nRoll)
            return 1;

        // The assimilation: an 'ape' parameter is used up first; otherwise one attribute (not the
        // one just set) or one magic parameter gets a new value.
        int nIndex = target.FindMagParam(RefData, EnchantMagCode.Ape, out _, out uint dwValue, out _, out ushort wID);
        if (nIndex == -1)
        {
            byte byMagParamNum = target.GetMagParamNum();
            int nAttrCount = GetAttrCount(target);
            int nPick = Rand() % (byMagParamNum + nAttrCount);
            if (nPick < nAttrCount)
            {
                if (nAttr != nPick)
                    SetEnchantAttrToAttrAssim(target, (byte)nPick);
            }
            else if (byMagParamNum != 0)
            {
                SetEnchantMagicToAttrAssim(target, (byte)(nPick - nAttrCount));
            }
            return 1;
        }
        if (dwValue <= 1)
            target.RemoveMagParam(RefData, nIndex);
        else
            target.SetMagParam(RefData, nIndex, wID, dwValue - 1);
        return 1;
    }

    // CompareStringA (NORM_IGNORECASE ..) == CSTR_EQUAL / Util_StrCmpNoCase == 0.
    private static bool EqualsNoCase(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// CEnchant_EnchantMagicStone (Enchant_EnchantAvatarItem.cpp): a magic stone (3-3-11-1 /
/// 3-3-11-7) adds or raises the magic option it names; then the assimilation may change another
/// attribute or magic parameter.
/// </summary>
public sealed class EnchantMagicStone : StoneEnchant
{
    /// <summary>The CEnchant_EnchantMagicStone constructor.</summary>
    public EnchantMagicStone(Game game, PlayerCharacter player) : base(game, player)
    {
    }

    /// <inheritdoc cref="StoneEnchant.SetEquipOrMagicStone"/>
    public override ushort SetItem(uint dwSlot, InventoryItem item) => SetEquipOrMagicStone(dwSlot, item);

    /// <summary>Slot 1: <see cref="Enchant.ExecuteStoneEnchant"/> with the failure log 0x83.</summary>
    public override ushort Execute(ref uint dwFlags) => ExecuteStoneEnchant(ref dwFlags, EnchantLogOp.MagicStoneFail, false);

    /// <summary>Slot 6: Params[3] of the stone (0 without one).</summary>
    public override int GetSuccessRatio() => GetStone()?.RefItem?.Params[3].Param ?? 0;

    /// <summary>
    /// Slot 9: the magic option of the stone's Params[0].Desc at the stone's degree (Params[0])
    /// is added or raised (logged 0x82); then, when a roll of 0 .. 100 is below the stone's plus,
    /// an 'ape' parameter is used up, or else one attribute or magic parameter is assimilated.
    /// 1 when the option changed, else 2 (after the assimilation).
    /// </summary>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem? target = GetTarget();
        if (target == null)
            return 2;
        byte byMagParamNum = target.Record.MagParamNum;
        CheckMagParamNum(byMagParamNum, "CEnchant_EnchantMagicStone::BlessItem");
        if (byMagParamNum > target.GetMagParamCapacity(RefData))
            return 2;
        MakeStuffEntry stoneEntry = GetEntry(1);
        string strName = stoneEntry.Item?.RefItem?.Params[0].Desc ?? string.Empty;
        if (strName.Length == 0)
            return 2;
        RefMagicOptGroupByName? group = RefData.MagicOpt.FindMagicOptByCodeName(strName);
        if (group == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CEnchant_EnchantMagicStone::_BlessItem() Can't find Magic [{strName}] option from Ref Table!");
            return 2;
        }
        int nDegree = GetRefParam(stoneEntry.Item, 0);
        if (target.GetDegree() != nDegree)
            return EnchantError.MagicDegree;
        if (!EnchantReinforce.IsApplicableByName(RefData, strName, target.Record.RefObj))
            return EnchantError.MagOptUnavailable;
        RefMagicOptLevel? level = group.FindByMLevel((uint)nDegree);
        if (level?.Desc == null)
            return 2;

        int nIndex = target.FindMagParam(RefData, level.Desc.Code, out _, out uint dwValue, out _, out ushort wFoundID);
        ushort wResult = ApplyMagicLevel(target, byMagParamNum, level, nIndex, wFoundID, dwValue, true,
                                         out bool bResult, out uint dwNew);
        if (wResult != 1)
            return wResult;
        if (bResult)
        {
            Log.LogItem(Player, null, EnchantLogOp.MagicStone, (byte)GetEntry(0).Slot, 0xFF,
                        MagicLogValue(dwNew, dwValue, level.Desc.Code), 0, null, null, 0);
        }

        InventoryItem? stone = stoneEntry.Item;
        if (stone == null)
            return 2;
        int nRoll = Rand() % 101;
        if (GetOptLevel(stone) > nRoll)
        {
            int nApe = target.FindMagParam(RefData, EnchantMagCode.Ape, out _, out uint dwApe, out _, out ushort wApeID);
            if (nApe != -1)
            {
                if (dwApe <= 1)
                    target.RemoveMagParam(RefData, nApe);
                else
                    target.SetMagParam(RefData, nApe, wApeID, dwApe - 1);
                return bResult ? (ushort)1 : (ushort)2;
            }
            int nAttrCount = GetAttrCount(target);
            int nTotal = nAttrCount + target.GetMagParamNum();
            if (nTotal <= 0)
                return bResult ? (ushort)1 : (ushort)2;
            int nPick = Rand() % nTotal;
            if (nPick >= nAttrCount)
                SetEnchantMagicToAttrAssim(target, (byte)(nPick - nAttrCount));
            else
                SetEnchantAttrToAttrAssim(target, (byte)nPick);
        }
        return bResult ? (ushort)1 : (ushort)2;
    }
}

/// <summary>
/// CEnchant_EnchantAvatarItem (Enchant_EnchantAvatarItem.cpp): the make-stuff enchantment of an
/// avatar item (kind 7) by the magic option its text names.
/// </summary>
/// <remarks>
/// Nothing in the make-stuff path sets the text (SetText is never called there), so slot 9
/// answers 2 for every request, as in the original.
/// </remarks>
public sealed class EnchantAvatarItem : StoneEnchant
{
    /// <summary>The CEnchant_EnchantAvatarItem constructor.</summary>
    public EnchantAvatarItem(Game game, PlayerCharacter player) : base(game, player)
    {
    }

    /// <summary>m_strText: the code name of the magic option.</summary>
    public string Text { get; set; } = string.Empty;

    /// <inheritdoc cref="StoneEnchant.SetEquipOrMagicStone"/>
    public override ushort SetItem(uint dwSlot, InventoryItem item) => SetEquipOrMagicStone(dwSlot, item);

    /// <summary>Slot 1: <see cref="Enchant.ExecuteStoneEnchant"/> with the failure log 0x83 (a roll that cannot fail).</summary>
    public override ushort Execute(ref uint dwFlags) => ExecuteStoneEnchant(ref dwFlags, EnchantLogOp.MagicStoneFail, true);

    /// <summary>CEnchant::CheckItems; a missing stone is no error here.</summary>
    public override ushort CheckItems()
    {
        ushort wResult = base.CheckItems();
        if (wResult == 1 || wResult == EnchantError.NoStone)
            return 1;
        return wResult;
    }

    /// <summary>Slot 6: asserted, 100.</summary>
    public override int GetSuccessRatio()
    {
        Diagnostics.AssertFail("CEnchant_EnchantAvatarItem::GetSuccessRatio");
        return 100;
    }

    /// <summary>
    /// Slot 9: the magic option of the text at the item's degree is added or raised (only a
    /// parameter with the ID of the level counts as present); 1 when the item changed, else 2.
    /// </summary>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem target = GetTarget()!;
        if (!target.IsAvatarItem && !target.IsEquip)
            return 2;
        byte byMagParamNum = target.Record.MagParamNum;
        CheckMagParamNum(byMagParamNum, "CEnchant_EnchantAvatarItem::BlessItem");
        if (byMagParamNum > target.GetMagParamCapacity(RefData))
            return 2;
        string strName = Text;
        if (strName.Length == 0)
            return 2;
        RefMagicOptGroupByName? group = RefData.MagicOpt.FindMagicOptByCodeName(strName);
        if (group == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CEnchant_EnchantAvatarItem::_BlessItem() Can't find Magic [{strName}] option from Ref Table!");
            return 2;
        }
        int nDegree = target.GetDegree();
        if (!EnchantReinforce.IsApplicableByName(RefData, strName, target.Record.RefObj))
            return EnchantError.MagOptUnavailable;
        RefMagicOptLevel? level = group.FindByMLevel((uint)nDegree);
        if (level?.Desc == null)
            return 2;
        int nIndex = target.FindMagParamByCode(RefData, out ushort wFoundID, level.Desc.Code, level.ID, out _, out uint dwValue);
        ushort wResult = ApplyMagicLevel(target, byMagParamNum, level, nIndex, wFoundID, dwValue, false, out bool bResult, out _);
        if (wResult != 1)
            return wResult;
        return bResult ? (ushort)1 : (ushort)2;
    }
}
