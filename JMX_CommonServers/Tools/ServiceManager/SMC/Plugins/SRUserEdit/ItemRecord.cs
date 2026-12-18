using System.Buffers.Binary;
using System.Text;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// An item row of the item editors (editors 9, 10, 11 and 19 of 0x4007 / 0x8007): 0x143 packed
// bytes, read whole and sent back whole on an update or an add, so the record keeps its raw bytes
// and the properties read and write them in place:
//   +0 char[128] owner, +128 BYTE slot (0xFF: the gold row, whose ID is the amount),
//   +129 UINT64 ID, +137 DWORD RefItemID, +141 BYTE enhancement, +142 INT64 variance,
//   +150 DWORD count / durability, +154 char[64] creator, +218 BYTE magic count,
//   +219 12 x {DWORD id, LONG value}, +315 UINT64 serial.
public sealed class ItemRecord
{
    public const int Size = 0x143;
    public const int MagicSlots = 12;
    public const byte GoldSlot = 0xFF;

    public readonly byte[] Data;

    public ItemRecord() => Data = new byte[Size];

    private ItemRecord(byte[] data) => Data = data;

    public static ItemRecord Read(MassiveMsg msg) => new(msg.ReadBytes(Size));

    public ItemRecord Clone() => new((byte[])Data.Clone());

    private Span<byte> At(int nOffset) => Data.AsSpan(nOffset);

    public string Owner => Ansi.GetFixedString(Data.AsSpan(0, 128));

    // The owner's bytes up to the first NUL (strnlen of 128), sent as they came.
    public ReadOnlySpan<byte> OwnerBytes
    {
        get
        {
            int nLen = Data.AsSpan(0, 128).IndexOf((byte)0);
            return Data.AsSpan(0, nLen < 0 ? 128 : nLen);
        }
    }
    public void CopyOwner(ItemRecord from) => from.Data.AsSpan(0, 128).CopyTo(Data);

    public byte Slot { get => Data[128]; set => Data[128] = value; }
    public ulong Id { get => BinaryPrimitives.ReadUInt64LittleEndian(At(129)); set => BinaryPrimitives.WriteUInt64LittleEndian(At(129), value); }
    public uint RefItemId { get => BinaryPrimitives.ReadUInt32LittleEndian(At(137)); set => BinaryPrimitives.WriteUInt32LittleEndian(At(137), value); }
    public byte Enhancement { get => Data[141]; set => Data[141] = value; }
    public long Variance { get => BinaryPrimitives.ReadInt64LittleEndian(At(142)); set => BinaryPrimitives.WriteInt64LittleEndian(At(142), value); }
    public uint CountOrDurability { get => BinaryPrimitives.ReadUInt32LittleEndian(At(150)); set => BinaryPrimitives.WriteUInt32LittleEndian(At(150), value); }
    public string Creator => Ansi.GetFixedString(Data.AsSpan(154, 64));
    public byte MagicCount { get => Data[218]; set => Data[218] = value; }
    public ulong Serial { get => BinaryPrimitives.ReadUInt64LittleEndian(At(315)); set => BinaryPrimitives.WriteUInt64LittleEndian(At(315), value); }

    public MagicValue GetMagic(int nIndex) => new(BinaryPrimitives.ReadUInt32LittleEndian(At(219 + 8 * nIndex)),
                                                  BinaryPrimitives.ReadInt32LittleEndian(At(223 + 8 * nIndex)));

    public void SetMagic(int nIndex, MagicValue value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(At(219 + 8 * nIndex), value.Id);
        BinaryPrimitives.WriteInt32LittleEndian(At(223 + 8 * nIndex), value.Value);
    }

    // strcpy_s(creator, 17, text): the text (up to 16 bytes) and its terminator over the start
    // of the field; the rest of the field keeps its bytes.
    public void SetCreator(string text)
    {
        byte[] bytes = Ansi.Encoding.GetBytes(text);
        int nLen = Math.Min(bytes.Length, 16);
        bytes.AsSpan(0, nLen).CopyTo(At(154));
        Data[154 + nLen] = 0;
    }
}

// A magic option of an item (UserEditMagicOption): {DWORD id, LONG value}.
public readonly record struct MagicValue(uint Id, int Value);

// The storages of the item pages and their editors (GetUserEditItemEditor).
public enum ItemStorage
{
    Inventory,
    Avatar,
    Chest,
    GuildChest,
}

