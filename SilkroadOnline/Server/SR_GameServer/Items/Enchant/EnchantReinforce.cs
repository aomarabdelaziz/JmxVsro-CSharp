using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// CEnchant_Reinforce (vftable 0xAF6A10, Enchant_Reinforce.cpp): the plus reinforcement with an
/// elixir. Entry 0 the equipment, entry 1 the elixir, entry 3 the probability item.
/// </summary>
/// <remarks>
/// The result flags of slot 1: 1 success, 2 the maximum durability drops, 8 the plus goes back,
/// 0x10 the item is destroyed (the target is consumed and not updated).
/// Deviation: the original also takes the elixir inside a storage item 3-2-3-1 (the magic cube)
/// and consumes it from there (DelItem_EXT kind 6, storage operation 0x29). That storage
/// operation is not ported yet, so <see cref="SetItem"/> refuses such an item with
/// <see cref="ReinforceError.WrongItem"/> (noted once) instead of reinforcing without consuming
/// the elixir.
/// </remarks>
public sealed class EnchantReinforce : Enchant
{
    private static int s_cubeNoticeShown;

    /// <summary>sub_505B80.</summary>
    public EnchantReinforce(Game game, PlayerCharacter player) : base(game, player)
    {
    }

    /// <summary>
    /// CEnchant_Reinforce::vf00 (0x505BD0): equipment (plus below 250) to entry 0, an elixir to
    /// entry 1, a probability item to entry 3; a taken entry is refused.
    /// </summary>
    public override ushort SetItem(uint dwSlot, InventoryItem item)
    {
        int nIndex;
        if (item.IsEquip)
        {
            if (item.Record.OptLevel >= 250)
                return ReinforceError.MaxPlus;
            nIndex = 0;
        }
        else if (item.IsReinforceRecipe)
        {
            nIndex = 1;
        }
        else if (!item.IsReinforceProbUP)
        {
            if (!item.IsLinkedStorageItem)
                return ReinforceError.WrongItem;
            if (Interlocked.Exchange(ref s_cubeNoticeShown, 1) == 0)
                Diagnostics.Log(LogFlags.Notify, "Not ported yet: the reinforcement with the elixir of a storage item 3-2-3-1 (DelItem_EXT kind 6)");
            return ReinforceError.WrongItem;
        }
        else
        {
            nIndex = 3;
        }
        MakeStuffEntry entry = GetEntries()[nIndex];
        if (entry.Item != null)
            return ReinforceError.EntryUsed;
        entry.Slot = dwSlot;
        entry.Item = item;
        entry.Count = 1;
        return 1;
    }

    /// <summary>
    /// CEnchant_Reinforce::vf01 (0x506090): slots 4 and 5, the roll (10 .. 100) against slot 7;
    /// slot 9 (logged 0x5A with the total plus before and after) or the failure (logged 0x5B
    /// with the flags); the target is updated unless it is destroyed.
    /// </summary>
    public override ushort Execute(ref uint dwFlags)
    {
        dwFlags = 0;
        ushort wResult = CheckItems();
        if (wResult != 1)
            return wResult;
        wResult = Slot05();
        if (wResult != 1)
            return wResult;
        int nRatio = SumSuccessRatio();
        if (nRatio < 10)
            nRatio = 10;
        else if (nRatio >= 100)
            nRatio = 100;
        if (Rand() % 100 >= nRatio)
        {
            OnFail(ref dwFlags);
            Log.LogItem(Player, null, EnchantLogOp.ReinforceFail, (byte)GetEntry(0).Slot, 0xFF, dwFlags, 0, null, null, 0);
        }
        else
        {
            MakeStuffEntry entry = GetEntry(0);
            ushort wBefore = entry.Item!.GetOptLevel(RefData, true, 0);
            BlessItem(ref dwFlags);
            uint dwLog = wBefore | ((uint)entry.Item!.GetOptLevel(RefData, true, 0) << 16);
            Log.LogItem(Player, null, EnchantLogOp.ReinforceSuccess, (byte)entry.Slot, 0xFF, dwLog, 0, null, null, 0);
        }
        if ((dwFlags & 0x10) == 0)
        {
            InventoryItem target = GetTarget()!;
            if (dwFlags != 0)
                target.UpdateStats(RefData, 0);
            PostItemUpdate(target);
        }
        return 1;
    }

