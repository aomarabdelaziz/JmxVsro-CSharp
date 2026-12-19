using System.Buffers.Binary;
using System.Text;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The item edits of CCharDataEditor (9 inventory, 10 chest, 11 guild chest, 19 avatar
/// inventory; ReadItemEdit in CharDataEditor.cpp): {BYTE operation (<see cref="ItemOp"/>), owner
/// name}, then per operation 1 {BYTE slot [, DWORD RefItemID, QWORD serial]}, 2 / 3 {item row},
/// 4 {QWORD gold}. Other operations fail without a result.
/// </summary>
public sealed partial class CharDataEditor
{
    /// <summary>The size of the item row of an item edit (CDE_ITEM).</summary>
    public const int ItemRowSize = 0x143;
    /// <summary>The magic parameters of an item row.</summary>
    public const int MagParamCount = 12;

    /// <summary>
    /// CDE_ITEM (0x143 bytes, CMsg_ReadStruct323_Either 0x48c460): the item row of an item edit,
    /// the layout of the _GetInventoryItem rows of the data selector.
    /// </summary>
    public sealed class ItemRow
    {
        /// <summary>+00 szOwner[0x80]: the character or guild name (raw).</summary>
        public byte[] Owner { get; } = new byte[0x80];
        /// <summary>+80 bySlot.</summary>
        public byte Slot { get; set; }
        /// <summary>+81 qwItemID.</summary>
        public ulong ItemID { get; set; }
        /// <summary>+89 dwRefItemID.</summary>
        public uint RefItemID { get; set; }
        /// <summary>+8D byOptLevel.</summary>
        public byte OptLevel { get; set; }
        /// <summary>+8E qwVariance.</summary>
        public ulong Variance { get; set; }
        /// <summary>+96 dwData.</summary>
        public uint Data { get; set; }
        /// <summary>+9A szCreaterName[0x40] (raw).</summary>
        public byte[] CreaterName { get; } = new byte[0x40];
        /// <summary>+DA byMagParamNum.</summary>
        public byte MagParamNum { get; set; }
        /// <summary>+DB aqwMagParam[12].</summary>
        public ulong[] MagParams { get; } = new ulong[MagParamCount];
        /// <summary>+13B qwSerial.</summary>
        public ulong Serial { get; set; }

        /// <summary>The owner up to its terminator.</summary>
        public string OwnerText => Ansi.GetFixedString(Owner);
        /// <summary>The creator up to its terminator.</summary>
        public string CreaterText => Ansi.GetFixedString(CreaterName);

        /// <summary>The row from its 0x143 bytes.</summary>
        public static ItemRow Parse(ReadOnlySpan<byte> raw)
        {
            ItemRow row = new();
            raw[..0x80].CopyTo(row.Owner);
            row.Slot = raw[0x80];
            row.ItemID = BinaryPrimitives.ReadUInt64LittleEndian(raw[0x81..]);
            row.RefItemID = BinaryPrimitives.ReadUInt32LittleEndian(raw[0x89..]);
            row.OptLevel = raw[0x8D];
            row.Variance = BinaryPrimitives.ReadUInt64LittleEndian(raw[0x8E..]);
            row.Data = BinaryPrimitives.ReadUInt32LittleEndian(raw[0x96..]);
            raw.Slice(0x9A, 0x40).CopyTo(row.CreaterName);
            row.MagParamNum = raw[0xDA];
            for (int i = 0; i < MagParamCount; ++i)
                row.MagParams[i] = BinaryPrimitives.ReadUInt64LittleEndian(raw[(0xDB + 8 * i)..]);
            row.Serial = BinaryPrimitives.ReadUInt64LittleEndian(raw[0x13B..]);
            return row;
        }

        /// <summary>The 0x143 bytes of the row (the layout of <see cref="Parse"/>).</summary>
        public void Write(Span<byte> raw)
        {
            raw[..ItemRowSize].Clear();
            Owner.CopyTo(raw);
            raw[0x80] = Slot;
            BinaryPrimitives.WriteUInt64LittleEndian(raw[0x81..], ItemID);
            BinaryPrimitives.WriteUInt32LittleEndian(raw[0x89..], RefItemID);
            raw[0x8D] = OptLevel;
            BinaryPrimitives.WriteUInt64LittleEndian(raw[0x8E..], Variance);
            BinaryPrimitives.WriteUInt32LittleEndian(raw[0x96..], Data);
            CreaterName.CopyTo(raw[0x9A..]);
            raw[0xDA] = MagParamNum;
            for (int i = 0; i < MagParamCount; ++i)
                BinaryPrimitives.WriteUInt64LittleEndian(raw[(0xDB + 8 * i)..], MagParams[i]);
            BinaryPrimitives.WriteUInt64LittleEndian(raw[0x13B..], Serial);
        }

        /// <summary>
        /// FormatItemQuery: the _SMC_EDIT_ITEM arguments (<paramref name="bEdit"/>: owner, slot,
        /// item ID, RefItemID, ...) or the _SMC_ADD_ITEM ones (owner, RefItemID, ...), each
        /// "%d" / "%I64d" signed, all twelve magic parameters.
        /// </summary>
        public string FormatArgs(bool bEdit)
        {
            StringBuilder sb = new(256);
            sb.Append('\'').Append(OwnerText).Append("', ");
            if (bEdit)
                sb.Append(Slot).Append(", ").Append((long)ItemID).Append(", ");
            sb.Append((int)RefItemID).Append(", ").Append(OptLevel).Append(", ").Append((long)Variance).Append(", ")
              .Append((int)Data).Append(", '").Append(CreaterText).Append("', ").Append(MagParamNum);
            foreach (ulong qw in MagParams)
                sb.Append(", ").Append((long)qw);
            return sb.ToString();
        }
    }

    /// <summary>
    /// CDE_ITEM_EDIT: the texts of an item edit type (the statements end with the owner / slot
    /// or item row arguments; a null gold statement: no gold operation).
    /// </summary>
    public sealed record ItemEditDef(byte Type, bool Guild, bool DeleteReadsID, string Delete, string DeleteDesc,
                                     string Edit, string EditDesc, string Add, string AddDesc, string? Gold, string? GoldDesc);

    /// <summary>
    /// s_aItemEdit: the item edit types. Guild: the owner check is "game servers stopped", not
    /// "offline"; DeleteReadsID: the deletion also reads the RefItemID and the serial. The guild
    /// chest deletion uses the text of the character chest, the avatar inventory the texts of the
    /// inventory. The formats are "{0}" owner and "{1}" slot / RefItemID / gold.
    /// </summary>
    public static readonly ItemEditDef[] ItemEdits =
    [
        new(9, false, true,
            "exec _SMC_DEL_ITEM 0, '{0}', {1}",
            "Deleting Character[{0}] Inventory Item[Slot: {1}]",
            "exec _SMC_EDIT_ITEM 0, ",
            "Modifying Character[{0}] Inventory Item[Slot: {1}]",
            "exec _SMC_ADD_ITEM 0, ",
            "Adding Character[{0}] Inventory Item[RefID: {1}]",
            null, null),
        new(10, false, false,
            "exec _SMC_DEL_ITEM 1, '{0}', {1}",
            "Deleting Character[{0}] Chest Item[Slot: {1}]",
            "exec _SMC_EDIT_ITEM 1, ",
            "Modifying Character[{0}] Chest Item[Slot: {1}]",
            "exec _SMC_ADD_ITEM 1, ",
            "Adding Character[{0}] Chest Item[RefItemID: {1}]",
            "exec _SMC_EDIT_USERGOLD '{0}', {1}",
            "Modifying Character[{0}] Chest Gold[NewGold: {1}]"),
        new(11, true, false,
            "exec _SMC_DEL_ITEM 2, '{0}', {1}",
            "Deleting Character[{0}] Chest Item[Slot: {1}]",
            "exec _SMC_EDIT_ITEM 2, ",
            "Modifying Guild[{0}] Chest Item[Slot: {1}]",
            "exec _SMC_ADD_ITEM 2, ",
            "Adding Guild[{0}] Chest Item[RefItemID: {1}]",
            "exec _SMC_EDIT_GUILDGOLD '{0}', {1}",
            "Modifying Guild[{0}] Chest Gold[NewGold: {1}]"),
        new(19, false, true,
            "exec _SMC_DEL_ITEM 3, '{0}', {1}",
            "Deleting Character[{0}] Inventory Item[Slot: {1}]",
            "exec _SMC_EDIT_ITEM 3, ",
            "Modifying Character[{0}] Inventory Item[Slot: {1}]",
            "exec _SMC_ADD_ITEM 3, ",
            "Adding Character[{0}] Inventory Item[RefID: {1}]",
            null, null),
    ];

    /// <summary>The item edit of a type (the last match, as the original's loop), null for none.</summary>
    public static ItemEditDef? FindItemEdit(byte byType)
    {
        ItemEditDef? found = null;
        foreach (ItemEditDef def in ItemEdits)
        {
            if (def.Type == byType)
                found = def;
        }
        return found;
    }

    /// <summary>
    /// ReadItemEdit: the owner must be a valid name without NUL or quote, then offline (or, for
    /// the guild chest, the game servers stopped). SM-341: an item row (operation 2 / 3) must
    /// carry terminated texts, the checked owner, at most 12 magic parameters and a valid creator
    /// name (or none). Operation 1 deletes, 3 edits, 2 adds, 4 sets the gold (chests only).
    /// </summary>
    private bool ReadItemEdit(Msg msg, EditText text)
    {
        ItemEditDef? edit = FindItemEdit(QueryType);
        ItemOp = msg.ReadByte();
        string name = msg.ReadString();
        if (edit == null || name.Length == 0 || name.Contains('\0') || name.Contains('\'') || !IsValidName(name))
            return false;
        if (edit.Guild ? !CheckGameServersStopped() : !CheckNotInGame(name))
            return false;

        byte byOp = ItemOp;
        if (byOp == 1)
        {
            byte bySlot = msg.ReadByte();
            if (edit.DeleteReadsID)
            {
                uint dwRefItemID = msg.ReadUInt32();
                ulong qwSerial = msg.ReadUInt64();
                Serial = qwSerial;
                RefItemID = dwRefItemID;
            }
            text.SetQuery(string.Format(edit.Delete, name, bySlot));
            text.SetDesc(string.Format(edit.DeleteDesc, name, bySlot));
            text.SetLog($"[{name}]");
            Slot = bySlot;
            return true;
        }
        if (byOp == 3 || byOp == 2)
        {
            Span<byte> raw = stackalloc byte[ItemRowSize];
            msg.ReadBytes(raw);
            ItemRow item = ItemRow.Parse(raw);
            if (item.Owner.AsSpan().IndexOf((byte)0) < 0 || item.CreaterName.AsSpan().IndexOf((byte)0) < 0 ||
                !string.Equals(name, item.OwnerText, StringComparison.Ordinal) || item.MagParamNum > MagParamCount)
                return false;
            string creater = item.CreaterText;
            if (item.CreaterName[0] != 0 && (creater.Contains('\'') || !IsValidName(creater)))
                return false;
            string owner = item.OwnerText;
            if (byOp == 3)
            {
                text.SetQuery(edit.Edit + item.FormatArgs(true));
                text.SetDesc(string.Format(edit.EditDesc, owner, item.Slot));
                text.SetLog($"[{owner}]");
                RefItemID = item.RefItemID;
                ItemID = item.ItemID;
                Serial = item.Serial;
            }
            else
            {
                text.SetQuery(edit.Add + item.FormatArgs(false));
                text.SetDesc(string.Format(edit.AddDesc, owner, (int)item.RefItemID));
                text.SetLog($"[{owner}]");
                RefItemID = item.RefItemID;
            }
            return true;
        }
        if (byOp == 4 && edit.Gold != null)
        {
            long qwGold = (long)msg.ReadUInt64();
            text.SetQuery(string.Format(edit.Gold, name, qwGold));
            text.SetDesc(string.Format(edit.GoldDesc!, name, qwGold));
            text.SetLog($"[{name}], {qwGold}");
            return true;
        }
        return false;
    }
}
