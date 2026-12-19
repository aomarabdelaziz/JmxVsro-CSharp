using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// CInstanceObj (RTC 0x7815c4, ctor 0x520ad0, dtor 0x520b80): base of the object records
/// (character, item, structure) with the reference object of the row and the slots 9 / 10.
/// </summary>
/// <remarks>
/// The original's +1C member (m_dw1C) has no known use and is not kept. Records are plain objects
/// (the original pools them per table).
/// </remarks>
public abstract class InstanceObj : DBRecord
{
    /// <summary>A record of the given description.</summary>
    protected InstanceObj(DBRecordDescription description)
        : base(description)
    {
    }

    /// <summary>m_pRefObj (+18): the reference object of the row, set by <see cref="ResolveRefObj"/>.</summary>
    public RefObjCommon? RefObj { get; set; }

    /// <summary>0x520b30: the reference object forgotten, the dirty bits cleared.</summary>
    public override void InitData()
    {
        RefObj = null;
        ClearAllDirty();
    }

    /// <summary>Slot 9: looks the reference object up (asserts when it is already set).</summary>
    public abstract void ResolveRefObj(ReferenceData refData);

    /// <summary>Slot 10: writes the object to a stream; <paramref name="nMode"/> selects the layout.</summary>
    public abstract void Write(ByteStream stream, int nMode);

    /// <summary>
    /// The shared body of the ResolveRefObj slots (0x521320, 0x525460): asserts when the reference
    /// object is already set, then <see cref="ReferenceData.FindRefObj"/>.
    /// </summary>
    protected void ResolveRefObjOf(ReferenceData refData, int nRefObjID)
    {
        if (RefObj != null)
            ServerCommonDiagnostics.AssertFail("CInstanceObj::ResolveRefObj: already resolved");
        RefObj = refData.FindRefObj(nRefObjID);
    }

    /// <summary>sub_489470: the ID of the reference object (a missing one asserts; 0 here).</summary>
    public uint GetRefObjID()
    {
        if (RefObj == null)
            ServerCommonDiagnostics.AssertFail("CInstanceObj::GetRefObjID: no reference object");
        return (uint)(RefObj?.ID ?? 0);
    }

    /// <summary>sub_42F7E0: the TypeID of the reference object (a missing one asserts; 0 here).</summary>
    public ushort GetTypeID()
    {
        if (RefObj == null)
            ServerCommonDiagnostics.AssertFail("CInstanceObj::GetTypeID: no reference object");
        return RefObj?.TypeID ?? 0;
    }
}

/// <summary>
/// CInstanceChar (RTC 0x7815d8, ctor 0x520bd0, dtor 0x520c30): base of the character records
/// (PC, COS, siege fortress structures and objects).
/// </summary>
public abstract class InstanceChar : InstanceObj
{
    /// <summary>A record of the given description.</summary>
    protected InstanceChar(DBRecordDescription description)
        : base(description)
    {
    }

    /// <summary>Slot 11: the name.</summary>
    public abstract string GetName();

    /// <summary>Slot 12: the level.</summary>
    public abstract byte GetLevel();

    /// <summary>Slot 13 (0x520c80): ExpToGive of the reference character (0 without one).</summary>
    public virtual int GetRefObjDword250() => RefObj is RefObjChar refChar ? refChar.ExpToGive : 0;

    /// <summary>Slot 14.</summary>
    public abstract int GetHP();

    /// <summary>Slot 15.</summary>
    public abstract int GetMP();

    /// <summary>Slot 16.</summary>
    public abstract void SetHP(int nHP);

    /// <summary>Slot 17.</summary>
    public abstract void SetMP(int nMP);

    /// <summary>0x5235c0 (shared): Lvl of the reference character (0 when the reference object is not a character).</summary>
    protected byte RefCharLevel() => RefObj is RefObjChar refChar ? refChar.Lvl : (byte)0;

    /// <summary>0x525430 (shared): the code name of the reference object (asserts without one).</summary>
    protected string RefCodeName()
    {
        if (RefObj == null)
            ServerCommonDiagnostics.AssertFail("CInstanceChar::GetName: no reference object");
        return RefObj?.CodeName128 ?? string.Empty;
    }
}

/// <summary>
/// CInstanceSlot (RTC 0x781614, ctor 0x5321f0, dtor 0x532250): base of the slot records
/// (inventories, chests). The slot number is the only column (cell 0, group 2); the tables have
/// flags 0x4 (no DBTABLE_UPDATE), so the original writes the member directly.
/// </summary>
public abstract class InstanceSlot : DBRecord
{
    /// <summary>A record of the given description.</summary>
    protected InstanceSlot(DBRecordDescription description)
        : base(description)
    {
    }