    /// <summary>
    /// CEnchant_Reinforce::vf04 (0x505CB0): CEnchant::CheckItems, then TypeID3 of the target in
    /// the kinds of the elixir (one per high byte of Params[0] / Params[4]).
    /// </summary>
    public override ushort CheckItems()
    {
        ushort wResult = base.CheckItems();
        if (wResult != 1)
            return wResult;
        ushort wTargetTID = GetTarget()!.TypeID;
        InventoryItem elixir = GetStone()!;
        RefObjItem? reference;
        if (elixir.IsLinkedStorageItem)
        {
            // The elixir inside the storage item (refused by SetItem, see the remarks).
            InventoryItem? inner = (elixir as StorageItem)?.Storage?[0];
            if (inner == null)
            {
                Diagnostics.AssertFail("CEnchant_Reinforce::CheckItems: empty storage item");
                return 2;
            }
            reference = inner.RefItem;
        }
        else
        {
            reference = elixir.RefItem;
        }
        uint dwKinds = (uint)(reference?.Params[0].Param ?? 0);
        uint dwKinds2 = (uint)(reference?.Params[4].Param ?? 0);
        int wTID3 = (wTargetTID >> 7) & 0xF;
        for (int nShift = 24; wTID3 != (byte)(dwKinds >> nShift) && wTID3 != (byte)(dwKinds2 >> nShift);)
        {
            nShift -= 8;
            if (nShift < 0)
                return ReinforceError.Kind;
        }
        return 1;
    }

    /// <summary>
    /// CEnchant_Reinforce::vf05 (0x505DB0): the probability item has the target's degree; with an
    /// entry 4 item the target needs an 'atha' parameter.
    /// </summary>
    public override ushort Slot05()
    {
        InventoryItem? target = GetEntry(0).Item;
        if (target == null)
            return EnchantError.NoTarget;
        int nDegree = target.GetDegree();
        InventoryItem? prob = GetEntry(3).Item;
        if (prob != null && nDegree != GetRefParam(prob, 0))
            return ReinforceError.Degree;
        if (GetEntry(4).Item == null)
            return 1;
        if (target.FindMagParam(RefData, EnchantMagCode.Atha, out _, out _, out _, out _) == -1)
            return ReinforceError.NoAtha;
        return 1;
    }

    /// <summary>
    /// CEnchant_Reinforce::vf06 (0x506020): the ratio of the elixir and the probability item at
    /// the target's plus; +5 when a 'luck' parameter is used up.
    /// </summary>
    public override int GetSuccessRatio()
    {
        int nOptLevel = GetTarget()!.Record.OptLevel;
        int nRatio = GetItemRatio(GetStone()!, nOptLevel);
        InventoryItem? prob = GetEntry(3).Item;
        if (prob != null)
        {
            if (nRatio >= 100)
                return nRatio;
            nRatio += GetItemRatio(prob, nOptLevel);
        }
        if (nRatio < 100 && ConsumeMagParam(EnchantMagCode.Luck, out _))
            nRatio += 5;
        return nRatio;
    }

    /// <summary>CEnchant_Reinforce::vf07 (0x506DF0): slot 6 plus the player's parameter 173.</summary>
    public override int SumSuccessRatio() => GetSuccessRatio() + Enchanting.GetParam(Player, 173);

