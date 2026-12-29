using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The equipment side of an item: the TypeID predicates of CGObj (GameWorldContextEX.cpp, GObj.cpp),
/// the equipment slot and the checks of CGItemEquip / CGItemExpendable (GItemEquip.cpp,
/// GItemExpendable.cpp).
/// </summary>
public partial class InventoryItem
{
    // TypeID_IsItemTID3Of: an item of TypeID2 nTID2 with TypeID3 one of the two.
    private bool IsItemTID3Of(int nTID2, int nTID3A, int nTID3B)
    {
        if (!RefTypeID.Is(TypeID, 0, 3, nTID2))
            return false;
        int nTID3 = (TypeID >> 7) & 0xF;
        return nTID3 == nTID3A || nTID3 == nTID3B;
    }

    /// <summary>CGObj::IsEquip (3-1).</summary>
    public bool IsEquip => RefTypeID.Is(TypeID, 0, 3, 1);
    /// <summary>CGObj::IsWeapon (3-1-6).</summary>
    public bool IsWeapon => RefTypeID.Is(TypeID, 0, 3, 1, 6);
    /// <summary>CGObj::IsBow (3-1-6-6).</summary>
    public bool IsBow => RefTypeID.Is(TypeID, 0, 3, 1, 6, 6);
    /// <summary>CGObj::IsCrossBow (3-1-6-12).</summary>
    public bool IsCrossBow => RefTypeID.Is(TypeID, 0, 3, 1, 6, 12);
    /// <summary>CGObj::IsWeaponType16 (3-1-6-16, the siege weapons).</summary>
    public bool IsWeaponType16 => RefTypeID.Is(TypeID, 0, 3, 1, 6, 16);
    /// <summary>CGObj::IsJobEquip (3-1-7).</summary>
    public bool IsJobEquip => RefTypeID.Is(TypeID, 0, 3, 1, 7);
    /// <summary>CGObj::IsTraderSuit (3-1-7-1).</summary>
    public bool IsTraderSuit => RefTypeID.Is(TypeID, 0, 3, 1, 7, 1);
    /// <summary>CGObj::IsJobSuitType2 (3-1-7-2).</summary>
    public bool IsJobSuitType2 => RefTypeID.Is(TypeID, 0, 3, 1, 7, 2);
    /// <summary>CGObj::IsJobSuit (TypeID_Is3_1_7_123: 3-1-7 with TypeID4 1, 2 or 3).</summary>
    public bool IsJobSuit => IsJobEquip && (TypeID >> 11) is 1 or 2 or 3;
    /// <summary>CGObj::IsAvatarItem (3-1-13).</summary>
    public bool IsAvatarItem => RefTypeID.Is(TypeID, 0, 3, 1, 13);
    /// <summary>CGObj::IsDevilSpirit (3-1-14).</summary>
    public bool IsDevilSpirit => RefTypeID.Is(TypeID, 0, 3, 1, 14);
    /// <summary>CGObj::IsBullet (3-3-4).</summary>
    public bool IsBullet => RefTypeID.Is(TypeID, 0, 3, 3, 4);
    /// <summary>CGObj::IsArrow (3-3-4-1).</summary>
    public bool IsArrow => RefTypeID.Is(TypeID, 0, 3, 3, 4, 1);
    /// <summary>CGObj::IsBolt (3-3-4-2).</summary>
    public bool IsBolt => RefTypeID.Is(TypeID, 0, 3, 3, 4, 2);
    /// <summary>CGObj::IsShield (TypeID_IsShield: 3-1-4 with TypeID4 1 or 2).</summary>
    public bool IsShield => RefTypeID.Is(TypeID, 0, 3, 1, 4) && (TypeID >> 11) is 1 or 2;
    /// <summary>CGObj::IsArmor (TypeID_IsArmor: 3-1 with TypeID3 1, 2, 3, 9, 10 or 11).</summary>
    public bool IsArmor => RefTypeID.Is(TypeID, 0, 3, 1) && ((TypeID >> 7) & 0xF) is 1 or 2 or 3 or 9 or 10 or 11;
    /// <summary>CGObj::IsAccessory (3-1 with TypeID3 5 or 12).</summary>
    public bool IsAccessory => IsItemTID3Of(1, 5, 12);
    /// <summary>CGObj::IsRobe (3-1 with TypeID3 1 or 9).</summary>
    public bool IsRobe => IsItemTID3Of(1, 1, 9);
    /// <summary>CGItem::IsHandEquip: a weapon, a shield or bullets.</summary>
    public bool IsHandEquip => IsWeapon || IsShield || IsBullet;

