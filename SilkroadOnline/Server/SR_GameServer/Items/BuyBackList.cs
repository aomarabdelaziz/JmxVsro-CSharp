using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// CBuyBackItem (BuyBackItem.h, 0xE8 bytes): an item a player sold to an NPC: the copy of its
/// record, the price it can be bought back for (+D8) and the value the storage update carries (+E0).
/// </summary>
public sealed class BuyBackItem
{
    /// <summary>The copy of the sold item's record (the CInstanceItem base).</summary>
    public InstanceItem Record { get; } = new();
    /// <summary>+D8 m_nPrice.</summary>
    public long Price;
    /// <summary>+E0 m_nValue.</summary>
    public long Value;

    /// <summary>CBuyBackItem::CBuyBackItem (sub_42A3F0): InitData of the record, the price 0.</summary>
    public BuyBackItem() => Record.InitData();

    /// <summary>
    /// CBuyBackItem::Init (sub_42A5C0, InstanceItem.cpp:23): false (asserted) for no item, an
    /// expendable (3-3) without a count, no reference ID or a negative price; otherwise the price,
    /// the value and a copy of the record (an expendable gets the count as its Data).
    /// </summary>
    public bool Init(InstanceItem? item, short nCount, long nPrice, long nValue)
    {
        if (item == null)
        {
            Diagnostics.AssertFail("CBuyBackItem::Init: no item");
            return false;
        }
        if (item.RefObj == null)
            Diagnostics.AssertFail("CBuyBackItem::Init: no reference");
        bool bExpendable = item.RefObj != null && RefTypeID.Is(item.RefObj.TypeID, 0, 3, 3);
        if (bExpendable && nCount <= 0)
        {
            Diagnostics.AssertFail("CBuyBackItem::Init: no count");
            return false;
        }
        if (item.RefItemID == 0 || nPrice < 0)
        {
            Diagnostics.AssertFail("CBuyBackItem::Init: no reference ID or negative price");
            return false;
        }
        Price = nPrice;
        Value = nValue;
        item.CopyTo(Record);
        if (bExpendable)
            Record.Data = nCount;
        return true;
    }

    /// <summary>
    /// CBuyBackItem::WriteToMsg (InstanceItem.cpp:53): the price and the value (QWORDs), then the
    /// record (mode 3) and its binding options (mode 3) through a stream on the message.
    /// </summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt64(unchecked((ulong)Price)).WriteUInt64(unchecked((ulong)Value));
        ByteStream stream = new(StreamCapacity);
        Record.Write(stream, 3);
        Record.WriteBindingOptions(stream, 3);
        msg.WriteBytes(stream.Data);
    }

    /// <summary>
    /// CBuyBackItem::ReadFromMsg (sub_42A730): the price, the value, the record (mode 3), then per
    /// binding option type (1, 2) a type byte that is skipped, the count and each option (mode 3,
    /// no dirty bit) added to the record.
    /// </summary>
    public void ReadFromMsg(Msg msg, ReferenceData refData)
    {
        Price = unchecked((long)msg.ReadUInt64());
        Value = unchecked((long)msg.ReadUInt64());
        byte[] data = msg.UnreadSpan.ToArray();
        ByteStream stream = new(data, data.Length);
        Record.Read(stream, 3, refData);
        for (byte byType = 1; byType < 3; ++byType)
        {
            stream.Skip(1);
            byte byCount = stream.Read<byte>();
            for (byte i = 0; i < byCount; ++i)
            {
                InstanceBindingOptionWithItem option = new();
                option.InitData();
                option.Read(stream, 3);
                option.ClearAllDirty();
                Record.AddBindingOption(option.bOptType, option);
            }
        }
        msg.ReadPos += stream.ReadPos;
    }

    // One item in mode 3 with its binding options stays far below this.
    private const int StreamCapacity = 4096;
}

/// <summary>
/// CBuyBackList (InstanceItem.h:122, CGObjPC +0x2008): the items a player can buy back, at most
/// <see cref="MaxItems"/>; the oldest goes first.
/// </summary>
/// <remarks>
/// The list is filled by the sale to an NPC (CGShop::SellItem, Shop.Sell.cs) and follows a player
/// who changes server in the move state (<see cref="Write"/> / <see cref="Read"/>, CGObjPC slots
/// 292 / 291).
/// </remarks>
public sealed class BuyBackList
{
    /// <summary>MAX_ITEMS.</summary>
    public const int MaxItems = 5;
    /// <summary>The operation of the storage update of a buy back.</summary>
    public const byte OpBuyBack = StorageOp.BuyBack;
    /// <summary>The gold reason of a buy back (ChangeGold 0x23).</summary>
    public const int GoldReasonBuyBack = 0x23;