    /// <summary>CEnchant_Reinforce::vf09 (0x506B20): the plus + 1; the flags 1; returns 0.</summary>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem? target = GetTarget();
        if (target == null)
        {
            Diagnostics.AssertFail("CEnchant_Reinforce::BlessItem: no target");
            return 0;
        }
        SetOptLevel((byte)(target.Record.OptLevel + 1));
        dwFlags = 1;
        return 0;
    }

    /// <summary>
    /// sub_505E50: one point of the magic parameter <paramref name="dwCode"/> of the target is
    /// used up (removed at 1); <paramref name="dwOut"/> the +14 of its descriptor. False without one.
    /// </summary>
    private bool ConsumeMagParam(uint dwCode, out uint dwOut)
    {
        dwOut = 0;
        InventoryItem target = GetEntry(0).Item!;
        int nIndex = target.FindMagParam(RefData, dwCode, out _, out uint dwValue, out RefMagicOptFunc? desc, out ushort wID);
        if (nIndex == -1)
            return false;
        if (dwValue <= 1)
            target.RemoveMagParam(RefData, nIndex);
        else
            target.SetMagParam(RefData, nIndex, wID, dwValue - 1);
        dwOut = desc!.Dword14;
        return true;
    }

    /// <summary>
    /// sub_505F00: the ratio byte of an elixir / probability item (or the elixir in a storage item)
    /// for the plus: Params[1 .. 3] hold four ratios each (plus 0 .. 3, 4 .. 7, 8 .. 11 and above),
    /// the first in the high byte. 0 for any other item.
    /// </summary>
    private static int GetItemRatio(InventoryItem item, int nOptLevel)
    {
        if (!item.IsReinforceRecipe && !item.IsReinforceProbUP && !item.IsLinkedStorageItem)
            return 0;
        if (item.IsLinkedStorageItem)
        {
            InventoryItem? inner = (item as StorageItem)?.Storage?[0];
            if (inner == null)
            {
                Diagnostics.AssertFail("CEnchant_Reinforce::GetItemRatio: empty storage item");
                return 0;
            }
            item = inner;
        }
        int nParam = nOptLevel / 4 + 1;
        if (nParam < 1)
            nParam = 1;
        else if (nParam >= 3)
            nParam = 3;
        int nByte = nOptLevel >= 12 ? 3 : nOptLevel % 4;
        int byShift = 3 - nByte;
        RefObjItem? reference = item.RefItem;
        if (reference == null)
            return 0;
        return (byte)((uint)reference.Params[nParam].Param >> (8 * byShift));
    }

    /// <summary>sub_506AE0: the plus of the target (at most 250, group 3).</summary>
    private void SetOptLevel(byte byOptLevel)
    {
        if (byOptLevel >= 250)
            byOptLevel = 250;
        GetTarget()!.Record.OptLevel = byOptLevel;
    }

    /// <summary>
    /// sub_506B60: the 'dura' parameter of MATTR_DEC_MAXDUR (level 3) on the target grows by a
    /// roll of the level (1 .. 99), when the option applies to the item.
    /// </summary>
    private void DecreaseMaxDurability()
    {
        InventoryItem? target = GetEntry(0).Item;
        if (target == null)
        {
            Diagnostics.AssertFail("CEnchant_Reinforce::DecreaseMaxDurability: no target");
            return;
        }
        const string strName = "MATTR_DEC_MAXDUR";
        RefMagicOptLevel? level = FindMagicOptLevel3(strName);
        RefObjCommon? obj = target.Record.RefObj;
        if (!IsApplicableByName(strName, obj))
            return;
        // The original dereferences the missing level (FindMagicOptLevel3 asserted and logged);
        // the port leaves the item as it is.
        if (level?.Desc == null)
            return;
        int nIndex = target.FindMagParam(RefData, EnchantMagCode.Dura, out _, out uint dwValue, out _, out ushort wID);
        if (nIndex == -1)
            wID = level.ID;
        uint dwNew = dwValue + level.Desc.Random();
        if (dwNew < 1)
            dwNew = 1;
        else if (dwNew >= 99)
            dwNew = 99;
        if (nIndex == -1)
            target.AddMagParam(RefData, wID, dwNew);
        else
            target.SetMagParam(RefData, nIndex, wID, dwNew);
    }

    /// <summary>sub_506CE0: the failure: the flags (8, then 2 or 0x10 from plus 5), the guards 'atha', 'soli' and 'astr'.</summary>
    private void OnFail(ref uint dwFlags)
    {
        int nOptLevel = GetTarget()!.Record.OptLevel;
        dwFlags = 8;
        if (nOptLevel >= 5)
        {
            if (Rand() % 100 >= 50)
                dwFlags |= 2;
            else if (!GetTarget()!.IsCashItem)
                dwFlags |= 0x10;
        }
        if ((dwFlags & 0x10) != 0 && ConsumeMagParam(EnchantMagCode.Atha, out _))
            dwFlags &= ~0x10u;
        if ((dwFlags & 2) != 0 && ConsumeMagParam(EnchantMagCode.Soli, out _))
            dwFlags &= ~2u;
        if ((dwFlags & 0x10) != 0)
            return;
        if ((dwFlags & 2) != 0)
            DecreaseMaxDurability();
        if ((dwFlags & 8) == 0)
            return;
        if (nOptLevel >= 4)
        {
            if (ConsumeMagParam(EnchantMagCode.Astr, out _))
            {
                SetOptLevel(4);
                return;
            }
        }
        else if (nOptLevel == 0)
        {
            dwFlags &= ~8u;
            return;
        }
        SetOptLevel(0);
    }

    /// <summary>PostItemUpdate: the target record back to the database (sub_9742D0 + AQ_BrutalQuery).</summary>
    private void PostItemUpdate(InventoryItem item)
    {
        item.Record.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
            Enchanting.PostBrutalQuery(sql);
    }

    /// <summary>
    /// CGItem::FindMagicOptLevel3 (GItem.cpp:978): level 3 of the named group; a missing group or
    /// level asserts and logs (null).
    /// </summary>
    private RefMagicOptLevel? FindMagicOptLevel3(string strName)
    {
        RefMagicOptGroupByName? group = RefData.MagicOpt.FindMagicOptByCodeName(strName);
        if (group == null)
        {
            Diagnostics.AssertFail("CGItem::FindMagicOptLevel3: no group");
            Diagnostics.Log(LogFlags.FatalToFile, $"Can't find Magic [{strName}] option from Ref Table!");
            return null;
        }
        RefMagicOptLevel? level = group.FindByMLevel(3);
        if (level == null)
        {
            Diagnostics.AssertFail("CGItem::FindMagicOptLevel3: no level");
            Diagnostics.Log(LogFlags.FatalToFile, $"Can't find [{strName}] Level [{3}]  Item Magic Option!");
            return null;
        }
        return level;
    }

    /// <summary>
    /// RefMagicOptTables::IsApplicableByName (sub_727EF0, RefItemDrop.cpp:1415): level 1 of the
    /// named group applies to the object.
    /// </summary>
    internal static bool IsApplicableByName(ReferenceData refData, string strName, RefObjCommon? obj)
    {
        RefMagicOptGroupByName? group = refData.MagicOpt.FindMagicOptByCodeName(strName);
        if (group == null)
            return false;
        RefMagicOptLevel? level = group.FindByMLevel(1);
        if (level == null || obj == null)
            return false;
        return level.CountApplicableParams(obj);
    }

    private bool IsApplicableByName(string strName, RefObjCommon? obj) => IsApplicableByName(RefData, strName, obj);
}