    /// <summary>Slot (group 2; a plain member write: the table cannot be updated).</summary>
    public byte Slot { get => GetByte(0); set => StoreInteger(0, value); }

    /// <summary>Slot 9 (0x5237c0, shared).</summary>
    public virtual byte GetSlot() => Slot;

    /// <summary>0x523780 (shared): Slot 0, the dirty bits cleared.</summary>
    public override void InitData()
    {
        Slot = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// The free helpers of InstanceRecords.h / ShardDB.cpp: TypeID tests, timestamp helpers and the
/// CDateTime arithmetic (local time, 32-bit time values) the records use.
/// </summary>
public static class InstanceRecordUtil
{
    /// <summary>0x4a1f10: TypeID 1-2-3-3 (character, NPC, COS, TypeID4 3).</summary>
    public static bool IsCOSTypeID4_3(ushort wTypeID) =>
        (wTypeID & 2) != 0 && (wTypeID & 0x1C) == 4 && (wTypeID & 0x60) == 0x40 && (wTypeID & 0x780) == 0x180 &&
        (wTypeID & 0xF800) == 0x1800;

    /// <summary>0x61b690: TypeID 1-2-3-3 or 1-2-3-4.</summary>
    public static bool IsCOSTypeID4_3or4(ushort wTypeID)
    {
        if ((wTypeID & 2) == 0 || (wTypeID & 0x1C) != 4 || (wTypeID & 0x60) != 0x40 || (wTypeID & 0x780) != 0x180)
            return false;
        int nTypeID4 = wTypeID >> 11;
        return nTypeID4 == 3 || nTypeID4 == 4;
    }

    /// <summary>
    /// InstanceItem_IsTypeID (0x61b770 and the other item tests): TypeID1 3 (item), not bionic,
    /// the given TypeID2 and, when not -1, TypeID3 / TypeID4.
    /// </summary>
    public static bool IsItemTypeID(ushort wTypeID, int nTypeID2, int nTypeID3 = -1, int nTypeID4 = -1) =>
        (wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0xC && ((wTypeID >> 5) & 3) == nTypeID2 &&
        (nTypeID3 < 0 || ((wTypeID >> 7) & 0xF) == nTypeID3) && (nTypeID4 < 0 || (wTypeID >> 11) == nTypeID4);

    /// <summary>0x61b840: item 3-3-5 except TypeID4 1.</summary>
    public static bool IsItemTypeID_3_3_5_Not1(ushort wTypeID) => IsItemTypeID(wTypeID, 3, 5) && (wTypeID >> 11) != 1;

    /// <summary>InstanceRecord_SetDate: year, month and day set, hour .. second 0, the fraction kept.</summary>
    public static DBTimestamp WithDate(in DBTimestamp ts, int nYear, int nMonth, int nDay) =>
        ts with { Year = (short)nYear, Month = (ushort)nMonth, Day = (ushort)nDay, Hour = 0, Minute = 0, Second = 0 };

    /// <summary>sub_862DF0 (InstanceRecord_TimeDiffers): year .. second differ (the fraction is not compared).</summary>
    public static bool TimeDiffers(in DBTimestamp a, in DBTimestamp b) => !a.SameSecond(b);

    /// <summary>CDateTime::GetCurrent (_time32): the current 32-bit time value.</summary>
    public static int Now32() => unchecked((int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    /// <summary>
    /// CDateTime(year, month, day, hour, min, sec).GetTime() of the 2011 framework (_mktime32 of
    /// local time; the parts are normalised as mktime does): -1 outside 1970 .. 2038.
    /// </summary>
    public static int MkTime32(int nYear, int nMonth, int nDay, int nHour, int nMinute, int nSecond)
    {
        if (nYear < 1 || nYear > 9998)
            return -1;
        DateTime local;
        try
        {
            local = new DateTime(nYear, 1, 1).AddMonths(nMonth - 1).AddDays(nDay - 1).AddHours(nHour).AddMinutes(nMinute)
                                              .AddSeconds(nSecond);
        }
        catch (ArgumentOutOfRangeException)
        {
            return -1;
        }
        long nTime = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUnixTimeSeconds();
        return nTime < 0 || nTime > int.MaxValue ? -1 : (int)nTime;
    }

    /// <summary>CDateTime(ts).GetTime(): the 32-bit time value of a timestamp (local time).</summary>
    public static int MkTime32(in DBTimestamp ts) => MkTime32(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second);

    /// <summary>The local time parts of a 32-bit time value as a timestamp, fraction 0 (OpenMarket_ToTimestamp).</summary>
    public static DBTimestamp LocalTimestamp(int nTime) =>
        DBTimestamps.OfLocal(DateTimeOffset.FromUnixTimeSeconds(nTime).LocalDateTime);
}
