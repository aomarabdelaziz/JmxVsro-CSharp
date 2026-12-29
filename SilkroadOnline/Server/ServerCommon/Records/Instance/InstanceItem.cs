using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Records;

/// <summary>
/// _ITEMS (CInstanceItem: ctor 0x52f7a0, dtor 0x52f820, slots 2 / 3 0x521eb0 / 0x521ed0, table
/// description 0x635ee0): an item, with its rent info and binding options (not columns: the
/// records of _RentItemInfo / _BindingOptionWithItem the loader attaches). Flags 0x5.
/// </summary>
public sealed class InstanceItem : InstanceObj
{
    /// <summary>The number of magic parameter columns (MagParam1 .. MagParam12).</summary>
    public const int MagParamCount = 12;

    private const int MagParamFirst = 7;

    /// <summary>The table description (20 columns, key ID64).</summary>
    public static readonly DBRecordDescription Table = new("_ITEMS", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceItem(),
    [
        DBColumnDef.Int64("ID64", 0),
        DBColumnDef.Int("RefItemID", 1),
        DBColumnDef.Byte("OptLevel", 3),
        DBColumnDef.Int64("Variance", 4),
        DBColumnDef.Int("Data", 2),
        DBColumnDef.String("CreaterName", 1),
        DBColumnDef.Byte("MagParamNum", 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 1), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 2), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 3), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 4), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 5), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 6), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 7), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 8), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 9), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 10), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 11), 5),
        DBColumnDef.Int64(DBColumnDef.Indexed("MagParam", 12), 5),
        DBColumnDef.Int64("Serial64", 1),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceItem()
        : base(Table)
    {
    }

    /// <summary>ID64 (key).</summary>
    public long ID64 { get => GetInt64(0); set => SetInt64(0, value); }
    /// <summary>RefItemID (group 1).</summary>
    public int RefItemID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>OptLevel (group 3).</summary>
    public byte OptLevel { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>Variance (group 4).</summary>
    public long Variance { get => GetInt64(3); set => SetInt64(3, value); }
    /// <summary>Data (group 2).</summary>
    public int Data { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>CreaterName (group 1).</summary>
    public string CreaterName { get => GetString(5); set => SetString(5, value); }
    /// <summary>MagParamNum (group 5).</summary>
    public byte MagParamNum { get => GetByte(6); set => SetByte(6, value); }
    /// <summary>Serial64 (group 1).</summary>
    public long Serial64 { get => GetInt64(19); set => SetInt64(19, value); }

    /// <summary>MagParam[nIndex] (MagParam1 .. MagParam12, nIndex 0 .. 11).</summary>
    public long GetMagParam(int nIndex) => GetInt64(MagParamFirst + nIndex);

    /// <summary>sub_42ECB0: MagParam[nIndex] through its setter (group 5); an index from 12 on asserts and changes nothing.</summary>
    public void SetMagParam(int nIndex, long value)
    {
        if ((uint)nIndex >= MagParamCount)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceItem::SetMagParam: index " + nIndex);
            return;
        }
        SetInteger(MagParamFirst + nIndex, value, 5);
    }

    /// <summary>m_mapBindingOptions (+C8): the binding options by type (std::map, ordered by type).</summary>
    public SortedDictionary<byte, List<InstanceBindingOptionWithItem?>> BindingOptions { get; } = [];

    /// <summary>m_pRentItemInfo (+D4): the rent info, null without one.</summary>
    public InstanceRentItemInfo? RentItemInfo { get; set; }

    /// <summary>
    /// 0x521fa0: the columns except the magic parameters through the setters (CreaterName cleared
    /// directly), the rent info forgotten (not freed), then <see cref="InstanceObj.InitData"/>. The
    /// binding options are kept.
    /// </summary>
    public override void InitData()
    {
        ID64 = 0;
        RefItemID = 0;
        OptLevel = 0;
        Variance = 0;
        Data = 0;
        StoreText(5, string.Empty);
        MagParamNum = 0;
        Serial64 = 0;
        RentItemInfo = null;
        base.InitData();
    }

    /// <summary>
    /// 0x5220c0: the reference object and the columns through the setters of
    /// <paramref name="dest"/> (its ID64 becomes 0; at most 12 magic parameters), then copies of
    /// the rent info and of the binding options, new records of their tables.
    /// </summary>
    /// <remarks>
    /// The original takes the table of the rent info / option from its static description
    /// (m_pTable); here it is the record's <see cref="DBRecord.Owner"/>.
    /// </remarks>
    public override void CopyTo(DBRecord dest)
    {
        InstanceItem p = (InstanceItem)dest;
        if (RefObj == null)
            ServerCommonDiagnostics.AssertFail("CInstanceItem::CopyTo: no reference object");
        p.RefObj = RefObj;
        p.ID64 = 0;
        CopyColumn(p, 1, 1);
        CopyColumn(p, 2, 3);
        CopyColumn(p, 3, 4);
        CopyColumn(p, 4, 2);
        p.CreaterName = CreaterName;
        byte byCount = MagParamNum > MagParamCount ? (byte)MagParamCount : MagParamNum;
        p.MagParamNum = byCount;
        for (int i = 0; i < byCount; ++i)
            p.SetMagParam(i, GetMagParam(i));
        CopyColumn(p, 19, 1);

        InstanceRentItemInfo? rentInfo = RentItemInfo;
        if (rentInfo?.Owner is { } rentTable)
        {
            DBRecord copy = rentTable.CreateRecord();
            rentInfo.CopyTo(copy);
            p.RentItemInfo = (InstanceRentItemInfo)copy;
        }
        else
        {
            p.RentItemInfo = null;
        }

        foreach ((byte byType, List<InstanceBindingOptionWithItem?> options) in BindingOptions)
        {
            foreach (InstanceBindingOptionWithItem? option in options)
            {
                if (option?.Owner is not { } optionTable)
                {
                    ServerCommonDiagnostics.AssertFail("CInstanceItem::CopyTo: binding option without a table");
                    continue;
                }
                DBRecord copy = optionTable.CreateRecord();
                option.CopyTo(copy);
                p.AddBindingOption(byType, (InstanceBindingOptionWithItem)copy);
            }
        }
    }

    /// <summary>0x521320 (shared): the reference object of RefItemID.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, RefItemID);

    /// <summary>
    /// 0x522490: the rent info (modes 1 and 4), RefItemID, then mode 1 / 4 the client layout of the
    /// item type, mode 2 the short form, mode 3 every column. Modes other than 3 need the
    /// reference object (assert and <see cref="ByteStreamException"/> without one).
    /// </summary>
    public override void Write(ByteStream stream, int nMode)
    {
        if (nMode != 3 && RefObj == null)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceItem::Write: no reference object");
            throw new ByteStreamException("CInstanceItem::Write: no reference object");
        }
        WriteRentItemInfo(stream, nMode);
        stream.WriteDword((uint)RefItemID);
        ushort wTypeID = nMode == 3 ? (ushort)0 : RefObj!.TypeID;
        if (nMode == 1 || nMode == 4)
        {
            bool bBionic = (wTypeID & 2) != 0;
            if (!bBionic)
            {
                if (InstanceRecordUtil.IsItemTypeID_3_3_5_Not1(wTypeID))
                {
                    stream.WriteDword((uint)Data);
                    return;
                }
                if (InstanceRecordUtil.IsItemTypeID(wTypeID, 3))
                {
                    stream.WriteWord((ushort)Data);
                    if (InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 8))
                        stream.WriteString(CreaterName);
                    else if (InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 14, 2))
                        WriteMagParams(stream);
                    else if (InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 11, 2) || InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 11, 1))
                        stream.WriteByte(OptLevel);
                    return;
                }
                if (InstanceRecordUtil.IsItemTypeID(wTypeID, 2))
                {
                    if (InstanceRecordUtil.IsItemTypeID(wTypeID, 2, 2))
                        stream.WriteDword((uint)Data);
                    return;
                }
            }
            if (InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 9))
            {
                stream.WriteString(CreaterName);
                return;
            }
            stream.WriteByte(OptLevel).WriteInt64(Variance);
            uint dwData;
            if (InstanceRecordUtil.IsItemTypeID(wTypeID, 1, 14))
            {
                // Data is an expiry time: the remaining seconds, bit 31 set when there is one.
                bool bExpiry = Data != 0;
                int nSpan = 0;
                int tNow = InstanceRecordUtil.Now32();
                if (tNow < Data)
                    nSpan = Data - tNow;
                dwData = ((uint)nSpan & 0x7FFFFFFF) | ((bExpiry ? 1u : 0u) << 31);
            }
            else
            {
                dwData = (uint)Data;
            }
            stream.WriteDword(dwData);
            WriteMagParams(stream);
            if (!bBionic && InstanceRecordUtil.IsItemTypeID(wTypeID, 1))
                WriteBindingOptions(stream, nMode);
        }
        else if (nMode == 2)
        {
            if (InstanceRecordUtil.IsItemTypeID(wTypeID, 1))
            {
                byte byValue = 0;
                SumBindingOptionValues(ref byValue);
                byValue = (byte)(byValue + OptLevel);
                stream.WriteByte(byValue);
            }
            else if (InstanceRecordUtil.IsItemTypeID_3_3_5_Not1(wTypeID))
            {
                stream.WriteDword((uint)Data);
            }
            else if (InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 8) || InstanceRecordUtil.IsItemTypeID(wTypeID, 3, 9))
            {
                stream.WriteString(CreaterName);
            }
        }
        else if (nMode == 3)
        {
            stream.WriteByte(OptLevel).WriteInt64(Variance).WriteDword((uint)Data)
                  .WriteString(CreaterName).WriteInt64(Serial64);
            WriteMagParams(stream);
        }
    }

    /// <summary>
    /// Slot 11 (0x522930): mode 3 reads what <see cref="Write"/> mode 3 wrote (plain member writes:
    /// RefItemID, OptLevel, Variance, Data, CreaterName, Serial64, MagParamNum and at most 12
    /// parameters, the rest skipped), then resolves the reference object. A count the data cannot
    /// hold sets MagParamNum 0, consumes the stream, asserts and throws.
    /// </summary>
    public void Read(ByteStream stream, int nMode, ReferenceData refData)
    {
        if (nMode != 3)
            return;
        StoreInteger(1, stream.Read<int>());
        StoreInteger(2, stream.Read<byte>());
        StoreInteger(3, stream.Read<long>());
        StoreInteger(4, stream.Read<int>());
        stream.ReadString16(out string createrName);
        StoreText(5, createrName);
        StoreInteger(19, stream.Read<long>());
        StoreInteger(6, stream.Read<byte>());
        int nDeclared = MagParamNum;
        if (nDeclared * sizeof(long) > stream.Remaining)
        {
            StoreInteger(6, 0);
            stream.ReadPos = stream.WritePos;
            ServerCommonDiagnostics.AssertFail("CInstanceItem::Read: MagParamNum " + nDeclared);
            throw new ByteStreamException("CInstanceItem::Read: MagParamNum " + nDeclared);
        }
        if (MagParamNum > MagParamCount)
            StoreInteger(6, MagParamCount);
        for (int i = 0; i < MagParamNum; ++i)
            StoreInteger(MagParamFirst + i, stream.Read<long>());
        if (nDeclared > MagParamNum)
            stream.Skip((nDeclared - MagParamNum) * sizeof(long));
        ResolveRefObj(refData);
    }

    /// <summary>0x6377b0: appends the option to the list of its type (null asserts).</summary>
    public void AddBindingOption(byte byType, InstanceBindingOptionWithItem? option)
    {
        if (option == null)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceItem::AddBindingOption: no option");
            return;
        }
        if (!BindingOptions.TryGetValue(byType, out List<InstanceBindingOptionWithItem?>? options))
            BindingOptions.Add(byType, options = []);
        options.Add(option);
    }

    /// <summary>
    /// 0x637770: the rent info. Mode 1: a DWORD 0 without rent info or rent bits, else the rent
    /// info (mode 1); mode 4: a DWORD 0, or an assert (nothing written) with rent info.
    /// </summary>
    public void WriteRentItemInfo(ByteStream stream, int nMode)
    {
        if (nMode == 1)
        {
            // CSOItem::ReadRentInfo stops after the flags if neither rent bit is set.
            if (RentItemInfo == null || (RentItemInfo.nRentType & 3) == 0)
                stream.WriteDword(0);
            else
                RentItemInfo.Write(stream, 1);
        }
        else if (nMode == 4)
        {
            if (RentItemInfo != null)
                ServerCommonDiagnostics.AssertFail("CInstanceItem::WriteRentItemInfo: rent item in mode 4");
            else
                stream.WriteDword(0);
        }
    }

    /// <summary>0x637900: adds the option values of type 2 to bySum (sets it to 0 when there is none).</summary>
    private void SumBindingOptionValues(ref byte bySum)
    {
        if (!BindingOptions.TryGetValue(2, out List<InstanceBindingOptionWithItem?>? options) || options.Count == 0)
        {
            bySum = 0;
            return;
        }
        foreach (InstanceBindingOptionWithItem? option in options)
            bySum = (byte)(bySum + (byte)option!.nOptValue);
    }

    /// <summary>
    /// 0x637980: for the types 1 and 2 the type, the count (BYTE; more than 255 asserts and throws)
    /// and the options (<see cref="InstanceBindingOptionWithItem.Write"/>).
    /// </summary>
    public void WriteBindingOptions(ByteStream stream, int nMode)
    {
        for (byte byType = 1; byType < 3; ++byType)
        {
            stream.WriteByte(byType);
            if (!BindingOptions.TryGetValue(byType, out List<InstanceBindingOptionWithItem?>? options) || options.Count == 0)
            {
                stream.WriteByte(0);
                continue;
            }
            if (options.Count > 0xFF)
            {
                ServerCommonDiagnostics.AssertFail("CInstanceItem::WriteBindingOptions: " + options.Count + " options");
                throw new ByteStreamException("CInstanceItem::WriteBindingOptions: too many options");
            }
            stream.WriteByte((byte)options.Count);
            foreach (InstanceBindingOptionWithItem? option in options)
                option!.Write(stream, nMode);
        }
    }

    /// <summary>MagParamNum (at most 12; more asserts) and the magic parameters (inline in Write).</summary>
    private void WriteMagParams(ByteStream stream)
    {
        if (MagParamNum > MagParamCount)
            ServerCommonDiagnostics.AssertFail("CInstanceItem::WriteMagParams: MagParamNum " + MagParamNum);
        byte byParams = MagParamNum > MagParamCount ? (byte)MagParamCount : MagParamNum;
        stream.WriteByte(byParams);
        for (int i = 0; i < byParams; ++i)
            stream.WriteInt64(GetMagParam(i));
    }

    // -- rent info and binding options (ShardDB.cpp, 0x8459B0 .. 0x846460 of SR_GameServer) ---

    /// <summary>sub_8459B0: the rent info back to its table and null; nothing without rent info or its table.</summary>
    public void ReleaseRentInfo()
    {
        InstanceRentItemInfo? info = RentItemInfo;
        if (info?.Owner is not { } table)
            return;
        table.FreeRecord(info);
        RentItemInfo = null;
    }

    /// <summary>0x8459E0: the rent info becomes the item's when it has none and the info's nItemDBID is ID64. 1; else 0.</summary>
    public byte AttachRentInfo(InstanceRentItemInfo rentInfo)
    {
        if (RentItemInfo != null)
            return 0;
        if (ID64 != rentInfo.nItemDBID)
            return 0;
        RentItemInfo = rentInfo;
        return 1;
    }

    /// <summary>
    /// sub_845E50: every option of every list back to its table (null in the list; an option
    /// without its table asserts and stays), each list emptied, then the map.
    /// </summary>
    public void ReleaseBindingOptions()
    {
        if (BindingOptions.Count == 0)
            return;
        foreach (List<InstanceBindingOptionWithItem?> options in BindingOptions.Values)
        {
            if (options.Count == 0)
                continue;
            for (int i = 0; i < options.Count; ++i)
            {
                InstanceBindingOptionWithItem? option = options[i];
                if (option == null)
                    continue;
                if (option.Owner is { } table)
                {
                    table.FreeRecord(option);
                    options[i] = null;
                }
                else
                {
                    ServerCommonDiagnostics.AssertFail("CInstanceItem::ReleaseBindingOptions: option without a table");
                }
            }
            options.Clear();
        }
        BindingOptions.Clear();
    }

    /// <summary>sub_845A10: nItemDBID of the rent info (setter, key group: no dirty bit). Without rent info an assert and 0, else 1.</summary>
    public byte SetRentItemDBID(long nItemDBID)
    {
        if (RentItemInfo == null)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceItem::SetRentItemDBID: no rent info");
            return 0;
        }
        RentItemInfo.nItemDBID = nItemDBID;
        return 1;
    }

    /// <summary>
    /// sub_845A60 (CGItem::IsSameRent): true when this item has rent info, the other exists and has
    /// the same rent type; type bit 0: the same period and nCanDelete; bit 1: the same
    /// MeterRateTime, nCanRecharge and nCanDelete (the other's nCanDelete read once, first).
    /// </summary>
    public bool IsSameRent(InstanceItem? other)
    {
        InstanceRentItemInfo? info = RentItemInfo;
        if (info == null || other == null)
            return false;
        int nRentType = GetRentType();
        if (nRentType != other.GetRentType())
            return false;
        ushort wCanDelete = (ushort)other.GetRentCanDelete();
        if ((nRentType & 1) != 0)
        {
            other.GetRentPeriod(out DBTimestamp tBegin, out DBTimestamp tEnd);
            if (InstanceRecordUtil.TimeDiffers(tBegin, info.PeriodBeginTime) || InstanceRecordUtil.TimeDiffers(tEnd, info.PeriodEndTime) ||
                (ushort)info.nCanDelete != wCanDelete)
            {
                return false;
            }
        }
        if ((nRentType & 2) != 0)
        {
            if (InstanceRecordUtil.TimeDiffers(other.GetRentMeterRateTime(), info.MeterRateTime) ||
                info.nCanRecharge != other.GetRentCanRecharge() || (ushort)info.nCanDelete != wCanDelete)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>sub_845B70: nItemDBID of the rent info, 0 without one.</summary>
    public long GetRentItemDBID() => RentItemInfo?.nItemDBID ?? 0;

    /// <summary>sub_845B90: nRentType of the rent info, 0 without one.</summary>
    public int GetRentType() => RentItemInfo?.nRentType ?? 0;

    /// <summary>sub_845BC0: PeriodBeginTime and PeriodEndTime; 2000-01-01 00:00:00 for both without rent info.</summary>
    public void GetRentPeriod(out DBTimestamp begin, out DBTimestamp end)
    {
        if (RentItemInfo == null)
        {
            // The original leaves the fractions as they were.
            begin = DBTimestamps.Of(2000, 1, 1);
            end = DBTimestamps.Of(2000, 1, 1);
            return;
        }
        begin = RentItemInfo.PeriodBeginTime;
        end = RentItemInfo.PeriodEndTime;
    }

    /// <summary>sub_845C50: MeterRateTime; 2000-01-01 00:00:00 without rent info (the original's fraction is uninitialised; 0 here).</summary>
    public DBTimestamp GetRentMeterRateTime() => RentItemInfo?.MeterRateTime ?? DBTimestamps.Of(2000, 1, 1);

    /// <summary>sub_845CC0: nCanDelete, 0 without rent info.</summary>
    public short GetRentCanDelete() => RentItemInfo?.nCanDelete ?? 0;

    /// <summary>sub_845CE0: nCanRecharge, 0 without rent info.</summary>
    public short GetRentCanRecharge() => RentItemInfo?.nCanRecharge ?? 0;

    /// <summary>sub_845E00: nPackingState and nPackingTime (no null check, as the original). Returns nPackingTime.</summary>
    public int GetRentPacking(out short nState, out int nTime)
    {
        InstanceRentItemInfo info = RentItemInfo!;
        nState = info.nPackingState;
        nTime = info.nPackingTime;
        return nTime;
    }

    /// <summary>
    /// sub_845D80 (CRefDropData::AddAssignedItemDrop): a new record of <paramref name="rentTable"/>
    /// (InitData, <see cref="InstanceRentItemInfo.SetFromPackedRentItem(RefRentItem)"/>, nItemDBID
    /// the item's ID64) becomes the item's rent info (an existing one is replaced without being
    /// freed). 1; 0 (asserted) without the table or the row.
    /// </summary>
    public byte CreatePackedRentInfo(DBTable? rentTable, RefRentItem? rent)
    {
        if (rentTable == null || rent == null)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceItem::CreatePackedRentInfo: no table or row");
            return 0;
        }
        return CreatePackedRentInfo(rentTable, info => info.SetFromPackedRentItem(rent));
    }

    /// <summary>
    /// <see cref="CreatePackedRentInfo(DBTable?, RefRentItem?)"/> with the row's values given
    /// directly (the PickValue draw already made).
    /// </summary>
    public byte CreatePackedRentInfo(DBTable? rentTable, RentItemSource? rent)
    {
        if (rentTable == null || rent == null)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceItem::CreatePackedRentInfo: no table or row");
            return 0;
        }
        RentItemSource source = rent.Value;
        return CreatePackedRentInfo(rentTable, info => info.SetFromPackedRentItem(source));
    }

    private byte CreatePackedRentInfo(DBTable rentTable, Action<InstanceRentItemInfo> setFromRow)
    {
        if (rentTable.CreateRecord() is not InstanceRentItemInfo info)
            return 0;
        info.InitData();
        setFromRow(info);
        info.nItemDBID = ID64;
        RentItemInfo = info;
        return 1;
    }

    /// <summary>sub_845E30 (a dropped item): a packed rent info (nPackingState 1) starts its meter.</summary>
    public void StartPackedRentMeter()
    {
        InstanceRentItemInfo? info = RentItemInfo;
        if (info != null && info.nPackingState == 1)
            info.StartMeterFromPacking();
    }

    /// <summary>sub_8461A0: the options of the type, null without them.</summary>
    public List<InstanceBindingOptionWithItem?>? FindBindingOptions(byte byType) =>
        BindingOptions.TryGetValue(byType, out List<InstanceBindingOptionWithItem?>? options) ? options : null;

    /// <summary>sub_8460F0: the first type 1 option of the slot, null without the list or the option.</summary>
    public InstanceBindingOptionWithItem? FindBindingOption(byte bySlot)
    {
        if (!BindingOptions.TryGetValue(1, out List<InstanceBindingOptionWithItem?>? options))
            return null;
        foreach (InstanceBindingOptionWithItem? option in options)
        {
            if (option!.nSlot == bySlot)
                return option;
        }
        return null;
    }

    /// <summary>
    /// sub_846460 (AQ_StorageUpdater): nItemDBID of every binding option through its setter (key
    /// group: no dirty bit). The options are not null-checked.
    /// </summary>
    public void SetBindingOptionsDBID(long nItemDBID)
    {
        foreach (List<InstanceBindingOptionWithItem?> options in BindingOptions.Values)
        {
            if (options.Count == 0)
                continue;
            foreach (InstanceBindingOptionWithItem? option in options)
                option!.nItemDBID = nItemDBID;
        }
    }

    // Game server only (#ifdef SR_GAMESERVER in ShardDB.cpp), ported in SR_GameServer: CreateRentInfo
    // (Items\RentInfo.cs), CheckRentPeriod (sub_845BA0: InventoryItem.GetRentState calls the rent
    // info's CheckPeriod, 1 without one), CopyColumns (sub_4F8FF0), GetMagParamNumChecked
    // (InventoryItem.Stats.cs), InitVariance (sub_6BEA80).
}
