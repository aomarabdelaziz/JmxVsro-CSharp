using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// An item in a storage (CGItem, GItem.cpp): its <c>_Items</c> record, which also holds its
/// binding options and rent info. The kinds of item with more data derive from it:
/// <see cref="CosSummonerItem"/> and <see cref="StorageItem"/>.
/// </summary>
/// <remarks>
/// Deviation: the original makes every item of a storage a game object with its own game ID
/// (CGObjFactory::CreateItem, added to the game). An item in a storage is only ever named by its
/// slot, so the port keeps it as this small object; an item that enters the world (a drop) becomes
/// a game object when the drops come (Phase 4). This saves a game ID and an object per item of
/// every player.
/// </remarks>
public class InventoryItem
{
    /// <summary>An item of the record (its reference object resolved).</summary>
    protected InventoryItem(InstanceItem record) => Record = record;

    /// <summary>The item record (CGItem +m_pRecord).</summary>
    public InstanceItem Record { get; }
    /// <summary>The reference item (the record's reference object).</summary>
    public RefObjItem? RefItem => Record.RefObj as RefObjItem;
    /// <summary>The TypeID of the reference item.</summary>
    public ushort TypeID => Record.RefObj?.TypeID ?? 0;
    /// <summary>The ID64 of the record (CGItem::GetID64).</summary>
    public long ID64 => Record.ID64;

    /// <summary>An expendable (TypeID 3-3).</summary>
    public bool IsExpendable => RefTypeID.Is(TypeID, 0, 3, 3);
    /// <summary>Gold (TypeID 3-3-5-0).</summary>
    public bool IsGold => RefTypeID.Is(TypeID, 0, 3, 3, 5, 0);

    /// <summary>The stack count of an expendable (the WORD of Data).</summary>
    public ushort StockCount
    {
        get => unchecked((ushort)Record.Data);
        set => Record.Data = value;
    }

    /// <summary>The largest stack of the reference item (MaxStack).</summary>
    public int MaxStack => RefItem?.MaxStack ?? 0;

    /// <summary>
    /// CGObjFactory::CreateItem (sub_489730) for a storage: the item of the record, of the class of
    /// its TypeID (3-2-1 a COS summoner, 3-2-3 a storage item, any other a plain item). Null when
    /// the reference object is unknown (logged as in the original).
    /// </summary>
    public static InventoryItem? Create(InstanceItem record, ReferenceData refData)
    {
        if (record.RefObj == null)
            record.ResolveRefObj(refData);
        if (record.RefObj == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"someone about to create unknown object [reference id: {record.RefItemID}]");
            return null;
        }
        ushort wTypeID = record.RefObj.TypeID;
        if (RefTypeID.Is(wTypeID, 0, 3, 2, 1))
            return new CosSummonerItem(record);
        if (RefTypeID.Is(wTypeID, 0, 3, 2, 3))
            return new StorageItem(record);
        return new InventoryItem(record);
    }

    /// <summary>
    /// CGItem::TakeBindingOptions (sub_492480): the options of the list that belong to the item
    /// (nItemDBID is its ID64) move to the record. An option without a type is logged.
    /// </summary>
    public void TakeBindingOptions(List<InstanceBindingOptionWithItem> options)
    {
        long nID64 = ID64;
        int nKept = 0;
        for (int i = 0; i < options.Count; ++i)
        {
            InstanceBindingOptionWithItem option = options[i];
            if (option.nItemDBID != nID64)
            {
                options[nKept++] = option;
                continue;
            }
            byte byType = option.bOptType;
            if (byType == 0)
            {
                Diagnostics.AssertFail("CGItem::TakeBindingOptions: no type");
                Diagnostics.Log(LogFlags.Fatal, "Invalid bind option type value is used!! (0)");
            }
            Record.AddBindingOption(byType, option);
        }
        options.RemoveRange(nKept, options.Count - nKept);
    }

    /// <summary>
    /// CGItem::WriteToStream (slot 294) for an item in a storage: mode 1 (the owner's own data)
    /// and 4 the full record, mode 2 (the spawn data of the owner) the short form.
    /// </summary>
    public virtual void Write(ByteStream stream, int nMode) => Record.Write(stream, nMode);
}

/// <summary>
/// A COS summoner (CGItemCOSSummoner, GItemCOSSummoner.cpp; TypeID 3-2-1): the item that calls a
/// pet or a transport, with the data of its COS (the item's Data is the COS ID).
/// </summary>
public sealed class CosSummonerItem : InventoryItem
{
    internal CosSummonerItem(InstanceItem record) : base(record)
    {
    }

    /// <summary>+m_CharData: the COS of the item and its records, null without one.</summary>
    public CosData? Cos { get; set; }

    /// <summary>The COS ID the item holds (its Data).</summary>
    public int CosID => Record.Data;

    /// <summary>
    /// CGItemCOSSummoner::GetSummonState (0x492B50): 4 for a COS not alive (bit 0 clear), 2 for one
    /// called (bit 1 set), else 3.
    /// </summary>
    public static byte GetSummonState(byte byState)
    {
        if ((byState & 1) == 0)
            return 4;
        if ((byState & 2) != 0)
            return 2;
        return 3;
    }