/// <summary>
/// CEnchant_UpperReinforce (vftable 0xAF6A4C, Enchant_Reinforce.cpp): the upper reinforcement, a
/// binding option of type 2 from the stone. Entry 0 the equipment, entry 1 the stone (3-3-10-4).
/// </summary>
/// <remarks>The result flag 0x40: the database job of the option failed (answer 0x5428).</remarks>
public sealed class EnchantUpperReinforce : Enchant
{
    /// <summary>The binding option type of the upper reinforcement (the plus).</summary>
    private const byte PlusOptionType = 2;

    /// <summary>sub_506280.</summary>
    public EnchantUpperReinforce(Game game, PlayerCharacter player) : base(game, player)
    {
    }

    /// <summary>+44 m_pOption: created by slot 9.</summary>
    public InstanceBindingOptionWithItem? Option { get; private set; }

    /// <summary>
    /// CEnchant_UpperReinforce::vf00 (0x5062F0): equipment (plus below 250) to entry 0, an item of
    /// slot 268 to entry 1 (no test of a used entry).
    /// </summary>
    public override ushort SetItem(uint dwSlot, InventoryItem item)
    {
        int nIndex;
        if (item.IsEquip)
        {
            if (item.Record.OptLevel >= 250)
                return ReinforceError.MaxPlus;
            nIndex = 0;
        }
        else if (item.IsReinforceType4)
        {
            nIndex = 1;
        }
        else
        {
            return ReinforceError.WrongItem;
        }
        MakeStuffEntry entry = GetEntry(nIndex);
        entry.Slot = dwSlot;
        entry.Item = item;
        entry.Count = 1;
        return 1;
    }

    /// <summary>
    /// CEnchant_UpperReinforce::vf01 (0x5065E0): slots 4, 5, 9 and 14; logged (0xA0, the total
    /// plus before | after &lt;&lt; 16 in the "item" argument, from the stone's slot to the target's).
    /// </summary>
    public override ushort Execute(ref uint dwFlags)
    {
        dwFlags = 0;
        ushort wResult = CheckItems();
        if (wResult != 1)
            return wResult;
        wResult = Slot05();
        if (wResult != 1)
            return wResult;
        MakeStuffEntry entry = GetEntry(0);
        ushort wBefore = entry.Item!.GetOptLevel(RefData, true, 0);
        wResult = BlessItem(ref dwFlags);
        if (wResult != 1)
            return wResult;
        uint dwLog = wBefore | ((uint)entry.Item!.GetOptLevel(RefData, true, 0) << 16);
        PostBindOption(ref dwFlags);
        Log.LogItem(Player, null, EnchantLogOp.UpperReinforce, (byte)GetEntry(1).Slot, (byte)GetEntry(0).Slot, 0, 0,
                    dwLog, null, 0);
        return 1;
    }

    /// <summary>0x506380: 1.</summary>
    public override ushort CheckItems() => 1;

