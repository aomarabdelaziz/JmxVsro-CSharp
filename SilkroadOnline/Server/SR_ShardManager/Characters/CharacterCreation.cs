using System.Globalization;
using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Characters;

/// <summary>
/// The new character row of a create request (Character.cpp: CCharacter_DBAddNewChar,
/// CharCreate_GetStartPosition).
/// </summary>
public static class CharacterCreation
{
    /// <summary>A start spot of a new character (the table 0x781B88): three per country.</summary>
    public readonly record struct StartSpot(ushort RegionID, float X, float Y, float Z);

    /// <summary>The start spots: China 0..2, Europe 3..5.</summary>
    public static readonly StartSpot[] StartSpots =
    [
        new(0x62A8, 960.0f, 20.0f, 420.0f),
        new(0x62A8, 958.0f, 60.0f, 1087.0f),
        new(0x61A8, 951.0f, 20.0f, 170.0f),
        new(0x6B4F, 1205.0f, 80.0f, 396.0f),
        new(0x694D, 1466.0f, 79.0f, 1488.0f),
        new(0x694D, 1466.0f, 79.0f, 1488.0f),
    ];

    /// <summary>
    /// CharCreate_GetStartPosition (0x42bb20): the town gate teleport object of the country
    /// (STORE_EU_GATE for 1, STORE_CH_GATE otherwise) and one of its three start spots (by
    /// <paramref name="nRoll"/> % 3). Teleport 0 when the country or the gate does not fit.
    /// </summary>
    public static uint GetStartPosition(ReferenceData refData, RefObjCommon? refObj, int nRoll, out StartSpot spot)
    {
        spot = default;
        if (refObj == null || refObj.Country > 1)
            return 0;
        byte byCountry = refObj.Country;
        RefObjCommon? gate = refData.FindRefObjByCodeName(byCountry != 0 ? "STORE_EU_GATE" : "STORE_CH_GATE");
        if (gate == null || gate.ID == 0 || gate.Teleport == null)
            return 0;
        spot = StartSpots[byCountry * 3 + nRoll % 3];
        return (uint)gate.ID;
    }

    /// <summary>The TypeID group of the ranged weapons and the items that keep the class of the character unchecked.</summary>
    public static bool IsTypeIDGroup1_3_1_6(ushort w) =>
        (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 0x60) == 0x20 && (w & 0x780) == 0x300;

    private static byte ItemDurByte(RefObjCommon item) => item is RefObjItem i ? (byte)(int)i.Dur.L : (byte)0;