    private readonly List<BuyBackItem> _items = [];

    /// <summary>The items (oldest first).</summary>
    public IReadOnlyList<BuyBackItem> Items => _items;

    /// <summary>CBuyBackList::Write (InstanceItem.cpp:174): the count (more than 5 asserts) and each item.</summary>
    public void Write(Msg msg)
    {
        if (_items.Count > MaxItems)
            Diagnostics.AssertFail("CBuyBackList::Write: " + _items.Count + " items");
        msg.WriteByte(unchecked((byte)_items.Count));
        foreach (BuyBackItem item in _items)
            item.WriteToMsg(msg);
    }

    /// <summary>
    /// CBuyBackList::Read (sub_42AA80): a list that is not empty asserts; the count, then each item
    /// (CBuyBackList::ReadItem, sub_42ADE0: more than 5 asserts).
    /// </summary>
    public void Read(Msg msg, ReferenceData refData)
    {
        if (_items.Count != 0)
            Diagnostics.AssertFail("CBuyBackList::Read: the list is not empty");
        for (int nCount = msg.ReadByte(); nCount > 0; --nCount)
        {
            if (_items.Count > MaxItems)
                Diagnostics.AssertFail("CBuyBackList::ReadItem: " + _items.Count + " items");
            BuyBackItem item = new();
            item.ReadFromMsg(msg, refData);
            _items.Add(item);
        }
    }

    /// <summary>CBuyBackList::Clear (sub_42A9E0).</summary>
    public void Clear() => _items.Clear();

    /// <summary>
    /// CBuyBackList::Add (sub_42AF00): keeps the sold item (count, price, value); a full list drops
    /// its oldest item. The new count, 0xFF when the item was refused.
    /// </summary>
    public byte Add(InstanceItem? item, long nPrice, short nCount, long nValue)
    {
        BuyBackItem entry = new();
        if (!entry.Init(item, nCount, nPrice, nValue))
            return 0xFF;
        if (_items.Count == MaxItems)
            _items.RemoveAt(0);
        _items.Add(entry);
        return (byte)_items.Count;
    }

    /// <summary>
    /// CBuyBackList::BuyBack (sub_42AAE0, InstanceItem.cpp:117): the item of the index byte (none:
    /// 0x18D3; a negative price: 2; more than the gold: 0x180F) goes to the first empty bag slot
    /// (none: 0x1807) as a new item of a copy of its record (0x1842 when it does not become one),
    /// the price is paid (reason 0x23, 0x304E kind 1 with 1) and the entry leaves the list; the
    /// storage update 0x22 (index, value, the stock count of an expendable else 1, serial) goes to
    /// the database and is logged: 1. A job that is not posted takes the item out again: 0x1811.
    /// </summary>
    public ushort BuyBack(Game game, PlayerCharacter pc, Msg msg)
    {
        byte byIndex = msg.ReadByte();
        if (byIndex >= _items.Count)
            return 0x18D3;
        BuyBackItem entry = _items[byIndex];
        if (entry.Price < 0)
            return 2;
        if (pc.Record.RemainGold < entry.Price)
            return 0x180F;
        ItemStorage inventory = pc.Inventory;
        byte bySlot = inventory.FindFirstEmptySlot(PlayerCharacter.FirstBagSlot);
        if (bySlot == 0xFF)
            return 0x1807;
        InstanceItem source = game.NewItemRecord();
        entry.Record.CopyTo(source);
        source.RefObj = null;
        InventoryItem? item = InventoryItem.Create(source, game.Services.RefData);
        if (item == null)
            return 0x1842;

        StorageUpdate update = new()
        {
            Slot = bySlot,
            PC = pc,
            Operation = OpBuyBack,
            PC2 = pc,
            Index = byIndex,
            Value = entry.Value,
        };
        update.Count = item.IsExpendable ? item.StockCount : (ushort)1;
        update.ItemSerial = item.Record.Serial64;
        inventory.SetItem(bySlot, item);
        pc.OffsetGold(game.Services.Log, -entry.Price, GoldReasonBuyBack, 1, 1);
        _items.RemoveAt(byIndex);

        if (game.PostStorageUpdate(pc, update) == StorageError.Ok)
        {
            game.Services.Log.LogStorageUpdate(update);
            return 1;
        }
        update.Operation = StorageOp.None;
        inventory.RemoveItemByUpdate(update, 1);
        return 0x1811;
    }
}
