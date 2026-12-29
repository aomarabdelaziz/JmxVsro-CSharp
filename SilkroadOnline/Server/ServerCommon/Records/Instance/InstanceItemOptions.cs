using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Records;

/// <summary>
/// _BindingOptionWithItem (CInstanceBindingOptionWithItem: ctor 0x530b80, dtor 0x530be0, slots 2 / 3
/// 0x521360 / 0x521380, table description 0x64fb00): a binding option (socket / advanced elixir)
/// of an item. Flags 0x5. The property names are the column names.
/// </summary>
public sealed class InstanceBindingOptionWithItem : DBRecord
{
    /// <summary>The table description: nItemDBID, bOptType, nSlot (key), the values group 2.</summary>
    public static readonly DBRecordDescription Table = new("_BindingOptionWithItem", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new InstanceBindingOptionWithItem(),
    [
        DBColumnDef.Int64("nItemDBID", 0),
        DBColumnDef.Byte("bOptType", 0),
        DBColumnDef.Byte("nSlot", 0),
        DBColumnDef.Int("nOptID", 2),
        DBColumnDef.Byte("nOptLvl", 2),
        DBColumnDef.Int("nOptValue", 2),
        DBColumnDef.Int("nParam1", 2),
        DBColumnDef.Int("nParam2", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceBindingOptionWithItem()
        : base(Table)
    {
    }

    /// <summary>nItemDBID (key): the ID64 of the item.</summary>
    public long nItemDBID { get => GetInt64(0); set => SetInt64(0, value); }
    /// <summary>bOptType (key): 1 socket, 2 advanced elixir.</summary>
    public byte bOptType { get => GetByte(1); set => SetByte(1, value); }
    /// <summary>nSlot (key).</summary>
    public byte nSlot { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>nOptID (group 2).</summary>
    public int nOptID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>nOptLvl (group 2).</summary>
    public byte nOptLvl { get => GetByte(4); set => SetByte(4, value); }
    /// <summary>nOptValue (group 2).</summary>
    public int nOptValue { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>nParam1 (group 2).</summary>
    public int nParam1 { get => GetInt32(6); set => SetInt32(6, value); }
    /// <summary>nParam2 (group 2).</summary>
    public int nParam2 { get => GetInt32(7); set => SetInt32(7, value); }

    /// <summary>0x521390: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        nItemDBID = 0;
        bOptType = 0;
        nSlot = 0;
        nOptID = 0;
        nOptLvl = 0;
        nOptValue = 0;
        nParam1 = 0;
        nParam2 = 0;
        ClearAllDirty();
    }

    /// <summary>0x5214b0: the columns through the setters of <paramref name="dest"/>.</summary>
    public override void CopyTo(DBRecord dest)
    {
        InstanceBindingOptionWithItem p = (InstanceBindingOptionWithItem)dest;
        CopyColumn(p, 0, 0);
        CopyColumn(p, 1, 0);
        CopyColumn(p, 2, 0);
        CopyColumn(p, 3, 2);
        CopyColumn(p, 4, 2);
        CopyColumn(p, 5, 2);
        CopyColumn(p, 6, 2);
        CopyColumn(p, 7, 2);
    }

    /// <summary>
    /// Slot 9 (0x5215f0): mode 3 the whole row; modes 1 and 4 the slot and one packed __int64 (low
    /// DWORD: the option id's low WORD | level &lt;&lt; 16; high DWORD: type 1 nParam1, type 2
    /// nOptValue; other types 0); other modes nothing.
    /// </summary>
    public void Write(ByteStream stream, int nMode)
    {
        if (nMode == 3)
        {
            stream.WriteInt64(nItemDBID).WriteByte(bOptType).WriteByte(nSlot)
                  .WriteDword((uint)nOptID).WriteByte(nOptLvl).WriteDword((uint)nOptValue)
                  .WriteDword((uint)nParam1).WriteDword((uint)nParam2);
            return;
        }
        if (nMode != 1 && nMode != 4)
            return;
        stream.WriteByte(nSlot);
        uint dwLow = 0;
        uint dwHigh = 0;
        if (bOptType == 1)
        {
            dwLow = (ushort)nOptID | ((uint)nOptLvl << 16);
            dwHigh = (uint)nParam1;
        }
        if (bOptType == 2)
        {
            dwLow = (ushort)nOptID | ((uint)nOptLvl << 16);
            dwHigh = (uint)nOptValue;
        }
        stream.WriteInt64((long)(((ulong)dwHigh << 32) | dwLow));
    }

    /// <summary>Slot 10 (0x521700): mode 3 reads the whole row (plain member writes).</summary>
    public void Read(ByteStream stream, int nMode)
    {
        if (nMode != 3)
            return;
        StoreInteger(0, stream.Read<long>());
        StoreInteger(1, stream.Read<byte>());
        StoreInteger(2, stream.Read<byte>());
        StoreInteger(3, stream.Read<int>());
        StoreInteger(4, stream.Read<byte>());
        StoreInteger(5, stream.Read<int>());
        StoreInteger(6, stream.Read<int>());
        StoreInteger(7, stream.Read<int>());
    }

    /// <summary>Slot 11 (0x524f10, shared).</summary>
    public byte GetOptType() => bOptType;
}

/// <summary>
/// The parts of a _RefRentItem row (<see cref="RefRentItem"/>) that
/// <see cref="InstanceRentItemInfo.SetFromPackedRentItem(in RentItemSource)"/> reads;
/// <see cref="PickedValue"/> is the value RefRentItem::PickValue (sub_6AD810) drew for this call.
/// </summary>
/// <param name="Flags">dwFlags (+8): bit 0 a period, bit 1 a meter.</param>
/// <param name="CanDelete">b04 (+4).</param>
/// <param name="CanRecharge">b05 (+5).</param>
/// <param name="PeriodBegin">ts0C (+C).</param>
/// <param name="PeriodEnd">ts1C (+1C).</param>
/// <param name="PickedValue">PickValue(): the meter minutes.</param>
public readonly record struct RentItemSource(uint Flags, byte CanDelete, byte CanRecharge, DBTimestamp PeriodBegin,
                                             DBTimestamp PeriodEnd, uint PickedValue);

/// <summary>
/// _RentItemInfo (CInstanceRentItemInfo: ctor 0x530c30, dtor 0x530c90, slots 2 / 3 0x521810 /
/// 0x521830, table description 0x650520): the rent (period / meter) of an item. Flags 0x5. The
/// property names are the column names.
/// </summary>
public sealed class InstanceRentItemInfo : DBRecord
{
    /// <summary>The table description: nItemDBID (key), the rest group 2.</summary>
    public static readonly DBRecordDescription Table = new("_RentItemInfo", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new InstanceRentItemInfo(),
    [
        DBColumnDef.Int64("nItemDBID", 0),
        DBColumnDef.Int("nRentType", 2),
        DBColumnDef.Short("nCanDelete", 2),
        DBColumnDef.Short("nCanRecharge", 2),
        DBColumnDef.Time("PeriodBeginTime", 2),
        DBColumnDef.Time("PeriodEndTime", 2),
        DBColumnDef.Time("MeterRateTime", 2),
        DBColumnDef.Short("nPackingState", 2),
        DBColumnDef.Int("nPackingTime", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceRentItemInfo()
        : base(Table)
    {
    }

    /// <summary>nItemDBID (key): the ID64 of the item.</summary>
    public long nItemDBID { get => GetInt64(0); set => SetInt64(0, value); }
    /// <summary>nRentType (group 2): bit 0 a period, bit 1 a meter.</summary>
    public int nRentType { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>nCanDelete (group 2).</summary>
    public short nCanDelete { get => GetInt16(2); set => SetInt16(2, value); }
    /// <summary>nCanRecharge (group 2).</summary>
    public short nCanRecharge { get => GetInt16(3); set => SetInt16(3, value); }
    /// <summary>PeriodBeginTime (group 2).</summary>
    public DBTimestamp PeriodBeginTime { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>PeriodEndTime (group 2).</summary>
    public DBTimestamp PeriodEndTime { get => GetTimestamp(5); set => SetTimestamp(5, value); }
    /// <summary>MeterRateTime (group 2).</summary>
    public DBTimestamp MeterRateTime { get => GetTimestamp(6); set => SetTimestamp(6, value); }
    /// <summary>nPackingState (group 2): 1 while the meter is packed (not running).</summary>
    public short nPackingState { get => GetInt16(7); set => SetInt16(7, value); }
    /// <summary>nPackingTime (group 2): the packed meter minutes.</summary>
    public int nPackingTime { get => GetInt32(8); set => SetInt32(8, value); }

    /// <summary>
    /// 0x5219c0: the values 0 through the setters, the three times 2000-01-01 00:00:00 (fractions
    /// kept, no dirty bit), then the dirty bits cleared.
    /// </summary>
    public override void InitData()
    {
        nItemDBID = 0;
        nRentType = 0;
        nCanDelete = 0;
        nCanRecharge = 0;
        StoreTime(4, InstanceRecordUtil.WithDate(GetTimestamp(4), 2000, 1, 1));
        StoreTime(5, InstanceRecordUtil.WithDate(GetTimestamp(5), 2000, 1, 1));
        StoreTime(6, InstanceRecordUtil.WithDate(GetTimestamp(6), 2000, 1, 1));
        nPackingState = 0;
        nPackingTime = 0;
        ClearAllDirty();
    }

    /// <summary>0x521b00: the columns through the setters of <paramref name="dest"/>.</summary>
    public override void CopyTo(DBRecord dest)
    {
        InstanceRentItemInfo p = (InstanceRentItemInfo)dest;
        CopyColumn(p, 0, 0);
        CopyColumn(p, 1, 2);
        CopyColumn(p, 2, 2);
        CopyColumn(p, 3, 2);
        p.PeriodBeginTime = PeriodBeginTime;
        p.PeriodEndTime = PeriodEndTime;
        p.MeterRateTime = MeterRateTime;
        CopyColumn(p, 7, 2);
        CopyColumn(p, 8, 2);
    }

    /// <summary>
    /// Slot 9 (0x521c70): modes 1 and 3 the rent type (DWORD), nCanDelete (WORD), for type bit 0
    /// the period begin and end as 32-bit local time values, for bit 1 nCanRecharge (WORD) and the
    /// remaining meter seconds (DWORD, at least 0; a packed meter its full time); mode 4 asserts;
    /// other modes nothing.
    /// </summary>
    public void Write(ByteStream stream, int nMode)
    {
        if (nMode != 1 && nMode != 3)
        {
            if (nMode == 4)
                ServerCommonDiagnostics.AssertFail("CInstanceRentItemInfo::Write: mode 4");
            return;
        }
        int nRentType = this.nRentType;
        stream.WriteDword((uint)nRentType).WriteWord((ushort)nCanDelete);
        if ((nRentType & 1) != 0)
        {
            int tBegin = InstanceRecordUtil.MkTime32(PeriodBeginTime);
            int tEnd = InstanceRecordUtil.MkTime32(PeriodEndTime);
            stream.WriteDword((uint)tBegin).WriteDword((uint)tEnd);
        }
        if ((nRentType & 2) != 0)
        {
            int nSeconds;
            if (nPackingState == 1)
                nSeconds = unchecked(nPackingTime * 60);
            else
                nSeconds = unchecked(InstanceRecordUtil.MkTime32(MeterRateTime) - InstanceRecordUtil.Now32());
            if (nSeconds < 0)
                nSeconds = 0;
            stream.WriteWord((ushort)nCanRecharge).WriteDword((uint)nSeconds);
        }
    }

    /// <summary>
    /// Slot 10 (0x521dd0): modes 1 and 3 read the rent type, skip a DWORD the writer does not
    /// write (as the original), read nCanDelete, skip the period times, read nCanRecharge and skip
    /// the meter seconds (plain member writes); mode 4 asserts.
    /// </summary>
    public void Read(ByteStream stream, int nMode)
    {
        if (nMode != 1 && nMode != 3)
        {
            if (nMode == 4)
                ServerCommonDiagnostics.AssertFail("CInstanceRentItemInfo::Read: mode 4");
            return;
        }
        StoreInteger(1, stream.Read<int>());
        stream.Skip(4);
        StoreInteger(2, stream.Read<short>());
        if ((nRentType & 1) != 0)
        {
            stream.Skip(4);
            stream.Skip(4);
        }
        if ((nRentType & 2) != 0)
        {
            StoreInteger(3, stream.Read<short>());
            stream.Skip(4);
        }
    }

    /// <summary>
    /// sub_85FCA0 with a _RefRentItem row: <see cref="RefRentItem.PickValue"/> is drawn once (it
    /// only draws when flag 2 is set, which is where the original calls it).
    /// </summary>
    public void SetFromPackedRentItem(RefRentItem rent) =>
        SetFromPackedRentItem(new RentItemSource(rent.Flags, rent.B04, rent.B05, rent.Ts0C, rent.Ts1C, rent.PickValue()));

    /// <summary>
    /// sub_85FCA0 (CInstanceItem::CreatePackedRentInfo): nRentType the row's flags, nCanDelete its
    /// b04; flag 1: the period from the row's two times; flag 2: nCanRecharge the row's b05,
    /// nPackingState 1 and nPackingTime the picked value. All through the setters (group 2).
    /// </summary>
    public void SetFromPackedRentItem(in RentItemSource rent)
    {
        nRentType = (int)rent.Flags;
        nCanDelete = rent.CanDelete;
        if ((nRentType & 1) != 0)
        {
            PeriodBeginTime = rent.PeriodBegin;
            PeriodEndTime = rent.PeriodEnd;
        }
        if ((nRentType & 2) != 0)
        {
            nCanRecharge = rent.CanRecharge;
            nPackingState = 1;
            nPackingTime = (int)rent.PickedValue;
        }
    }

    /// <summary>
    /// sub_85FDD0 (CInstanceItem::StartPackedRentMeter): nPackingState 0 (setter, group 2), then
    /// MeterRateTime the local time now plus nPackingTime minutes (stored without a setter,
    /// fraction 0).
    /// </summary>
    public void StartMeterFromPacking()
    {
        if (nPackingState != 0)
            nPackingState = 0;
        int tMeter = unchecked(InstanceRecordUtil.Now32() + nPackingTime * 60);
        StoreTime(6, InstanceRecordUtil.LocalTimestamp(tMeter));
    }

    // SetFromRentItem (sub_85FB80) and CheckPeriod (sub_845BA0 / GItem.cpp) are game server only
    // (#ifdef SR_GAMESERVER in ShardDB.cpp): SR_GameServer\Items\RentInfo.cs.
}