    /// <summary>
    /// CGItemEquip::m_bBroken as CGItemEquip::Initialize sets it: equipment with durability 0,
    /// never a job equip, an accessory, an avatar item or a devil spirit (SetBroken).
    /// </summary>
    /// <remarks>
    /// The original keeps the flag and changes it with the durability (combat, repairs, Phase 4);
    /// the port reads it from the durability, which gives the same value.
    /// </remarks>
    public bool IsBroken => IsEquip && !IsJobEquip && !IsAccessory && !IsAvatarItem && !IsDevilSpirit && Record.Data == 0;

    /// <summary>
    /// CGItem::GetEquipSlot (GItemEquip.cpp:94): the equipment slot of the item's kind; -1 (asserted)
    /// for a kind that has none. Armour by TypeID4 (0 .. 5), shields 7, accessories 9 / 10 / 11,
    /// weapons 6, job equipment 8, bullets 7.
    /// </summary>
    public int GetEquipSlot()
    {
        ushort w = TypeID;
        if ((w & 2) != 0 || (w & 0x1C) != 0xC)
            Diagnostics.AssertFail("CGItem::GetEquipSlot: not an item");
        int nTID2 = (w >> 5) & 3;
        int nTID4 = w >> 11;
        if (nTID2 == 1)
        {
            switch ((w >> 7) & 0xF)
            {
                case 1: case 2: case 3: case 9: case 10: case 11:
                    switch (nTID4)
                    {
                        case 1: return 0;
                        case 2: return 2;
                        case 3: return 1;
                        case 4: return 4;
                        case 5: return 3;
                        case 6: return 5;
                        default:
                            Diagnostics.AssertFail("CGItem::GetEquipSlot: armour TypeID4");
                            return ShieldSlot(nTID4);
                    }
                case 4:
                    return ShieldSlot(nTID4);
                case 5: case 12:
                    switch (nTID4)
                    {
                        case 1: return 9;
                        case 2: return 10;
                        case 3: return 11;
                        default:
                            Diagnostics.AssertFail("CGItem::GetEquipSlot: accessory TypeID4");
                            return 8;
                    }
                case 6:
                    return 6;
                case 7:
                    return 8;
                default:
                    Diagnostics.AssertFail("CGItem::GetEquipSlot: TypeID3");
                    return -1;
            }
        }
        if (nTID2 == 3)
        {
            if ((w & 0x780) == 0x200)
                return 7;
            Diagnostics.AssertFail("CGItem::GetEquipSlot: expendable");
        }
        Diagnostics.AssertFail("CGItem::GetEquipSlot: TypeID2");
        return -1;
    }

    private static int ShieldSlot(int nTID4)
    {
        if (nTID4 is 1 or 2)
            return 7;
        Diagnostics.AssertFail("CGItem::GetEquipSlot: shield TypeID4");
        return -1;
    }

    /// <summary>
    /// CGItem::IsVisibleEquip (GItem.cpp:1190): equipment others see (0x3038 / 0x3039): avatar
    /// items, devil spirits and the slots below 9.
    /// </summary>
    public bool IsVisibleEquip
    {
        get
        {
            if (!IsEquip)
                return false;
            if (IsAvatarItem || IsDevilSpirit)
                return true;
            int nSlot = GetEquipSlot();
            return nSlot < 9 && nSlot != -1;
        }
    }

    /// <summary>CGItemEquip::IsCompatibleWith (0x4972C0): two armour pieces are both robes or both not.</summary>
    public bool IsCompatibleWith(InventoryItem other) =>
        !IsArmor || !other.IsArmor || (IsRobe && other.IsRobe) || (!IsRobe && !other.IsRobe);

