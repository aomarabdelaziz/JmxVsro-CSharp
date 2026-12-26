using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// CEnchant (vftable 0xAF6854, Enchant.cpp): the enchant operations of a player. The items of an
/// operation are the make-stuff entries of the player (<see cref="PlayerCharacter.MakeStuff"/>):
/// entry 0 the target, entry 1 the stone, 2 .. 4 the other materials. The request handler and the
/// tick step each create one, run it and drop it.
/// </summary>
/// <remarks>
/// The five entries the object itself carries (+08, {0xFF, 0, 0}) are used only by the socket
/// maker and eraser (<see cref="OwnEntries"/>).
/// </remarks>
public abstract class Enchant
{
    /// <summary>The inlined constructor of the derived constructors: the own entries {0xFF, 0, 0}, the player.</summary>
    protected Enchant(Game game, PlayerCharacter player)
    {
        Game = game;
        Player = player;
        for (int i = 0; i < OwnEntries.Length; ++i)
            OwnEntries[i] = new MakeStuffEntry();
    }

    /// <summary>The game of the player.</summary>
    protected Game Game { get; }
    /// <summary>+04 m_pPC.</summary>
    public PlayerCharacter Player { get; }
    /// <summary>+08 m_aEntry[5]: the entries of the object (the socket maker / eraser).</summary>
    public MakeStuffEntry[] OwnEntries { get; } = new MakeStuffEntry[MakeStuffState.EntryCount];

    /// <summary>The services of the game.</summary>
    protected GameServices Services => Game.Services;
    /// <summary>g_pGameReferenceData.</summary>
    protected ReferenceData RefData => Game.Services.RefData;
    /// <summary>The rolls, parameters and job posts of the enchantments.</summary>
    protected EnchantServices Enchanting => Game.Services.Enchant;
    /// <summary>CLogBuilder.</summary>
    protected LogBuilder Log => Game.Services.Log;

    /// <summary>rand() (0 .. 0x7FFF), see <see cref="EnchantServices.Rand"/>.</summary>
    protected int Rand() => Enchanting.Rand();

    /// <summary>Slot 0: the item goes into its entry; 1 or the error.</summary>
    public abstract ushort SetItem(uint dwSlot, InventoryItem item);
    /// <summary>Slot 1: the operation; the flags 1 on success (the factory also reads 0x10 / 0x40).</summary>
    public abstract ushort Execute(ref uint dwFlags);
    /// <summary>Slot 5.</summary>
    public abstract ushort Slot05();
    /// <summary>Slot 6: the success ratio of the stone.</summary>
    public abstract int GetSuccessRatio();
    /// <summary>Slot 7 (_SumSuccessRatio): the ratio of the roll.</summary>
    public abstract int SumSuccessRatio();
    /// <summary>Slot 9 (_BlessItem): the change of the target.</summary>
    public abstract ushort BlessItem(ref uint dwFlags);

    /// <summary>sub_502900: the make-stuff entries of the player.</summary>
    public MakeStuffEntry[] GetEntries() => Player.MakeStuff.Entries;
    /// <summary>The make-stuff entry <paramref name="nIndex"/> of the player.</summary>
    protected MakeStuffEntry GetEntry(int nIndex) => Player.MakeStuff.Entries[nIndex];
    /// <summary>The item of entry 0.</summary>
    protected InventoryItem? GetTarget() => GetEntry(0).Item;
    /// <summary>The item of entry 1.</summary>
    protected InventoryItem? GetStone() => GetEntry(1).Item;

    /// <summary>
    /// sub_502910: 2 for no item; a rent item must have rent state 1 (else
    /// <see cref="EnchantError.WrongItem"/>); then slot 0.
    /// </summary>
    public ushort InsertItem(uint dwSlot, InventoryItem? item)
    {
        if (item == null)
            return 2;
        if (item.Record.GetRentType() != 0 && item.GetRentState(Game.LocalNow()) != 1)
            return EnchantError.WrongItem;
        return SetItem(dwSlot, item);
    }

    /// <summary>
    /// CEnchant::vf02 (0x501C00): the items of the entries are deleted from the inventory
    /// (DelItem_EXT kind 6 for an item 3-2-3-1, 0 for any other), the target (entry 0) only with
    /// <paramref name="bWithTarget"/>.
    /// </summary>
    public virtual void ConsumeItems(bool bWithTarget) => ConsumeEntries(GetEntries(), bWithTarget);

