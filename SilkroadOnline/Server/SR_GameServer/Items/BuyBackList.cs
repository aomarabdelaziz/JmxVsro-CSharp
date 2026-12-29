using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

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
}

/// <summary>
/// CBuyBackList (InstanceItem.h:122, CGObjPC +0x2008): the items a player can buy back, at most
/// <see cref="MaxItems"/>; the oldest goes first.
/// </summary>
/// <remarks>
/// The list is filled by the sale to an NPC (CGShop::SellItem, Shop.Sell.cs). Not ported yet: its
/// write / read in the character data (CBuyBackList::Write / Read, InstanceItem.cpp:174, slots
/// 291 / 292), so the list does not follow a player who changes server.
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