    /// <summary>
    /// CGItem::GetRentState (CInstanceRentItemInfo::CheckPeriod, GItem.cpp:1252): 1 without rent
    /// info; rent type bit 0: 0 before the period, 2 after it, else 1; bit 1: 2 when the meter rate
    /// time has passed, else 1. A rent type with neither bit gives 0 (the original's value there is
    /// uninitialised). The times compare to the second.
    /// </summary>
    public int GetRentState(DateTime localNow)
    {
        if (Record.RentItemInfo is not { } rent)
            return 1;
        DateTime now = TruncateToSecond(localNow);
        int nResult = 0;
        if ((rent.nRentType & 1) != 0)
        {
            if (now < TruncateToSecond(rent.PeriodBeginTime.ToDateTime()))
                return 0;
            if (now >= TruncateToSecond(rent.PeriodEndTime.ToDateTime()))
                return 2;
            nResult = 1;
        }
        if ((rent.nRentType & 2) != 0)
            return now >= TruncateToSecond(rent.MeterRateTime.ToDateTime()) ? 2 : 1;
        return nResult;
    }

    private static DateTime TruncateToSecond(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond);

    /// <summary>CGItem::GetReqLevel (FleaMarket.cpp:148): the level of requirement <paramref name="nIndex"/>, 0 without one.</summary>
    public byte GetReqLevel(int nIndex)
    {
        if (nIndex >= 4)
            Diagnostics.AssertFail("CGItem::GetReqLevel: index");
        RefObjReqLevel req = Record.RefObj!.ReqLevel[nIndex];
        return req.Type < 0 ? (byte)0 : req.Level;
    }

