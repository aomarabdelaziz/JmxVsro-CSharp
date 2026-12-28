using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

/// <summary>The results of the item use the effects give (the error WORD of 0xB04C).</summary>
public static class UseItemResult
{
    /// <summary>Success.</summary>
    public const ushort Ok = 1;
    /// <summary>The effect failed (the original's 2).</summary>
    public const ushort Failed = 2;
    /// <summary>DoJob's first value: the item has no use of its kind (USE_ITEM_ERR_CANT_USE).</summary>
    public const ushort CantUse = 0x183E;
    /// <summary>The owner is not in the world for its client (state byte 0x11 not 1).</summary>
    public const ushort NotInWorld = 0x186B;
    /// <summary>A service of the kind already runs (the premium and open market tickets of UseMiscItem).</summary>
    public const ushort ServiceRunning = 0x1894;
}

/// <summary>
/// The use of an item by its owner (CGItem slot 306, DoJob): CGItemExpendable::DoJob
/// (GItemExpendable.cpp:675) and its effects by TypeID3 / TypeID4, CGItemEquip::DoJob and the COS
/// items' DoJob. The result is <see cref="UseItemResult.Ok"/> or the error of the answer; the count
/// is what the stack keeps (the stack count less the used amount on success).
/// </summary>
/// <remarks>
/// The effects whose systems the port does not have yet (the quests, the siege structures, the
/// guild crests, mercenaries and recall, the collection book, the data streams, the inventory
/// expansion, the summon scroll's summon delay) keep the checks the original makes before them and
/// then note the effect once ("Not ported yet: item use ..."): such an item is not used and the
/// answer is the result the original holds at that point (0x183E, 2 in UseMiscItem). See
/// <see cref="Pending"/>. The region notice of a pet item names the pet: the effects write the
/// source ID of 0x305C (CGObjPC::OnUseItemReq's dwSourceID, the third argument of slot 306).
/// </remarks>
public static partial class ItemUse
{
    private static readonly HashSet<string> s_pendingSeen = [];

    /// <summary>
    /// CGItem::DoJob (slot 306) by the item's class: an expendable (TypeID 3-3), equipment
    /// (CGItemEquip::DoJob), a COS summoner or monster capsule (TypeID 3-2-1 / 3-2-2) or any other
    /// item (CGItem::DoJob: asserted, 2). <paramref name="dwSourceID"/> is the source of the region
    /// notice (the player's game ID; a pet item makes it the pet's).
    /// </summary>
    public static ushort DoJob(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ref int nCount, ref uint dwSourceID)
    {
        if (item.IsExpendable)
            return DoExpendableJob(game, player, item, msg, ref nCount, ref dwSourceID);
        if (item.IsEquip)
            return DoEquipJob(game, player, item, ref nCount);
        ushort wTypeID = item.TypeID;
        if (item is CosSummonerItem summoner)
            return DoCosSummonerJob(game, player, summoner, msg, ref nCount);
        if (RefTypeID.Is(wTypeID, 0, 3, 2, 1) || RefTypeID.Is(wTypeID, 0, 3, 2, 2))
            return DoMonsterCapsuleJob(game, player, item, ref nCount);
        Diagnostics.AssertFail("CGItem::DoJob");
        return UseItemResult.Failed;
    }

    /// <summary>
    /// CGItemEquip::DoJob (vf306, 0x497F20): an avatar item (TypeID3 14) of TypeID4 1 is activated
    /// (<see cref="ActivateAvatarItem"/>); another TypeID4 is asserted and logged; the count
    /// becomes 1.
    /// </summary>
    private static ushort DoEquipJob(Game game, PlayerCharacter player, InventoryItem item, ref int nCount)
    {
        ushort wResult = UseItemResult.CantUse;
        ushort wTypeID = item.TypeID;
        if ((wTypeID & 0x780) == 0x700)
        {
            if ((wTypeID >> 11) != 1)
            {
                Diagnostics.AssertFail("CGItemEquip::DoJob: TID4");
                Diagnostics.Log(LogFlags.Warning,
                    $"##Unregister TID4({wTypeID >> 11}) is used!!## D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GItemEquip.cpp CGItemEquip::DoJob 2024");
                nCount = 1;
                return wResult;
            }
            wResult = ActivateAvatarItem(game, player, item);
        }
        nCount = 1;
        return wResult;
    }