    /// <summary>The body of CEnchant::vf02 / sub_504810 on a set of entries.</summary>
    protected void ConsumeEntries(MakeStuffEntry[] entries, bool bWithTarget)
    {
        for (int i = 0; i < entries.Length; ++i)
        {
            MakeStuffEntry entry = entries[i];
            InventoryItem? item = entry.Item;
            if (item == null || (i == 0 && !bWithTarget))
                continue;
            int nKind = item.IsLinkedStorageItem ? InventoryOps.KindLinked : InventoryOps.KindInventory;
            InventoryOps.DelItemExt(Game, Player, nKind, (byte)entry.Slot, (int)entry.Count, out _, 4, 0);
        }
    }

    /// <summary>CEnchant::vf03 (0x501D10): the plus (OptLevel) of the item, 0 for null.</summary>
    public virtual byte GetOptLevel(InventoryItem? item) => item?.Record.OptLevel ?? 0;

    /// <summary>CEnchant::vf04 (0x501CD0): the target and the stone are there and the target is an equipment.</summary>
    public virtual ushort CheckItems()
    {
        if (GetTarget() == null)
            return EnchantError.NoTarget;
        if (GetStone() == null)
            return EnchantError.NoStone;
        return GetTarget()!.IsEquip ? (ushort)1 : EnchantError.NotEquip;
    }

    /// <summary>
    /// CEnchant::vf08 (0x501D30): the attribute count of an equipment (weapon 7, armor / shield 6,
    /// accessory 2); 0 for no equipment, asserted 0 for an equipment of no known kind.
    /// </summary>
    public virtual byte GetAttrCount(InventoryItem? item)
    {
        if (item == null || !item.IsEquip)
            return 0;
        if (item.IsWeapon)
            return 7;
        if (item.IsArmor || item.IsShield)
            return 6;
        if (item.IsAccessory)
            return 2;
        Diagnostics.AssertFail("CEnchant::GetAttrCount");
        return 0;
    }