    /// <summary>
    /// CGItem::CheckReqLevel (GItem.cpp:1118): every requirement of the item is met: type 1 the
    /// character level, 0x201 .. 0x206 a mastery level (one of them is enough), 0x301 the Hwan
    /// level (0x18F7); types 2 .. 4 and 16 are not checked. An unmet requirement gives 0x186C, an
    /// unknown type is logged.
    /// </summary>
    public bool CheckReqLevel(PlayerCharacter player, out ushort wError)
    {
        wError = 2;
        if (Record.RefObj is not { } refObj)
            return false;
        uint dwRequired = 0, dwMet = 0;
        int nNone = 0;
        for (int i = 0; i < 4; ++i)
        {
            RefObjReqLevel req = refObj.ReqLevel[i];
            int nType = req.Type;
            if (nType == -1)
            {
                ++nNone;
                continue;
            }
            byte byLevel = req.Type >= 0 ? req.Level : (byte)0;
            if (nType > 16)
            {
                if (nType is >= 0x201 and <= 0x206)
                {
                    dwRequired |= 2;
                    if (byLevel <= player.Skills.GetMasteryLevel((uint)nType))
                        dwMet |= 2;
                    continue;
                }
                if (nType == 0x301)
                {
                    dwRequired |= 4;
                    if (byLevel > player.Record.HwanLevel)
                    {
                        wError = 0x18F7;
                        return false;
                    }
                    dwMet |= 4;
                    continue;
                }
            }
            else if (nType == 16 || nType is >= 2 and <= 4)
            {
                continue;
            }
            else if (nType == 1)
            {
                dwRequired |= 1;
                if (byLevel <= player.Record.CurLevel)
                    dwMet |= 1;
                continue;
            }
            Diagnostics.Log(LogFlags.FatalToFile,
                $"This Mastery Type is not exist! (DEC:{nType})(Hex:{nType:x}), Item's RefObjID({Record.RefItemID})");
            Diagnostics.AssertFail("CGItem::CheckReqLevel: type " + nType);
            return false;
        }
        if (nNone == 4)
            return true;
        for (int nBit = 0; nBit < 3; ++nBit)
        {
            if (((dwRequired >> nBit) & 1) != 0 && ((dwMet >> nBit) & 1) == 0)
            {
                wError = 0x186C;
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// CGItem::CheckEquipSlot (slot 317) by the item's class: equipment (CGItemEquip, 0x497070),
    /// bullets of an expendable (slot 7), 0x180E for any other item.
    /// </summary>
    /// <remarks>
    /// For equipment: a slot of the equipment (else 0x1806), the rent period (0x183C), the gender
    /// (0x1816), not broken but for accessories (0x1837), the level requirements, Str (0x1830),
    /// Int (0x1831), the country (0x182F); a job suit only in slot 8, avatar items and devil spirits
    /// anywhere, the others in their slot (accessory 11 also in 12). Str and Int are the current
    /// values (parameters 1 / 2).
    /// </remarks>
    public ushort CheckEquipSlot(PlayerCharacter player, byte bySlot, DateTime localNow)
    {
        if (RefTypeID.Is(TypeID, 0, 3, 3))
            return IsBullet && bySlot == 7 ? StorageError.Ok : StorageError.Denied;
        if (!IsEquip)
            return StorageError.Denied;
        if (bySlot == 0xFF || bySlot >= 13)
            return StorageError.BadSlot;
        if (GetRentState(localNow) != 1)
            return 0x183C;
        RefObjItem refItem = RefItem!;
        byte byPlayerGender = (player.Ref as RefObjChar)?.CharGender ?? 0;
        if (refItem.ReqGender != byPlayerGender && refItem.ReqGender != 2)
            return 0x1816;
        if (!IsAccessory && IsBroken)
            return 0x1837;
        if (!CheckReqLevel(player, out ushort wResult))
            return wResult;
        if ((uint)refItem.ReqStr > unchecked((uint)(long)player.GetParam(Objects.Params.ParamID.Strength)))
            return 0x1830;
        if ((uint)refItem.ReqInt > unchecked((uint)(long)player.GetParam(Objects.Params.ParamID.Intellect)))
            return 0x1831;
        byte byCountry = refItem.Country;
        if (byCountry != (player.Ref?.Country ?? 0) && byCountry != 3)
            return 0x182F;
        if (IsJobSuit)
            return bySlot != 8 ? StorageError.Denied : StorageError.Ok;
        if (IsAvatarItem || IsDevilSpirit)
            return StorageError.Ok;
        int nSlot = GetEquipSlot();
        if (nSlot == -1)
            return StorageError.Denied;
        if (nSlot == 11)
            return bySlot is 11 or 12 ? StorageError.Ok : StorageError.Denied;
        return nSlot != bySlot ? StorageError.Denied : StorageError.Ok;
    }

    /// <summary>
    /// CGItem::CheckEquip (slot 302) of the job slot: equipment checks the rent period (0x183C);
    /// expendables and containers refuse (3). A job suit has the player's checks
    /// (<see cref="Objects.PlayerCharacter.CheckJobSuitEquip"/>) when <paramref name="player"/> is given.
    /// </summary>
    public bool CheckEquip(DateTime localNow, out ushort wResult, Objects.PlayerCharacter? player = null)
    {
        if (!IsEquip)
        {
            wResult = StorageError.NotInDB;
            return false;
        }
        if (GetRentState(localNow) != 1)
        {
            wResult = 0x183C;
            return false;
        }
        if (IsJobSuit && player != null)
        {
            wResult = player.CheckJobSuitEquip(this);
            return wResult == StorageError.Ok;
        }
        wResult = StorageError.Ok;
        return true;
    }

    /// <summary>
    /// CGItem::CheckUnequip (slot 301): equipment of a player may be taken off; expendables and
    /// containers refuse (3). A job suit has the player's checks
    /// (<see cref="Objects.PlayerCharacter.CheckJobSuitUnequip"/>) when <paramref name="player"/> is given.
    /// </summary>
    public bool CheckUnequip(out ushort wResult, Objects.PlayerCharacter? player = null)
    {
        if (IsEquip && IsJobSuit && player != null)
        {
            wResult = player.CheckJobSuitUnequip();
            return wResult == StorageError.Ok;
        }
        wResult = IsEquip ? StorageError.Ok : StorageError.NotInDB;
        return IsEquip;
    }
}
