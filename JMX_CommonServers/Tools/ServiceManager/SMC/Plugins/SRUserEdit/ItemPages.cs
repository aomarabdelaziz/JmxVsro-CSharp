using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// The base of "Char Item" and "Guild Item" (dialogs 107 and 114, 558 x 308): the rows of a
// storage queried by owner name (method 1) or by item serial (method 3), and the right-click
// menu that adds, removes or modifies an item or modifies the gold.
//   query  {0, editor, method, string name | INT64 serial}
//   update {1, editor, operation, string owner, ...}: add / update the whole record, gold the
//          UINT64 amount, delete the slot (and, for a character, the item and serial).
public abstract class ItemPage : EditPage
{
    protected readonly ComboBox _shards, _method;
    protected readonly TextBox _query;
    protected readonly Button _queryButton;
    protected readonly ItemList _items;
    private ushort _shard;
    private byte _operation;
    private ItemRecord _pending = new();

    protected ItemPage(SmcContext context, (string Text, int Width)[] columns) : base(context)
    {
        D.Label(this, "Shard", 7, 13, 24, 9);
        D.Label(this, "QueryString", 7, 29, 41, 9);
        _shards = D.Combo(this, 31, 11, 82, 84);
        _query = D.Edit(this, 49, 28, 94, 13);
        _queryButton = D.Button(this, "Query", 152, 29, 47, 13, (_, _) => OnQuery());
        ListView list = Lists.NewReport();
        _items = new ItemList(list);
        D.Button(this, "Clear", 202, 29, 47, 13, (_, _) =>
        {
            _items.Clear();
            EnableQuery(true);
        });
        PluginUtil.Anchor(D.Place(this, list, 7, 49, 544, 252));
        foreach ((string text, int nWidth) in columns)
            list.Columns.Add(text, nWidth, text == "Description" ? HorizontalAlignment.Left : HorizontalAlignment.Center);
        list.Enabled = false;
        EditUi.ColorList(list);
        EditUi.OnRightClick(list, OnContextMenu);
        _method = CreateMethodCombo();
        FillShards(_shards, 0);
    }

    protected abstract ComboBox CreateMethodCombo();
    protected abstract ItemStorage Storage { get; }
    // The editor of a gold request (the chest for a character, the guild chest for a guild).
    protected abstract ItemStorage GoldStorage { get; }
    protected abstract string OwnerKind { get; }   // "character" / "guild"
    protected abstract string QueryKind { get; }   // "CharName" / "GuildName"
    protected abstract string GoldText { get; }

    protected virtual void EnableQuery(bool bEnable)
    {
        Enable(bEnable, _queryButton, _query, _shards, _method);
        _items.View.Enabled = !bEnable;
    }

    public void ResetControls() => EnableQuery(true);

    public void Destroy()
    {
        _shard = 0;
        _items.Clear();
    }

    public void OnQueryReply(MassiveMsg msg)
    {
        _items.Load(msg, Storage);
        EnableQuery(false);
    }

    public void OnUpdateReply(MassiveMsg msg)
    {
        if (!ItemText.ReadUpdate(msg, _operation))
            return;
        if (_operation == ItemText.OpDelete)
            _items.Remove(_pending.Slot);
        else if (_operation is ItemText.OpGold or ItemText.OpUpdate)
            _items.Replace(_pending, Storage);
        else if (_operation == ItemText.OpAdd && !_items.AddReply(msg, _pending.Clone(), Storage))
            return;
        _operation = 0;
    }

    private void OnQuery()
    {
        _shard = (ushort)ComboData(_shards);
        if (_shard == 0)
        {
            Warning("please select shard");
            return;
        }
        bool bBySerial = ComboData(_method) != 0;
        string query = _query.Text;
        long serial = 0;
        if (bBySerial)
        {
            if (!EditNumber.Int64(query, out serial))
            {
                Warning("ItemSerial must be numeric");
                return;
            }
        }
        else if (query.Length == 0)
        {
            Warning($"please type {OwnerKind} name");
            return;
        }
        else if (EditMsg.ByteLength(query) > 32)
        {
            Warning($"{OwnerKind} name is under 32 bytes");
            return;
        }
        Msg? msg = NewRequest(0, ItemText.Editor(Storage), bBySerial ? (byte)3 : (byte)1);
        if (msg == null)
            return;
        if (bBySerial)
            msg.WriteInt64(serial);
        else
            msg.WriteString(query);
        Net.SendMsg(msg);
        EnableQuery(false);
    }

    // AllocUserEditItemRequest.
    private Msg? NewRequest(byte byOperation, byte byEditor, byte byMethod)
    {
        CertShard? shard = Arch.FindShard(_shard);
        if (shard == null)
        {
            Warning("Cannot find shard information");
            return null;
        }
        Msg msg = EditMsg.New(shard, byOperation, byEditor);
        msg.WriteByte(byMethod);
        return msg;
    }

    private void OnContextMenu()
    {
        ItemRecord? item = _items.Selected;
        ItemRecord? selected = item?.Clone();
        bool bGold = item != null && item.Slot == ItemRecord.GoldSlot;
        List<(string, bool, Action)> menu = [("Add New Item", !bGold, AddItem)];
        if (selected != null)
        {
            menu.Add(("Remove Selected Item", !bGold, () => UpdateItem(selected, ItemText.OpDelete)));
            menu.Add(("Modify Selected Item", true, () => UpdateItem(selected, bGold ? ItemText.OpGold : ItemText.OpUpdate)));
        }
        EditUi.ShowMenu(this, [.. menu]);
    }

