using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

// The durability of equipment: repair, revive and the repair count (GItemEquip.cpp, GItem.cpp).
public partial class InventoryItem
{
    /// <summary>MAGPARAM_NREP 'nrep': an item that may not be repaired.</summary>
    public const uint MagParamNoRepair = 0x6E726570;
    /// <summary>MAGPARAM_REP 'rep': the repairs left of an item.</summary>
    public const uint MagParamRepair = 0x726570;

    private const string GItemEquipFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GItemEquip.cpp";

    /// <summary>
    /// CGItemEquip::CanRepair (vf54, 0x497340): equipment that is not an accessory or job
    /// equipment and whose reference has the flag CanRepair (0x40); not with the magic parameter
    /// 'nrep', and with 'rep' only while its count is above 1.
    /// </summary>
    public bool CanRepair(ReferenceData refData)
    {
        if (!IsEquip || IsAccessory || IsJobEquip || Record.RefObj is not { } reference
            || (reference.Flags & RefObjFlags.CanRepair) == 0)
            return false;
        if (FindMagParam(refData, MagParamNoRepair, out _, out _, out _, out _) != -1)
            return false;
        if (FindMagParam(refData, MagParamRepair, out _, out uint dwCount, out _, out _) == -1)
            return true;
        return dwCount > 1;
    }

    /// <summary>CGObj::CanRevive: the reference has the flag CanRevive (0x80).</summary>
    public bool CanRevive => Record.RefObj is { } reference && (reference.Flags & RefObjFlags.CanRevive) != 0;

    /// <summary>m_nMaxDurability: the maximum durability of the stats (0 without stats).</summary>
    private int MaxDurabilityValue => Stats?.MaxDurability ?? 0;

    /// <summary>
    /// CGItemEquip::ChangeDurability (sub_496D90, GItemEquip.cpp:422): an accessory gives 1. The
    /// durability + <paramref name="nDelta"/> (asserted non-negative) is clamped to 0 .. the
    /// maximum (a negative maximum logs the CLAMP line 925 and gives 0) and stored in Data; 0 makes
    /// the item broken (<see cref="IsBroken"/> reads Data).
    /// </summary>
    public int ChangeDurability(int nDelta)
    {
        if (IsAccessory)
            return 1;
        int nDur = Record.Data + nDelta;
        if (nDur < 0)
            Diagnostics.AssertFail("CGItemEquip::ChangeDurability: negative durability");
        int nMax = MaxDurabilityValue;
        if (nMax < 0)
        {
            ClampLog(0.0, nMax, 925);
            nDur = 0;
        }
        else if (nDur < 0)
        {
            Record.Data = 0;
            return 0;
        }
        if (nDur >= nMax)
            nDur = nMax;
        Record.Data = nDur;
        return nDur;
    }

    /// <summary>
    /// CGItemEquip::CalcRepair (sub_496E60, GItemEquip.cpp:454): no gold gives 0x1C07, full
    /// durability 0x1C09 (0 points). The price of a point is CostRepair / the maximum durability
    /// (1 .. 9.9999997e37); the points are what the gold buys (0 .. 100000), at most the missing
    /// durability; the price at most 100000000. A broken item (Data 0, counted as 1) gets one point
    /// more (1 .. the maximum; a maximum below 1 logs the CLAMP line 991). Result 1 with the price.
    /// </summary>
    public uint CalcRepair(long nGold, out int nRepair, out ushort wResult)
    {
        nRepair = 0;
        if (nGold <= 0)
        {
            wResult = 0x1C07;
            return 0;
        }
        int nDur = Record.Data;
        bool bBroken = false;
        if (nDur == 0)
        {
            nDur = 1;
            bBroken = true;
        }
        int nMax = MaxDurabilityValue;
        int nMissing = nMax - nDur;
        if (nMissing <= 0)
        {
            wResult = 0x1C09;
            return 0;
        }
        if (Record.RefObj == null)
            Diagnostics.AssertFail("CGItemEquip::CalcRepair: no reference");
        float fRate = (float)((uint)(Record.RefObj?.CostRepair ?? 0) / (double)(uint)nMax);
        if (fRate < 1.0f)
            fRate = 1.0f;
        else if (fRate >= 9.9999997e37f)
            fRate = 9.9999997e37f;

        long nPoints = (long)(nGold / (double)fRate);
        if (nPoints < 0)
            nPoints = 0;
        else if (nPoints >= 100000)
            nPoints = 100000;
        nRepair = nMissing > nPoints ? (int)nPoints : nMissing;

        uint dwPrice = unchecked((uint)(long)(fRate * (double)nRepair));
        if (dwPrice >= 100000000)
            dwPrice = 100000000;

        if (bBroken)
        {
            if (nDur != 1)
                Diagnostics.AssertFail("CGItemEquip::CalcRepair: broken durability");
            ++nRepair;
            if (nMax < 1)
            {
                ClampLog(1.0, nMax, 991);
                nRepair = 1;
                if (nRepair >= nMax)
                    nRepair = nMax;
            }
            else if (nRepair < 1)
                nRepair = 1;
            else if (nRepair >= nMax)
                nRepair = nMax;
        }
        wResult = 1;
        return dwPrice;
    }

    /// <summary>
    /// CGItem::UseRepairCount (sub_491890, GItem.cpp:1092): the magic parameter 'rep' above 1
    /// loses one (the new parameter keeps only the ID of the low DWORD), the stats are rebuilt, the
    /// record's dirty columns go to the database (<paramref name="postQuery"/>, AQ_BrutalQuery)
    /// and the owner's inventory sends 0x3040 mask 0x20 for the item's slot.
    /// </summary>
    public void UseRepairCount(ReferenceData refData, Func<string, bool> postQuery, Objects.PlayerCharacter? owner)
    {
        int nIndex = FindMagParam(refData, MagParamRepair, out _, out uint dwValue, out _, out ushort wID);
        if (nIndex == -1 || dwValue <= 1)
            return;
        SetMagParam(refData, nIndex, wID, dwValue - 1);
        UpdateStats(refData, 0);
        Record.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
            postQuery(sql);
        if (owner == null)
            return;
        byte bySlot = owner.Inventory.FindItemSlotFrom(this, 0);
        if (bySlot == 0xFF)
            Diagnostics.AssertFail("CGItem::UseRepairCount: item not in the inventory");
        Enchant.InventoryOps.SendItemChange(owner, bySlot, 0x20, 0, 0);
    }

    // ClampLog (GItemEquip.cpp:56).
    private static void ClampLog(double dMin, double dMax, int nLine) =>
        Diagnostics.Log(LogFlags.FatalToFile,
            $"CLAMP() ==> min({dMin:F3}) exceeded max({dMax:F3}) value), File: {GItemEquipFile}, Line: {nLine}");
}