public static class ItemText
{
    public const byte OpDelete = 1, OpAdd = 2, OpUpdate = 3, OpGold = 4;

    public static byte Editor(ItemStorage storage)
    {
        switch (storage)
        {
            case ItemStorage.Inventory: return 9;
            case ItemStorage.Avatar: return 19;
            case ItemStorage.Chest: return 10;
            case ItemStorage.GuildChest: return 11;
            default:
                SmcLog.Write(33554433, $"QueryTarget is not valid!({(int)storage})");
                return 9;
        }
    }

    // The name of the item (the text of NameStrID128); equipment of Rarity 2 gets
    // "^2(RARE)^0". Empty when the item is unknown.
    public static string Name(uint dwRefItemId)
    {
        GameRefData? data = GameRefData.Instance;
        RefObjItem? item = data?.GetItem(dwRefItemId);
        if (data == null || item == null)
            return string.Empty;
        string name = data.GetText(item.NameStrId128);
        if (item.TypeId.IsEquip && item.Rarity == 2)
            name += "^2(RARE)^0";
        return name;
    }

    // The answer of an update: {BYTE executed} and, but for an add, {LONG result, BYTE}.
    public static bool ReadUpdate(MassiveMsg msg, byte byOperation)
    {
        if (msg.ReadByte() == 0)
        {
            SmcLog.Write(SmcLog.Fatal, "Failed To Execute Query");
            return false;
        }
        if (byOperation == OpAdd)
            return true;
        int nResult = msg.ReadInt32();
        msg.ReadByte();
        if (nResult == 1)
            return true;
        string error = "Unknown Error!";
        if (byOperation == OpGold)
        {
            if (nResult == -1)
                error = "Cannot Find Owner";
            else if (nResult == -2)
                error = "Failed To Update DB";
        }
        else
        {
            error = nResult switch
            {
                -1 => "Invalid Target Storage",
                -2 => "Cannot Find Owner",
                -3 => "Cannot Find Item",
                -4 => "Item Mismatch",
                -5 => "NOT Item",
                -6 => "Tried To Assign Magic Option To Non-Equipable Item",
                -7 => "Failed To Update DB",
                _ => error,
            };
        }
        SmcLog.Write(SmcLog.Fatal, $"Failed To Edit Item/Gold: [{nResult},{error}]");
        return false;
    }

    private static readonly string[] s_equipment =
    [
        "Helm", "Mail", "ShoulderGuard", "Gauntlet", "Pants", "Boots", "Weapon", "Shield/Ammo", "Extra", "Earring", "Necklace",
        "L-Ring", "R-Ring",
    ];

    // The slot type and number of a row.
    public static (string Type, string Number) DescribeSlot(byte bySlot, ItemStorage storage)
    {
        if (storage == ItemStorage.Inventory && bySlot < s_equipment.Length)
            return ("^8Equipment^0", $"^4{s_equipment[bySlot]}^0[{bySlot}]");
        string number = bySlot.ToString();
        if (storage == ItemStorage.Avatar)
            return ("^9Avatar Inventory^0", number);
        if (storage == ItemStorage.Inventory)
            return ("^9Inventory^0", number);
        return ("^8Chest^0", number);
    }

    // The description column: creator, option level, variance and magic option IDs.
    public static string Describe(ItemRecord record, RefObjItem? item)
    {
        StringBuilder text = new();
        string creator = record.Creator;
        if (creator.Length != 0)
            text.Append($"[ ^1Creator^0: {creator} ] ");
        if (item == null)
        {
            SmcLog.Write(SmcLog.Warning, "RefItem was not found!");
            return text.ToString();
        }
        if (item.TypeId.IsEquip && record.Enhancement != 0)
            text.Append($"[ ^1OptLvl^0: {record.Enhancement} ] ");
        if (record.Variance != 0)
            text.Append($"[ ^1Var^0: {record.Variance} ] ");
        if (record.MagicCount != 0)
        {
            text.Append("[ ^1MagOpt^0: ");
            for (int i = 0; i < record.MagicCount && i < ItemRecord.MagicSlots; ++i)
            {
                if (i != 0)
                    text.Append(", ");
                text.Append((ushort)record.GetMagic(i).Id);
            }
            text.Append(" ]");
        }
        return text.ToString();
    }
}