    /// <summary>
    /// The _AddNewChar statement of the create data (the body of CCharacter_DBAddNewChar
    /// 0x429c80 up to the execution); null when the data does not fit together (asserts where
    /// the original does).
    /// </summary>
    public static string? BuildAddNewChar(ReferenceData refData, uint dwJID, CharCreateData? data, int nRoll)
    {
        if (data == null || data.RefObjID == 0)
        {
            Diagnostics.AssertFail("CCharacter_DBAddNewChar: no create data");
            return null;
        }
        RefObjCommon? refChar = refData.FindRefObj((int)data.RefObjID);
        if (refChar == null)
            return null;
        uint dwTeleportObjID = GetStartPosition(refData, refChar, nRoll, out StartSpot spot);
        if (dwTeleportObjID == 0)
            return null;

        Span<byte> itemDur = stackalloc byte[4];
        byte byClass = 0;
        for (int i = 0; i < 4; ++i)
        {
            if (data.Items[i] == 0)
                continue;
            RefObjCommon? item = refData.FindRefObj((int)data.Items[i]);
            if (item == null || !RefTypeID.IsClass0C(item.TypeID))
                return null;
            if (refChar.Country != item.Country)
            {
                Diagnostics.AssertFail("CCharacter_DBAddNewChar: item country");
                return null;
            }
            ushort wTypeID = item.TypeID;
            if (!IsTypeIDGroup1_3_1_6(wTypeID))
            {
                byte byItemClass = (byte)((wTypeID >> 7) & 0xF);
                if (byClass != 0 && byClass != byItemClass)
                {
                    Diagnostics.AssertFail("CCharacter_DBAddNewChar: item class");
                    return null;
                }
                byClass = byItemClass;
            }
            itemDur[i] = ItemDurByte(item);
        }

        if (data.Items[3] == 0)
            return null;
        RefObjCommon? weapon = refData.FindRefObj((int)data.Items[3]);
        if (weapon == null)
            return null;
        ushort wWeaponType = weapon.TypeID;
        uint dwAmmoID = 0;
        uint dwShieldID = 0;
        byte byShieldDur = 0;
        if (IsTypeIDGroup1_3_1_6(wWeaponType) && (wWeaponType & 0xF800) == 0x3000)
        {
            RefObjCommon? ammo = refData.FindRefObjByCodeName("ITEM_ETC_AMMO_ARROW_01_DEF");
            if (ammo == null || ammo.ID == 0)
                return null;
            dwAmmoID = (uint)ammo.ID;
        }
        else if (IsTypeIDGroup1_3_1_6(wWeaponType) && (wWeaponType & 0xF800) == 0x6000)
        {
            RefObjCommon? ammo = refData.FindRefObjByCodeName("ITEM_ETC_AMMO_BOLT_01_DEF");
            if (ammo == null || ammo.ID == 0)
                return null;
            dwAmmoID = (uint)ammo.ID;
        }
        if ((RefTypeID.IsSwordWeaponType(wWeaponType) || RefTypeID.IsStaffWeaponType(wWeaponType))
            && weapon is RefObjItem { TwoHanded: 0 })
        {
            RefObjCommon? shield;
            if (refChar.Country == 0)
                shield = refData.FindRefObjByCodeName("ITEM_CH_SHIELD_01_A_DEF");
            else if (refChar.Country == 1)
                shield = refData.FindRefObjByCodeName("ITEM_EU_SHIELD_01_A_DEF");
            else
            {
                Diagnostics.AssertFail("CCharacter_DBAddNewChar: shield country");
                return null;
            }
            if (shield == null || shield.ID == 0)
                return null;
            dwShieldID = (uint)shield.ID;
            RefObjCommon? shieldItem = refData.FindRefObj(shield.ID);
            if (shieldItem == null || !RefTypeID.IsClass0C(shieldItem.TypeID))
                return null;
            byShieldDur = ItemDurByte(shieldItem);
        }

        CultureInfo c = CultureInfo.InvariantCulture;
        return string.Create(c,
            $"{{?=CALL _AddNewChar ({(int)dwJID}, {(int)data.RefObjID},'{data.Name}',{data.Scale},{spot.RegionID},{((double)spot.X).ToString("F6", c)},{((double)spot.Y).ToString("F6", c)},{((double)spot.Z).ToString("F6", c)},{(int)dwTeleportObjID},"
            + $"{(int)data.Items[0]},{(int)data.Items[1]},{(int)data.Items[2]},{(int)data.Items[3]},{(int)dwShieldID},{itemDur[0]},{itemDur[1]},{itemDur[2]},{itemDur[3]},{byShieldDur},{(int)dwAmmoID})}}");
    }

    /// <summary>
    /// CCharacter_DBAddNewChar (0x429c80, CUser::CreateCharacter): _AddNewChar for the pending
    /// create data of the user. The new CharID, 0 when the data does not fit or the procedure
    /// fails.
    /// </summary>
    public static int DBAddNewChar(ShardServices services, User user)
    {
        string? sql = BuildAddNewChar(services.RefData, user.LoginInfo.JID, user.CreateData, ServerGlobals.Rand());
        if (sql == null)
            return 0;
        int nResult = Database.ExecDirectWithReturnValue(services.Db.Session, 0, sql, true, false, out long nCharID);
        if ((nResult & ~1) != 0)
        {
            Log.Printf(LogFlags.Fatal, $"Failed To execute _AddNewChar ! [jid: {user.LoginInfo.JID}, odbc err: {nResult}]");
            return 0;
        }
        return (int)nCharID;
    }
}