    /// <summary>A silk pet (TypeID 1-2-3-4).</summary>
    public static bool IsSilkPet(ushort wTypeID) => RefTypeID.Is(wTypeID, 1, 1, 2, 3, 4);

    /// <summary>COS_GetRemainingRentSeconds: the seconds from now (local time) to the rent end of the COS.</summary>
    public static long RemainingRentSeconds(InstanceCOS cos, DateTime localNow)
    {
        DBTimestamp end = cos.RentEndTime;
        DateTime timeEnd;
        try
        {
            timeEnd = new DateTime(end.Year, end.Month, end.Day, end.Hour, end.Minute, end.Second, DateTimeKind.Local);
        }
        catch (ArgumentOutOfRangeException)
        {
            return 0;
        }
        return (long)Math.Floor((timeEnd - localNow).TotalSeconds);
    }

    /// <summary>
    /// CGItemCOSSummoner::WriteToStream (0x492D40): the item, then for modes 1 and 4 the COS: 1
    /// without one, else its summon state, reference ID, the name (a transport of TypeID4 3; a silk
    /// pet adds its rent seconds, 0 .. 0x7FFFFFFF) and its timed jobs (category, job ID, seconds
    /// left; category 5 adds Data1 and the BYTE of Data2).
    /// </summary>
    public override void Write(ByteStream stream, int nMode)
    {
        base.Write(stream, nMode);
        if (nMode != 1 && nMode != 4)
            return;
        InstanceCOS? cos = Cos?.Record;
        if (cos == null)
        {
            stream.WriteByte(1);
            return;
        }
        if (cos.RefObj == null)
            Diagnostics.AssertFail("CGItemCOSSummoner::WriteToStream: no reference object");
        stream.WriteByte(GetSummonState(cos.State)).WriteDword(unchecked((uint)(cos.RefObj?.ID ?? 0)));
        ushort wTypeID = cos.RefObj?.TypeID ?? 0;
        DateTime now = DateTime.Now;
        if (InstanceRecordUtil.IsCOSTypeID4_3(wTypeID))
        {
            stream.WriteString(cos.CharName);
        }
        else if (IsSilkPet(wTypeID))
        {
            stream.WriteString(cos.CharName);
            long nSeconds = Math.Clamp(RemainingRentSeconds(cos, now), 0, 0x7FFFFFFF);
            stream.WriteDword((uint)nSeconds);
        }
        List<InstanceTimedJobForPet> jobs = Cos!.TimedJobs;
        stream.WriteByte(unchecked((byte)jobs.Count));
        int tNow = InstanceRecordUtil.Now32();
        foreach (InstanceTimedJobForPet job in jobs)
        {
            stream.WriteByte(job.Category).WriteDword(unchecked((uint)job.JobID))
                  .WriteDword(unchecked((uint)(job.TimeToKeep - tNow)));
            if (job.Category == 5)
                stream.WriteDword(unchecked((uint)job.Data1)).WriteByte(unchecked((byte)job.Data2));
        }
    }
}

/// <summary>
/// A storage item (CGItemStorage, GItemStorage.cpp; TypeID 3-2-3, the magic cube): an item with
/// a storage of its own, loaded from the linked storage of the character data.
/// </summary>
public sealed class StorageItem : InventoryItem
{
    internal StorageItem(InstanceItem record) : base(record)
    {
    }

    /// <summary>+m_Storage: the storage of the item, null until it is loaded.</summary>
    public ItemStorage? Storage { get; private set; }

    /// <summary>
    /// CGItemStorage::CountStoredItems (sub_4A2CF0): -1 while the storage is not loaded, else the
    /// stack counts of its items that have a database ID (CGMagicCubeStorageOP slot 20).
    /// </summary>
    public int CountStoredItems() => Storage?.CountStackedItems(bInDB: true) ?? -1;

    /// <summary>
    /// PCDATA_ITEM_ENTRY::Apply (sub_4A3080): the storage of the item (its row limit is Params[8] of
    /// the reference item) takes the loaded items (type 6). More items than the limit asserts and fails.
    /// </summary>
    public bool LoadStorage(LinkedStorageData data, ReferenceData refData, StorageOwner owner)
    {
        int nRowLimit = RefItem?.Params[8].Param ?? 0;
        if (nRowLimit < data.Slots.Count)
        {
            Diagnostics.AssertFail("PCDATA_ITEM_ENTRY::Apply: too many items");
            return false;
        }
        ItemStorage storage = new(StorageType.LinkedStorage);
        if (!storage.Load(nRowLimit, nRowLimit, data.Items, data.Slots, null, null, refData, owner))
            return false;
        Storage = storage;
        return true;
    }

    /// <summary>CGItemStorage::WriteToStream (0x4A2C40): the item, then for mode 1 the stored count.</summary>
    public override void Write(ByteStream stream, int nMode)
    {
        base.Write(stream, nMode);
        if (nMode == 1)
            stream.WriteDword(unchecked((uint)CountStoredItems()));
    }
}