    /// <summary>CEnchant::vf10 (0x501DC0): a new variance for the attribute <paramref name="byAttr"/>; logged (0x87).</summary>
    public virtual ushort SetEnchantAttrToAttrAssim(InventoryItem? item, byte byAttr)
    {
        if (item == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CEnchant::SetEnchantAttrToAttrAssim() pItem is NULL [bOptSlot : {byAttr}]!");
            return 2;
        }
        int nValue = RollAttrVariance(item);
        if (nValue < 0)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CEnchant::SetEnchantAttrToAttrAssim() bOptSlot[{byAttr}] and iValue[{nValue}] is minus!");
            return 2;
        }
        int nBefore = GetAttrValue(byAttr);
        item.SetVariance(RefData, byAttr, nValue, Enchanting.PostBrutalQuery);
        int nAfter = GetAttrValue(byAttr);
        Log.LogItem(Player, null, EnchantLogOp.AttrAssim, (byte)GetEntry(0).Slot, byAttr, unchecked((uint)nBefore),
                    (long)(uint)nAfter, null, null, 0);
        return 1;
    }

    /// <summary>CEnchant::vf11 (0x502040): a new value for the magic parameter <paramref name="byOptSlot"/>; logged (0x84).</summary>
    public virtual ushort SetEnchantMagicToAttrAssim(InventoryItem? item, byte byOptSlot)
    {
        if (item == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CEnchant::SetEnchantMagicToAttrAssim() pItem is NULL [bOptSlot : {byOptSlot}]!");
            return 2;
        }
        byte byMagOptCount = item.Record.MagParamNum;
        if (byMagOptCount > 12)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byMagOptCount}) is out of range");
            Diagnostics.AssertFail("CEnchant::SetEnchantMagicToAttrAssim");
            return 2;
        }
        // Assimilation replaces an existing slot and needs no spare capacity.
        if (byMagOptCount > item.GetMagParamCapacity(RefData))
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CEnchant::SetEnchantMagicToAttrAssim() MagOptCount exceeds capacity! [bOptSlot : {byOptSlot}] [bMagOptCount : {byMagOptCount}]!");
            return 2;
        }
        if (byOptSlot + 1 > byMagOptCount)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CEnchant::SetEnchantMagicToAttrAssim() bOptSlot is Max! [bOptSlot : {byOptSlot}] [bMagOptCount : {byMagOptCount}]!");
            return 2;
        }
        RefMagicOptFunc? desc = item.GetMagParamAt(RefData, byOptSlot, out ushort wID, out _, out uint dwValue);
        if (desc == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CEnchant::SetEnchantMagicToAttrAssim() bOptSlot is not MagOpt! [bOptSlot : {byOptSlot}]!");
            return 2;
        }
        uint dwCode = desc.Code;
        if (dwCode is EnchantMagCode.Atha or EnchantMagCode.Luck or EnchantMagCode.Soli or EnchantMagCode.Astr
            or EnchantMagCode.Dura or EnchantMagCode.Rep)
            return 1;
        uint dwNew = ClampParamValue(desc.Random());
        bool bResult = item.SetMagParam(RefData, byOptSlot, wID, dwNew);
        if (bResult)
        {
            Log.LogItem(Player, null, EnchantLogOp.MagicAssim, (byte)GetEntry(0).Slot, 0xFF, MagicLogValue(dwNew, dwValue, desc.Code),
                        0, null, null, 0);
            return 1;
        }
        Diagnostics.Log(LogFlags.FatalToFile, $"CEnchant::SetEnchantMagicToAttrAssim() Why fail Update MagicOptValue! [bOptSlot : {byOptSlot}]!");
        return 2;
    }

    /// <summary>
    /// CEnchant::vf12 (0x502350): the value of the attribute <paramref name="byAttr"/> of the
    /// target by its equipment kind (two WORDs for a weapon's ranges), 0 without a target; an
    /// attribute out of the kind's range asserts (0).
    /// </summary>
    public virtual int GetAttrValue(byte byAttr)
    {
        InventoryItem? item = GetTarget();
        if (item == null)
            return 0;
        EquipStats s = item.Stats ?? new EquipStats();
        if (item.IsArmor)
        {
            switch (byAttr)
            {
                case 0: return s.MaxDurability;
                case 1: return (int)(s.PDStr * 100.0);
                case 2: return (int)(s.MDInt * 100.0);
                case 3: return (int)s.PD;
                case 4: return (int)s.MD;
                case 5: return (int)s.ER;
            }
            Diagnostics.AssertFail("CEnchant::GetAttrValue: armor");
            return 0;
        }
        if (item.IsWeapon)
        {
            switch (byAttr)
            {
                case 0: return s.MaxDurability;
                case 1: return PackRange((int)(100.0 * s.PAStrMin), (int)(s.PAStrMax * 100.0));
                case 2: return PackRange((int)(100.0 * s.MAIntMin), (int)(s.MAIntMax * 100.0));
                case 3: return (int)s.HR;
                case 4: return PackRange((int)s.PAttackMin, (int)s.PAttackMax);
                case 5: return PackRange((int)s.MAttackMin, (int)s.MAttackMax);
                case 6: return (int)s.CHR;
            }
            Diagnostics.AssertFail("CEnchant::GetAttrValue: weapon");
            return 0;
        }
        if (!item.IsShield)
        {
            if (!item.IsAccessory)
                return 0;
            if (byAttr == 0)
                return (int)s.PAR;
            if (byAttr == 1)
                return (int)s.MAR;
            Diagnostics.AssertFail("CEnchant::GetAttrValue: accessory");
            return 0;
        }
        switch (byAttr)
        {
            case 0: return s.MaxDurability;
            case 1: return (int)(s.PDStr * 100.0);
            case 2: return (int)(s.MDInt * 100.0);
            case 3: return (int)s.BR;
            case 4: return (int)s.PD;
            case 5: return (int)s.MD;
        }
        Diagnostics.AssertFail("CEnchant::GetAttrValue: shield");
        return 0;
    }

    /// <summary>
    /// The body of slot 1 of the three stone / avatar classes (0x5032A0, 0x503680, 0x503FC0): the
    /// roll against SumSuccessRatio (5 .. 100), then BlessItem, the stats and the UPDATE of the
    /// target; a failed roll logs <paramref name="byFailOp"/> and consumes the materials (0x5423).
    /// </summary>
    protected ushort ExecuteStoneEnchant(ref uint dwFlags, byte byFailOp, bool bAvatar)
    {
        dwFlags = 0;
        ushort wResult = CheckItems();
        if (wResult != 1)
            return wResult;
        int nRatio = SumSuccessRatio();
        if (nRatio < 5)
            nRatio = 5;
        else if (nRatio >= 100)
            nRatio = 100;
        if (Rand() % 100 <= nRatio)
        {
            wResult = BlessItem(ref dwFlags);
            if (wResult != 1)
                return wResult;
            InventoryItem target = GetTarget()!;
            target.UpdateStats(RefData, 0);
            target.Record.BuildUpdate(out string sql, -1);
            if (sql.Length != 0)
                Enchanting.PostBrutalQuery(sql);
            dwFlags = 1;
            return 1;
        }
        if (bAvatar)
        {
            // The roll cannot fail for an avatar item (slot 6 is 100). The original passes the
            // text as the format string; the port logs the text as written.
            Diagnostics.Log(LogFlags.FatalToFile,
                "Avatar Item is 100% rate success. Because _SumSuccessRatio() funcion was return 100L");
            Diagnostics.AssertFail("CEnchant::ExecuteStoneEnchant: avatar");
        }
        InventoryItem? stone = GetStone();
        if (stone == null)
            return 2;
        Log.LogItem(Player, null, byFailOp, (byte)GetEntry(0).Slot, 0xFF, (uint)stone.Record.RefItemID, 0, null, null, 0);
        ConsumeItems(false);
        return EnchantError.Failed;
    }

    /// <summary>
    /// sub_501EA0: a new variance (0 .. 31) for an attribute of the equipment. The lowest of four
    /// rolls (five for a 3-1 item of Rarity 2) picks the tier, starting from the magic parameter
    /// capacity of the item; -1 (asserted) when the code name has no reference object, 0 for null.
    /// </summary>
    protected int RollAttrVariance(InventoryItem? item)
    {
        if (item == null)
            return 0;
        int nTier = item.GetMagParamCapacity(RefData);
        RefObjCommon? obj = RefData.FindRefObjByCodeName(item.Record.RefObj?.CodeName128 ?? string.Empty);
        if (obj == null)
        {
            Diagnostics.AssertFail("RollAttrVariance: no reference object");
            return -1;
        }
        int[] anTier = [0, 23, 43, 63, 83, 100];
        int nRolls = RefTypeID.Is(obj.TypeID, 0, 3, 1) && obj.Rarity == 2 ? 5 : 4;
        for (int i = nRolls; i > 0; --i)
        {
            int nRoll = Rand() % 6;
            if (nTier > nRoll)
                nTier = nRoll;
        }
        return 31 * anTier[nTier] / 100;
    }

    /// <summary>A new parameter value cut to 1 .. ENCHANT_MAX_PARAM_VALUE (1700).</summary>
    protected static uint ClampParamValue(uint dwNew)
    {
        if (dwNew < 1)
            return 1;
        if (dwNew >= EnchantMaxParamValue)
            return EnchantMaxParamValue;
        return dwNew;
    }

    /// <summary>ENCHANT_MAX_PARAM_VALUE: the value of a parameter can be raised to at most 1700.</summary>
    protected const uint EnchantMaxParamValue = 1700;

    /// <summary>The value of the 0x82 / 0x84 logs: MAKEWORD (new, old) | the index of the code in <see cref="MagParamCodeList"/> &lt;&lt; 16.</summary>
    protected static uint MagicLogValue(uint dwNew, uint dwOld, uint dwCode) =>
        (uint)(((byte)dwOld << 8) | (byte)dwNew) | ((uint)MagParamCodeList.IndexOf(dwCode) << 16);

    private static int PackRange(int nMin, int nMax) => (ushort)nMin | ((ushort)nMax << 16);

    /// <summary>The ref item's Params[<paramref name="nIndex"/>].Param, 0 without a reference item.</summary>
    protected static int GetRefParam(InventoryItem? item, int nIndex) => item?.RefItem?.Params[nIndex].Param ?? 0;
}
