namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// The packed TypeID of a reference object (the WORD at RefObjCommon +0x80, RefDataObj.h): bit 0
/// CashItem, bit 1 Bionic, bits 2-4 TID1, 5-6 TID2, 7-10 TID3, 11-15 TID4; and the TypeID tests of
/// RefDataObj.h / RefDataMisc.h / ReferenceData.h.
/// </summary>
public static class RefTypeID
{
    /// <summary>
    /// RefTypeID_Is (RefDataObj.h): the bionic bit and TID1 always, TID2 .. TID4 when not -1.
    /// </summary>
    public static bool Is(ushort w, int nBionic, int nTID1, int nTID2 = -1, int nTID3 = -1, int nTID4 = -1)
    {
        if (((w & 2) != 0) != (nBionic != 0))
            return false;
        if ((w & 0x1C) != (nTID1 << 2))
            return false;
        if (nTID2 >= 0 && (w & 0x60) != (nTID2 << 5))
            return false;
        if (nTID3 >= 0 && (w & 0x780) != (nTID3 << 7))
            return false;
        if (nTID4 >= 0 && (w & 0xF800) != (nTID4 << 11))
            return false;
        return true;
    }

    /// <summary>
    /// RefTypeID_Pack (inlined in RefObjCommon::ReadAndCreate 0x4a2cf0 and RefObjCommon::vf01
    /// 0x48edc0): the six TypeID columns into one WORD.
    /// </summary>
    public static ushort Pack(byte btCash, byte btBionic, byte btTID1, byte btTID2, byte btTID3, byte btTID4)
    {
        int nLow = (btTID4 << 6) | (btTID2 & 3) | ((4 * (btTID3 & 0xF)) & 0x3F);
        return (ushort)((btCash & 1) | 2 * ((btBionic & 1) | 2 * ((btTID1 & 7) | 8 * nLow)));
    }

    /// <summary>RefObjTID_IsItemEtcType13 (0x4a13c0): item 3/1/13.</summary>
    public static bool IsItemEtcType13(ushort w) => Is(w, 0, 3, 1, 13);

    /// <summary>RefObj_IsAccessoryType (0x4eaa60): item 3/1/5 or 3/1/12.</summary>
    public static bool IsAccessoryType(ushort w)
    {
        if (!Is(w, 0, 3, 1))
            return false;
        int nTID3 = (w >> 7) & 0xF;
        return nTID3 == 5 || nTID3 == 12;
    }

    /// <summary>RefObj_IsSiegeGuard_TID4_1 (0x4ebc10): char 1/2/4/1.</summary>
    public static bool IsSiegeGuardTID4_1(ushort w) => Is(w, 1, 1, 2, 4, 1);

    /// <summary>RefObj_IsSiegeGuard_TID4_3 (0x4ebb90): char 1/2/4/3.</summary>
    public static bool IsSiegeGuardTID4_3(ushort w) => Is(w, 1, 1, 2, 4, 3);

    /// <summary>RefObj_IsSiegeGuard_TID4_4 (0x4ebbd0): char 1/2/4/4.</summary>
    public static bool IsSiegeGuardTID4_4(ushort w) => Is(w, 1, 1, 2, 4, 4);

    /// <summary>RefObj_IsGuildMercenary (0x4ebdd0): char 1/2/3/5.</summary>
    public static bool IsGuildMercenary(ushort w) => Is(w, 1, 1, 2, 3, 5);

    /// <summary>RefTID_IsMonster (RefDataMisc.cpp): bionic 1/2/1.</summary>
    public static bool IsMonster(ushort w) =>
        (w & 2) != 0 && (w & 0x1C) == 4 && (w & 0x60) == 0x40 && (w & 0x780) == 0x80;

    /// <summary>RefTID_Is_1_2_4 (0x5199e0): bionic 1/2/4.</summary>
    public static bool Is_1_2_4(ushort w) => (w & 2) != 0 && (w & 0x1C) == 4 && (w & 0x60) == 0x40 && (w & 0x780) == 0x200;

    /// <summary>RefTID_Is_1_2_5 (0x519a10): bionic 1/2/5.</summary>
    public static bool Is_1_2_5(ushort w) => (w & 2) != 0 && (w & 0x1C) == 4 && (w & 0x60) == 0x40 && (w & 0x780) == 0x280;

    /// <summary>RefTID_Is_3_1_13_4 (0x51dce0).</summary>
    public static bool Is_3_1_13_4(ushort w) =>
        (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 0x60) == 0x20 && (w & 0x780) == 0x680 && (w & 0xF800) == 0x2000;

    /// <summary>RefTID_Is_3_3_11_3 (0x51dd20).</summary>
    public static bool Is_3_3_11_3(ushort w) =>
        (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 0x60) == 0x60 && (w & 0x780) == 0x580 && (w & 0xF800) == 0x1800;

    /// <summary>RefTID_Is_3_3_11_7 (0x51dd60).</summary>
    public static bool Is_3_3_11_7(ushort w) =>
        (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 0x60) == 0x60 && (w & 0x780) == 0x580 && (w & 0xF800) == 0x3800;

    private static bool IsWeaponType(ushort w) =>
        (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 0x60) == 0x20 && (w & 0x780) == 0x300;

    /// <summary>RefItem_IsStaffWeaponType (0x42dd90): a weapon (3/1/6) of TID4 10, 11 or 15.</summary>
    public static bool IsStaffWeaponType(ushort w)
    {
        if (!IsWeaponType(w))
            return false;
        int nTID4 = w >> 11;
        return nTID4 == 15 || nTID4 == 11 || nTID4 == 10;
    }

    /// <summary>RefItem_IsSwordWeaponType (0x42dde0): a weapon (3/1/6) of TID4 2, 3, 7 or 8.</summary>
    public static bool IsSwordWeaponType(ushort w)
    {
        if (!IsWeaponType(w))
            return false;
        int nTID4 = w >> 11;
        return nTID4 == 2 || nTID4 == 3 || nTID4 == 7 || nTID4 == 8;
    }

    /// <summary>RefObj_TypeIdIsClass0C (0x42e260): not bionic, TID1 3 (an item).</summary>
    public static bool IsClass0C(ushort w) => (w & 2) == 0 && (w & 0x1C) == 0xC;

    private static uint SetBits(uint dw, uint dwValue, int nShift, uint dwMask) =>
        (dw & ~dwMask) | ((dwValue << nShift) & dwMask);

    /// <summary>
    /// RefObj_PackTypeID (0x42e1f0): six WORDs into the bit fields of one DWORD (bits 0-5: the
    /// first - 16, then 6-9, 10-14, 15-19, 20-25 and 26-31); the bits outside are kept.
    /// </summary>
    public static uint PackTypeID(uint dwPacked, ReadOnlySpan<ushort> values)
    {
        dwPacked = SetBits(dwPacked, (uint)values[0] - 16, 0, 0x3F);
        dwPacked = SetBits(dwPacked, values[1], 6, 0x3C0);
        dwPacked = SetBits(dwPacked, values[2], 10, 0x7C00);
        dwPacked = SetBits(dwPacked, values[3], 15, 0xF8000);
        dwPacked = SetBits(dwPacked, values[4], 20, 0x3F00000);
        dwPacked = SetBits(dwPacked, values[5], 26, 0xFC000000);
        return dwPacked;
    }
}