// The rows of an item page by slot (UserEditItemList) and their list (each row's Tag is its
// slot). Rows are drawn in the console's colours.
public sealed class ItemList(ListView list)
{
    private readonly SortedDictionary<byte, ItemRecord> _records = [];

    public ListView View => list;

    public void Clear()
    {
        list.Items.Clear();
        _records.Clear();
    }

    // {BYTE has row, record}... ended by a 0.
    public void Load(MassiveMsg msg, ItemStorage storage)
    {
        Clear();
        list.BeginUpdate();
        try
        {
            while (msg.ReadByte() != 0)
            {
                ItemRecord record = ItemRecord.Read(msg);
                _records.TryAdd(record.Slot, record);
                AppendRow(record, storage);
            }
        }
        finally
        {
            list.EndUpdate();
        }
    }

    private void AppendRow(ItemRecord record, ItemStorage storage)
    {
        ListViewItem row = new(record.Owner) { Tag = record.Slot };
        string[] cells = new string[list.Columns.Count];
        Array.Fill(cells, string.Empty);
        if (record.Slot == ItemRecord.GoldSlot)
        {
            cells[1] = "^9Gold^0";
            for (int nColumn = 2; nColumn <= 5; ++nColumn)
                cells[nColumn] = "-";
            cells[6] = ((long)record.Id).ToString();
            cells[7] = "-";
        }
        else
        {
            (string type, string number) = ItemText.DescribeSlot(record.Slot, storage);
            cells[1] = type;
            cells[2] = number;
            cells[3] = ((long)record.Id).ToString();
            cells[4] = ItemText.Name(record.RefItemId);
            RefObjItem? item = GameRefData.Instance?.GetItem(record.RefItemId);
            int nColumn = 5;
            if (storage == ItemStorage.GuildChest)
                cells[nColumn++] = item?.NameStrId128 ?? string.Empty;
            cells[nColumn++] = ((int)record.CountOrDurability).ToString();
            cells[nColumn++] = ((long)record.Serial).ToString();
            cells[nColumn] = ItemText.Describe(record, item);
        }
        for (int i = 1; i < cells.Length; ++i)
            row.SubItems.Add(cells[i]);
        list.Items.Add(row);
    }

    public ItemRecord? First => _records.Count == 0 ? null : _records.First().Value;

    public ItemRecord? Selected =>
        list.SelectedItems.Count != 0 && list.SelectedItems[0].Tag is byte bySlot ? _records.GetValueOrDefault(bySlot) : null;

    // The answer of an add: {LONG slot (negative: error), UINT64 ID, UINT64 serial}; the new row
    // is selected.
    public bool AddReply(MassiveMsg msg, ItemRecord record, ItemStorage storage)
    {
        int nSlot = msg.ReadInt32();
        record.Id = msg.ReadUInt64();
        record.Serial = msg.ReadUInt64();
        if (nSlot < 0)
        {
            string error = nSlot switch
            {
                -1 => "Invalid Target Storage",
                -2 => "Cannot Find Owner",
                -3 => "Inventory/Chest Is Full",
                -4 => "Unknown DB Error",
                -5 => "NOT Item",
                -6 => "Tried To Assign Magic Option To Non-Equipable Item",
                -7 => "Failed To Alloc New Item",
                -8 => "Failed To Update _Items",
                -9 => "Failed To Update _Inventory/_Chest",
                _ => "Unknown Error!",
            };
            SmcLog.Write(SmcLog.Fatal, $"Failed To Add Item: {error}");
            return false;
        }
        record.Slot = (byte)nSlot;
        _records.TryAdd(record.Slot, record);
        list.BeginUpdate();
        list.Items.Clear();
        foreach (ItemRecord row in _records.Values)
            AppendRow(row, storage);
        list.EndUpdate();
        foreach (ListViewItem row in list.Items)
        {
            if (row.Tag is byte bySlot && bySlot == record.Slot)
            {
                row.Selected = true;
                row.Focused = true;
                break;
            }
        }
        return true;
    }

    public void Remove(byte bySlot)
    {
        foreach (ListViewItem row in list.Items)
        {
            if (row.Tag is not byte byRowSlot || byRowSlot != bySlot)
                continue;
            _records.Remove(bySlot);
            list.Items.Remove(row);
            return;
        }
    }

    public void Replace(ItemRecord record, ItemStorage storage)
    {
        Remove(record.Slot);
        _records.TryAdd(record.Slot, record);
        AppendRow(record, storage);
    }
}