    /// <summary>
    /// CEnchant_UpperReinforce::vf05 (0x506390): no type 2 option yet, the stone fits the target's
    /// kind (RefObjItem::CheckGradeKind), its Rarity is the grade kind and its ItemClass not below
    /// the grade.
    /// </summary>
    public override ushort Slot05()
    {
        InventoryItem? target = GetTarget();
        RefObjItem? targetRef = target?.RefItem;
        RefObjItem? stoneRef = GetStone()?.RefItem;
        if (targetRef == null || stoneRef == null)
            return 2;
        var list = target!.Record.FindBindingOptions(PlusOptionType);
        if (list != null && list.Count != 0)
            return ReinforceError.HasOption;
        GetGradeInfo(targetRef, out byte byGrade, out byte byKind, out ushort wTypeID);
        ushort wResult = CheckGradeKind(stoneRef, wTypeID);
        if (wResult != 1)
            return wResult;
        if (byKind != stoneRef.Rarity)
            return ReinforceError.Kind;
        return stoneRef.ItemClass < byGrade ? ReinforceError.Grade : (ushort)1;
    }

    /// <summary>0x559C70: 0.</summary>
    public override int GetSuccessRatio() => 0;

    /// <summary>0x559C70: 0.</summary>
    public override int SumSuccessRatio() => 0;

    /// <summary>
    /// CEnchant_UpperReinforce::vf09 (0x506430): a new binding option of type 2 for the target:
    /// the stone's reference ID and its Params[7] as the value.
    /// </summary>
    /// <remarks>
    /// The original asserts and answers 2 without the instance table of the binding options (slot
    /// 51); the port checks the same slot of the shard queries. CInstanceItem::AddBindingOption
    /// always succeeds, so the release of the record is never reached.
    /// </remarks>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem stone = GetStone()!;
        InventoryItem target = GetTarget()!;
        if (!Services.Queries.HasTable(ShardTableSlot.BindingOptionWithItem))
        {
            Diagnostics.AssertFail("CEnchant_UpperReinforce::BlessItem: no binding option table");
            return 2;
        }
        Option ??= new InstanceBindingOptionWithItem();
        Option.InitData();
        Option.nItemDBID = target.ID64;
        Option.nOptID = stone.Record.RefItemID;
        Option.bOptType = PlusOptionType;
        Option.nOptValue = GetRefParam(stone, 7);
        target.Record.AddBindingOption(PlusOptionType, Option);
        dwFlags = 1;
        return 1;
    }

    /// <summary>
    /// CEnchant_UpperReinforce::vf14 (0x5066D0): nothing for a destroyed item; the stats, then the
    /// database job of the option (kind 0); a job that is not made or posted sets the flags 0x40.
    /// </summary>
    private void PostBindOption(ref uint dwFlags)
    {
        if ((dwFlags & 0x10) != 0)
            return;
        if (dwFlags != 0)
            GetTarget()!.UpdateStats(RefData, 0);
        BindOptionJob job = Enchanting.CreateBindOptionJob(Player, BindOptionJob.KindAdd, Option!);
        if (!Enchanting.PostBindOption(job))
            dwFlags = 0x40;
    }

    /// <summary>
    /// RefObjItem::GetGradeInfo (sub_6BF190, RefInstanceGenerator.cpp:38): the grade (ItemClass + 2)
    /// / 3, the kind by the Rarity (0 / 3: 1, 2 / 6: 2) and the TypeID.
    /// </summary>
    /// <remarks>
    /// For any other Rarity the original leaves the kind byte of its stack structure
    /// uninitialised; the port uses 0.
    /// </remarks>
    internal static void GetGradeInfo(RefObjItem reference, out byte byGrade, out byte byKind, out ushort wTypeID)
    {
        byGrade = (byte)((reference.ItemClass + 2) / 3);
        byKind = reference.Rarity switch
        {
            0 or 3 => 1,
            2 or 6 => 2,
            _ => 0,
        };
        wTypeID = reference.TypeID;
    }

    /// <summary>
    /// RefObjItem::CheckGradeKind (sub_6BF210): 1 when TID3 of the TypeID equals one of the high
    /// three bytes of Params[0] or Params[4] of the stone, 0x5409 otherwise (byte 0 is never compared).
    /// </summary>
    internal static ushort CheckGradeKind(RefObjItem stone, ushort wTypeID)
    {
        uint dwParam4 = (uint)stone.Params[4].Param;
        uint dwParam0 = (uint)stone.Params[0].Param;
        int wTID3 = (wTypeID >> 7) & 0xF;
        int nShift = 24;
        do
        {
            if (wTID3 == (byte)(dwParam0 >> nShift) || wTID3 == (byte)(dwParam4 >> nShift))
                return 1;
            nShift -= 8;
        }
        while (nShift > 0);
        return 0x5409;
    }
}