    private void AddItem()
    {
        if (ComboData(_method) != 0)
        {
            Warning($"Adding an Item is only available when [query by {QueryKind}]");
            return;
        }
        ItemRecord? first = _items.First;
        if (first == null)
        {
            Warning("Cannot add item, database mismatch! Ask system manager");
            return;
        }
        ItemRecord item = new();
        item.CopyOwner(first);
        using ItemChooseDialog choose = new();
        if (choose.ShowDialog(this) != DialogResult.OK)
            return;
        item.RefItemId = choose.ItemId;
        UpdateItem(item, ItemText.OpAdd);
    }

    private void UpdateItem(ItemRecord item, byte byOperation)
    {
        bool bGold = byOperation == ItemText.OpGold;
        ItemRecord updated = item.Clone();
        if (bGold)
        {
            using ChestGoldDialog dialog = new((long)item.Id);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            updated.Id = (ulong)dialog.Gold;
        }
        else if (byOperation is ItemText.OpUpdate or ItemText.OpAdd)
        {
            using ItemEditDialog dialog = new(item);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            updated = dialog.Item;
        }
        else if (item.Slot == ItemRecord.GoldSlot)
        {
            Warning(GoldText);
            return;
        }
        else if (!Confirm("CAUTION: Are you want to delete this item permanantly?", "Item delete"))
        {
            return;
        }

        byte byEditor = ItemText.Editor(bGold ? GoldStorage : Storage);
        Msg? msg = NewRequest(1, byEditor, byOperation);
        if (msg == null)
            return;
        msg.WriteRawString(item.OwnerBytes);
        if (bGold)
            msg.WriteUInt64(updated.Id);
        else if (byOperation is ItemText.OpUpdate or ItemText.OpAdd)
            msg.WriteBytes(updated.Data);
        else
            WriteDelete(msg, item);
        _pending = updated;
        _operation = byOperation;
        Net.SendMsg(msg);
    }

    // The rest of a delete request after the slot.
    protected abstract void WriteDelete(Msg msg, ItemRecord item);
}

// "Char Item": the inventory (with the equipment), the avatar inventory or the chest of a
// character (editors 9, 19, 10).
public sealed class CharItemPage : ItemPage
{
    private readonly ComboBox _target;

    public CharItemPage(SmcContext context) : base(context,
    [
        ("Owner", 100), ("SlotType", 60), ("Slot", 95), ("ItemID", 45), ("ItemName", 100), ("Cnt / Dur", 60),
        ("Serial", 110), ("Description", 500),
    ])
    {
        D.Label(this, "Method", 243, 13, 24, 9);
        _target = D.Combo(this, 150, 11, 81, 145);
        RLabel("Target", 119, 13, 28, 9);
        AddComboItem(_target, "Equip&Inventory", (int)ItemStorage.Inventory);
        AddComboItem(_target, "Avatar Inventory", (int)ItemStorage.Avatar);
        AddComboItem(_target, "Chest", (int)ItemStorage.Chest);
        _target.SelectedIndex = 0;
        // "BatchProcess..." and "ForEvent" of the template are hidden and have no handler.
    }

    protected override ComboBox CreateMethodCombo()
    {
        ComboBox method = D.Combo(this, 270, 11, 69, 145);
        AddComboItem(method, "By CharName", 0);
        AddComboItem(method, "By ItemSerial", 1);
        method.SelectedIndex = 0;
        return method;
    }

    protected override ItemStorage Storage => (ItemStorage)ComboData(_target);
    protected override ItemStorage GoldStorage => ItemStorage.Chest;
    protected override string OwnerKind => "character";
    protected override string QueryKind => "CharName";
    protected override string GoldText => "Gold in chest cannot be removed!";

    protected override void EnableQuery(bool bEnable)
    {
        base.EnableQuery(bEnable);
        // The target is checked after the base (the template's order: query, name, shard,
        // target, method).
        if (_target != null)
            _target.Enabled = bEnable;
    }

    protected override void WriteDelete(Msg msg, ItemRecord item)
    {
        msg.WriteByte(item.Slot);
        msg.WriteUInt32(item.RefItemId);
        msg.WriteUInt64(item.Serial);
    }
}

// "Guild Item": the guild chest (editor 11).
public sealed class GuildItemPage : ItemPage
{
    public GuildItemPage(SmcContext context) : base(context,
    [
        ("Owner", 100), ("SlotType", 60), ("Slot", 95), ("ItemID", 45), ("ItemName", 100), ("ItemCode", 100),
        ("Cnt / Dur", 60), ("Serial", 110), ("Description", 500),
    ])
    {
        D.Label(this, "Method", 121, 13, 24, 9);
    }

    protected override ComboBox CreateMethodCombo()
    {
        ComboBox method = D.Combo(this, 148, 11, 69, 145);
        AddComboItem(method, "By GuildName", 0);
        AddComboItem(method, "By ItemSerial", 1);
        method.SelectedIndex = 0;
        return method;
    }

    protected override ItemStorage Storage => ItemStorage.GuildChest;
    protected override ItemStorage GoldStorage => ItemStorage.GuildChest;
    protected override string OwnerKind => "guild";
    protected override string QueryKind => "GuildName";
    protected override string GoldText => "Gold in guild chest cannot be removed!";

    protected override void WriteDelete(Msg msg, ItemRecord item) => msg.WriteByte(item.Slot);
}