    /// <summary>
    /// CGItemExpendable::DoJob (vf306, 0x49ACA0): the count is the stack count (0 asserts, result 1);
    /// one is used, by TypeID3: 1 the potions (TypeID4 4 .. 7 and 9 the pet's, 10 the siege skill on
    /// a structure), 2 the status potions (TypeID4 7 the pet's), 3 the scrolls, 6 (TypeID4 2 the siege
    /// skill on an enemy; else in the world: 1), 9 / 15 nothing (1), 12 the guild items (1 .. 3), the
    /// collection book (5) and the instance world entry (7), 13 the pet's rent time (TypeID4 12) or
    /// UseMiscItem. On success the count is the stack count less the used amount.
    /// </summary>
    private static ushort DoExpendableJob(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ref int nCount, ref uint dwSourceID)
    {
        ushort wResult = UseItemResult.CantUse;
        int nStock = item.Record.Data;
        nCount = nStock;
        if (nStock == 0)
        {
            Diagnostics.AssertFail("CGItemExpendable::DoJob: no count");
            return UseItemResult.Ok;
        }
        int nUsed = 1;
        ushort wTypeID = item.TypeID;
        int nTID4 = wTypeID >> 11;
        switch ((wTypeID >> 7) & 0xF)
        {
            case 1:
                switch (nTID4)
                {
                    case 4:
                    case 5:
                    case 6:
                    case 7:
                    case 9:
                        wResult = UsePetItem(game, player, item, msg, wResult, ref dwSourceID);
                        break;
                    case 10:
                        // UseSiegeSkillOnStruct (slot 330): a skill on a damaged structure of the own fortress.
                        wResult = Pending("siege skill on a structure (UseSiegeSkillOnStruct: the siege structure objects, CGObjSiegeStruct)", wResult);
                        break;
                    default:
                        wResult = UsePotion(game, player, item, wResult);
                        break;
                }
                break;
            case 2:
                if ((wTypeID & 0xF800) == 0x3800)
                    wResult = UsePetItem(game, player, item, msg, wResult, ref dwSourceID);
                else
                    wResult = UsePotion(game, player, item, wResult);
                break;
            case 3:
                wResult = UseSummonOrScroll(game, player, item, msg, wResult);
                break;
            case 6:
                if (nTID4 == 2)
                {
                    // UseSiegeSkillOnEnemy (slot 329): its target tests need the siege objects.
                    wResult = Pending("siege skill on an enemy (UseSiegeSkillOnEnemy: the siege structure and siege object classes, CGObjSiegeStruct / CGObjSiegeObject)", wResult);
                    break;
                }
                if (player.WorldState != PlayerWorldState.InWorld)
                    return UseItemResult.NotInWorld;
                wResult = UseItemResult.Ok;
                break;
            case 9:
            case 15:
                wResult = UseItemResult.Ok;
                break;
            case 12:
                switch (nTID4)
                {
                    case 1:
                    case 2:
                    case 3:
                        // UseGuildItem: 1 the mercenaries (the mercenary list of the reference, +0x8DC), 2 the
                        // guild / alliance crests (CGuildManager::RegisterGuildCrest ..), 3 the guild recall
                        // (CCallUserMgr's RequestGuildRecall): none of them is in the port yet.
                        wResult = Pending("guild item (UseGuildItem: the mercenary list, the guild crests and the guild recall)", wResult);
                        break;
                    case 5:
                        // RegisterCollectionBook (sub_4A0780): the collection book block (PC_BLOCK_22C0) and the
                        // quest of its log (CReferenceData::FindQuestByName).
                        wResult = Pending("collection book item (RegisterCollectionBook: the collection book block PC_BLOCK_22C0 and its quest reference)", wResult);
                        break;
                    case 7:
                        wResult = EnterInstanceWorld(game, player, item);
                        break;
                }
                break;
            case 13:
                if ((wTypeID & 0xF800) == 0x6000)
                    wResult = ExtendPetRentTime(game, player, item, msg, wResult);
                else
                    wResult = UseMiscItem(game, player, item, msg, ref nUsed);
                break;
        }
        if (wResult != UseItemResult.Ok)
            return wResult;
        nCount = nStock - nUsed;
        if (nCount < 0)
            Diagnostics.AssertFail("CGItemExpendable::DoJob: count");
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::UsePotion (vf308, 0x49B710). TypeID3 1: the Hwan potion (TypeID4 8) is
    /// refused in body mode 1 (0x18CE) and fills the Hwan gauge (+5); the HP / MP potions check the
    /// cooldown (0x185B), the amounts (none: 2), then recover (over time for the potions of
    /// Params[0] / [2]); in the abnormal state of the mask bit 0x20 the HP is taken instead and the
    /// MP recovered at once. The cooldown is 15.1 s (Europeans) / 1.1 s (Chinese) over time, else
    /// 4.1 s. TypeID3 2: the cure potions check the cooldown; kind 1 cures by chance (Params[0] the
    /// mask, [2] the chance, [1] the level; at most one state; 20.1 s), the others by the six costs
    /// of the reference (1.1 s). Other kinds keep the result.
    /// </summary>
    private static ushort UsePotion(Game game, PlayerCharacter player, InventoryItem item, ushort wResult)
    {
        ushort wTypeID = item.TypeID;
        int nTID3 = (wTypeID >> 7) & 0xF;
        int nTID4 = (wTypeID >> 11) & 0x1F;
        int nCoolID;
        if (nTID3 == 1)
        {
            if (nTID4 == 8)
            {
                if (player.BodyMode == 1)
                    return 0x18CE;
                player.AddHwanCount(5, 0);
                return UseItemResult.Ok;
            }
            if (!player.CheckItemCooldown(item, out nCoolID))
                return 0x185B;
            GetPotionAmounts(player, item, out int nHP, out bool bOverTime, out int nMP);
            if (nHP <= 0 && nMP <= 0)
                return UseItemResult.Failed;
            if ((player.Abnormal.Mask & 0x20) != 0)
            {
                // The HP potion takes HP in this state; the MP comes back at once.
                player.ConsumeHpMp(nHP, 0, 0x20);
                player.Recover(0, nMP, 0x20);
            }
            else
            {
                player.AddPotionRecovery(nHP, nMP, bOverTime);
            }
            float fDelay = (player.Ref?.Country ?? 0) != 0
                ? (bOverTime ? 15.1f : 4.0999999f)
                : (bOverTime ? 1.1f : 4.0999999f);
            player.StartItemCooldown(nCoolID, fDelay);
            return UseItemResult.Ok;
        }
        if (nTID3 != 2)
            return wResult;
        if (!player.CheckItemCooldown(item, out nCoolID))
            return 0x185B;
        RefObjItem? refItem = item.RefItem;
        if (refItem == null)
            Diagnostics.AssertFail("CGItemExpendable::UsePotion: no reference");
        float fCureDelay;
        if (nTID4 == 1)
        {
            uint dwMask = unchecked((uint)(refItem?.Params[0].Param ?? 0));
            int nProb = refItem?.Params[2].Param ?? 0;
            uint dwLevel = unchecked((uint)(refItem?.Params[1].Param ?? 0));
            player.Abnormal.CureStatus(game, null, null, (dwMask, nProb, dwLevel), 1);
            fCureDelay = 20.1f;
        }
        else
        {
            uint[] adwCosts = new uint[6];
            for (int i = 0; i < 6 && refItem != null; ++i)
                adwCosts[i] = unchecked((uint)refItem.Params[i].Param);
            player.Abnormal.CureStatus(game, adwCosts, null, null, null);
            fCureDelay = 1.1f;
        }
        player.StartItemCooldown(nCoolID, fCureDelay);
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::GetPotionAmounts (GItemExpendable.cpp:765): Params[0] / [2] are amounts
    /// over time, scaled by (stat / 416 + 1) x 1.02 ^ (level - 1) (strength for HP, intellect for
    /// MP); otherwise Params[1] / [3] are percents of the maximum, given at once.
    /// </summary>
    private static void GetPotionAmounts(PlayerCharacter player, InventoryItem item, out int nHP, out bool bOverTime, out int nMP)
    {
        nHP = 0;
        nMP = 0;
        bOverTime = false;
        RefObjItem? refItem = item.RefItem;
        if (refItem == null)
        {
            Diagnostics.AssertFail("CGItemExpendable::GetPotionAmounts: no reference");
            return;
        }
        if (refItem.Params[0].Param != 0 || refItem.Params[2].Param != 0)
        {
            if (refItem.Params[0].Param != 0)
                nHP = refItem.Params[0].Param;
            if (refItem.Params[2].Param != 0)
                nMP = refItem.Params[2].Param;
            int nLevel = player.Level - 1;
            double dScale = Math.Pow(1.02, nLevel);
            nHP = (int)((player.GetParam(ParamID.Strength) / 416.0 + 1.0) * dScale * nHP);
            nMP = (int)((player.GetParam(ParamID.Intellect) / 416.0 + 1.0) * dScale * nMP);
            bOverTime = true;
            return;
        }
        if (refItem.Params[1].Param == 0 && refItem.Params[3].Param == 0)
            return;
        if (refItem.Params[1].Param != 0)
        {
            float fRate = (float)(refItem.Params[1].Param / 100.0);
            nHP = (int)(player.MaxHP * (double)fRate);
        }
        if (refItem.Params[3].Param != 0)
        {
            float fRate = (float)(refItem.Params[3].Param / 100.0);
            nMP = (int)(player.MaxMP * (double)fRate);
        }
    }

    /// <summary>
    /// An effect whose system is not ported: noted once per effect ("Not ported yet: item use ...")
    /// and answered with <paramref name="wResult"/>, the result the original holds before the effect.
    /// </summary>
    internal static ushort Pending(string effect, ushort wResult)
    {
        lock (s_pendingSeen)
        {
            if (!s_pendingSeen.Add(effect))
                return wResult;
        }
        Diagnostics.Log(LogFlags.Notify, "Not ported yet: item use " + effect);
        return wResult;
    }
}
