using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>The operations of a 0x7034 storage request (STORAGE_UPDATE +00).</summary>
public static class StorageOp
{
    public const byte InventoryMove = 0x00, ChestMove = 0x01, InventoryToChest = 0x02, ChestToInventory = 0x03,
        TradeAdd = 0x04, TradeRemove = 0x05, Pick = 0x06, Drop = 0x07, Buy = 0x08, Sell = 0x09,
        DropGold = 0x0A, ChestWithdrawGold = 0x0B, ChestDepositGold = 0x0C, TradeSetGold = 0x0D,
        PetMove = 0x10, PetPick = 0x11, PetDrop = 0x12, PetBuy = 0x13, PetSell = 0x14,
        ServerDrop = 0x17, BuySilkmall = 0x18, FromAlliedPet = 0x1A, ToAlliedPet = 0x1B,
        GuildChestMove = 0x1D, InventoryToGuildChest = 0x1E, GuildChestToInventory = 0x1F,
        GuildChestDepositGold = 0x20, GuildChestWithdrawGold = 0x21, BuyBack = 0x22,
        AvatarToInventory = 0x23, InventoryToAvatar = 0x24, PushToLinkedStorage = 0x27, PopFromLinkedStorage = 0x28,
        CheckItemData = 0x2A, BuyPackage = 0x2B;

    /// <summary>The deletion of an item of a linked storage (CGObjPC::DelItem_EXT, PC_ITEM_KIND_LINKED).</summary>
    public const byte DeleteLinkedItem = 0x29;

    /// <summary>STORAGE_OP_COUNT: the size of the handler table (g_apfnPCStorageOp[0x36]).</summary>
    public const int Count = 0x36;
    /// <summary>Reset: no operation.</summary>
    public const byte None = 0xFF;
}

/// <summary>
/// The results of a storage operation (the error WORD of 0xB034): the STORAGE_ERR_* constants
/// of GObjPC_MsgHandler.cpp and the codes the handlers return.
/// </summary>
public static class StorageError
{
    /// <summary>Success.</summary>
    public const ushort Ok = 1;
    /// <summary>STORAGE_ERR_DEAD (also a failed split).</summary>
    public const ushort Dead = 2;
    /// <summary>An item without a database ID (or a source past the size of another storage).</summary>
    public const ushort NotInDB = 3;
    /// <summary>STORAGE_ERR_INVALID_OP: no handler, or slots outside their ranges.</summary>
    public const ushort InvalidOp = 5;
    /// <summary>The same slot, or a slot outside the storage (MoveItemInside).</summary>
    public const ushort BadSlot = 0x1806;
    /// <summary>No empty slot (MoveItemTo).</summary>
    public const ushort Full = 0x1807;
    /// <summary>No item in the source slot.</summary>
    public const ushort NoItem = 0x1809;
    /// <summary>STORAGE_ERR_DENIED.</summary>
    public const ushort Denied = 0x180E;
    /// <summary>STORAGE_ERR_POST_FAILED: the database job was not posted (the player is cut off).</summary>
    public const ushort PostFailed = 0x1811;
    /// <summary>A split of the whole stack or more.</summary>
    public const ushort CountTooBig = 0x1814;
    /// <summary>A count of 0 or less.</summary>
    public const ushort BadCount = 0x1829;
    /// <summary>STORAGE_ERR_BUSY.</summary>
    public const ushort Busy = 0x1834;
    /// <summary>STORAGE_RESULT_SILENT: the handler answered itself.</summary>
    public const ushort Silent = 0x189B;
}

/// <summary>
/// STORAGE_UPDATE (InstanceItem.h, 0x138 bytes): one storage operation, as the client asks it and
/// as the handlers, the database job and the answer carry it. Moves that touch more stacks keep
/// them as sub-updates (<see cref="Subs"/>).
/// </summary>
public sealed class StorageUpdate
{
    /// <summary>The gold limits of a request and an answer: operations 0x0A / 0x18, the others.</summary>
    public const long GoldLimitSmall = 100000000, GoldLimit = 1000000000;

    /// <summary>The move types of a move inside a storage (+01): what the database job runs.</summary>
    public static class MoveType
    {
        public const byte Move = 0, Merge = 1, Split = 2, Swap = 3, MoveFlagged = 4, Reset = 6;
    }

    // The fields of a request (sub_4D8BF0's switch as a table: s_abyStorageRequestFields).
    private enum Field : byte { By02, By03, By04, W06, Dw0C, Dw30, Dw34, Dw44, Dw118, Gold, Shop, Invalid }

    private static readonly Field[][] s_requestFields =
    [
        [Field.By03, Field.By04, Field.W06],                    // 0x00
        [Field.By03, Field.By04, Field.W06, Field.Dw0C],        // 0x01
        [Field.By03, Field.By04, Field.Dw0C],                   // 0x02
        [Field.By03, Field.By04, Field.Dw0C],                   // 0x03
        [Field.By03],                                           // 0x04
        [Field.By03],                                           // 0x05
        [Field.Dw0C],                                           // 0x06
        [Field.By03],                                           // 0x07
        [Field.By02, Field.By03, Field.W06, Field.Dw0C],        // 0x08
        [Field.By03, Field.W06, Field.Dw0C],                    // 0x09
        [Field.Gold], [Field.Gold], [Field.Gold], [Field.Gold], // 0x0A .. 0x0D
        [Field.By04],                                           // 0x0E
        [Field.By03],                                           // 0x0F
        [Field.Dw30, Field.By03, Field.By04, Field.W06],        // 0x10
        [Field.Dw30, Field.Dw0C],                               // 0x11
        [Field.Dw30, Field.By03],                               // 0x12
        [Field.Dw30, Field.By02, Field.By03, Field.W06, Field.Dw0C], // 0x13
        [Field.Dw30, Field.By03, Field.W06, Field.Dw0C],        // 0x14
        [Field.By04],                                           // 0x15
        [Field.By03],                                           // 0x16
        [Field.Dw118, Field.By03],                              // 0x17
        [Field.Shop],                                           // 0x18
        [Field.Invalid],                                        // 0x19
        [Field.Dw0C, Field.By03, Field.By04],                   // 0x1A
        [Field.Dw0C, Field.By03, Field.By04],                   // 0x1B
        [Field.Dw34, Field.Dw0C],                               // 0x1C
        [Field.By03, Field.By04, Field.W06, Field.Dw0C],        // 0x1D
        [Field.By03, Field.By04, Field.Dw0C],                   // 0x1E
        [Field.By03, Field.By04, Field.Dw0C],                   // 0x1F
        [Field.Gold], [Field.Gold],                             // 0x20, 0x21
        [],                                                     // 0x22
        [Field.By03, Field.By04],                               // 0x23
        [Field.By03, Field.By04],                               // 0x24
        [Field.Invalid], [Field.Invalid],                       // 0x25, 0x26
        [Field.By03, Field.By04, Field.W06],                    // 0x27
        [Field.Dw44, Field.By03, Field.By04, Field.W06],        // 0x28
        [],                                                     // 0x29
        [Field.By04],                                           // 0x2A
        [Field.By02, Field.By03, Field.W06, Field.Dw0C],        // 0x2B
    ];

    /// <summary>+00 m_byOperation (<see cref="StorageOp"/>).</summary>
    public byte Operation = StorageOp.None;
    /// <summary>+01 m_byMoveType (<see cref="MoveType"/>).</summary>
    public byte Move = MoveType.Reset;
    /// <summary>+02 (the shop tab of a purchase).</summary>
    public byte By02 = 0xFF;
    /// <summary>+03 m_bySrcSlot.</summary>
    public byte SrcSlot = 0xFF;
    /// <summary>+04 m_bySlot.</summary>
    public byte Slot = 0xFF;
    /// <summary>+06 m_wCount (read as a signed count).</summary>
    public ushort Count;
    /// <summary>+08 (the answer byte of the operations 0x0E .. 0x16).</summary>
    public byte By08 = 0xFF;
    /// <summary>+0C (the NPC or item game ID of the request).</summary>
    public uint Dw0C;
    /// <summary>+10 m_byIndex (the buy-back index of a sale).</summary>
    public byte Index = 0xFF;
    /// <summary>+12, +14 (the item mall group and tab).</summary>
    public ushort W12;
    public byte By14;
    /// <summary>+18 m_vecSub: the other stacks the operation moved.</summary>
    public List<StorageUpdate> Subs { get; } = [];
    /// <summary>+30 (the COS game ID of a pet operation).</summary>
    public uint Dw30;
    /// <summary>+34 m_dwOwnerID (the pet that picked up).</summary>
    public uint OwnerID;
    /// <summary>+38 m_adwParam: [0] a merge left a stack (or the slot updater flag), [1] / [2] the dropped item, [3] the linked storage.</summary>
    public readonly uint[] Params = new uint[6];
    /// <summary>
    /// m_adwParam[1] / [2] when the original stores a pointer there (the item and the parameter
    /// CLogBuilder::FillItemLog reads, e.g. the dropped item): the port keeps the objects here
    /// and the numbers in <see cref="Params"/>. A number FillItemLog reads in the item argument's
    /// place (DelItem_EXT's RefObjID for log operation 41) is boxed here as a <see cref="uint"/>.
    /// </summary>
    public object? ParamItem;
    /// <inheritdoc cref="ParamItem"/>
    public object? ParamObject;
    /// <summary>m_pPC: the player of the update (CGObjPC::StorageOperation sets it before the handler).</summary>
    public Objects.PlayerCharacter? PC;
    /// <summary>m_pPC2: the holder of the storage (the player, or its COS).</summary>
    public Objects.GameObject? PC2;
    /// <summary>+60 m_dwPackageOrder: the package item of a purchase (CGShop::BuyItem sets it).</summary>
    public object? PackageOrder;
    /// <summary>+50 m_nValue.</summary>
    public long Value;
    /// <summary>+58 m_nItemSerial: the serial of a new item.</summary>
    public long ItemSerial;
    /// <summary>+64 the slots of the bought stacks.</summary>
    public List<byte> BoughtSlots { get; } = [];
    /// <summary>+88 m_List: the price block (bit n of the mask: <see cref="Costs"/>[n] is set).</summary>
    public int CostMask;
    public readonly long[] Costs = new long[16];
    /// <summary>+110 m_dwGuildID, +118 (the server drop's ID).</summary>
    public uint GuildID;
    public uint Dw118;
    /// <summary>+11C the code name of an item mall purchase.</summary>
    public string Text = string.Empty;

    /// <summary>
    /// The values of a new update (the constructor's STORAGE_UPDATE::Reset, InstanceItem.cpp:269):
    /// no operation, move type 6, the slots and bytes 0xFF, the rest 0 and empty. The original's
    /// Reset leaves the bought slots and the text alone; this one clears them too, as the
    /// assignment of a new update does (<c>*pUpdate = sub</c>).
    /// </summary>
    public void Reset()
    {
        Operation = StorageOp.None;
        Move = MoveType.Reset;
        By02 = SrcSlot = Slot = By08 = Index = 0xFF;
        Count = 0;
        CostMask = 0;
        Array.Clear(Costs);
        BoughtSlots.Clear();
        Text = string.Empty;
        GuildID = Dw118 = Dw0C = Dw30 = OwnerID = 0;
        W12 = 0;
        By14 = 0;
        Subs.Clear();
        Array.Clear(Params);
        ParamItem = ParamObject = null;
        PC = null;
        PC2 = null;
        PackageOrder = null;
        Value = ItemSerial = 0;
    }

    /// <summary>The gold amount (cost 0).</summary>
    public long Gold => Costs[0];

    /// <summary>
    /// RefPrice::SetCost (0x49F5B0) inlined on the price block: the cost of currency
    /// <paramref name="nCurrency"/>; a cost of long.MaxValue asserts.
    /// </summary>
    public void SetCost(int nCurrency, long nCost)
    {
        if (nCost == long.MaxValue)
            Diagnostics.AssertFail("RefPrice::SetCost: overflow");
        CostMask |= 1 << nCurrency;
        Costs[nCurrency] = nCost;
    }

    // The gold amount clamped to the limit of the operation (Read and Write both set it again).
    private void ClampGold()
    {
        long nLimit = Operation is StorageOp.DropGold or StorageOp.BuySilkmall ? GoldLimitSmall : GoldLimit;
        SetCost(0, Math.Clamp(Costs[0], 0, nLimit));
    }

    /// <summary>
    /// STORAGE_UPDATE::Read (sub_4D8BF0): the operation byte and its fields; an operation outside
    /// the table, or one the client may not send (0x19, 0x25, 0x26), asserts. Every operation
    /// then gets its gold amount clamped.
    /// </summary>
    public void Read(Msg msg)
    {
        Operation = msg.ReadByte();
        if (Operation >= s_requestFields.Length)
        {
            Diagnostics.AssertFail("STORAGE_UPDATE::Read: operation " + Operation);
        }
        else
        {
            foreach (Field field in s_requestFields[Operation])
            {
                switch (field)
                {
                    case Field.By02: By02 = msg.ReadByte(); break;
                    case Field.By03: SrcSlot = msg.ReadByte(); break;
                    case Field.By04: Slot = msg.ReadByte(); break;
                    case Field.W06: Count = msg.ReadUInt16(); break;
                    case Field.Dw0C: Dw0C = msg.ReadUInt32(); break;
                    case Field.Dw30: Dw30 = msg.ReadUInt32(); break;
                    case Field.Dw34: OwnerID = msg.ReadUInt32(); break;
                    case Field.Dw44: Params[3] = msg.ReadUInt32(); break;
                    case Field.Dw118: Dw118 = msg.ReadUInt32(); break;
                    case Field.Gold: SetCost(0, (long)msg.ReadUInt64()); break;
                    case Field.Shop:
                        W12 = msg.ReadUInt16();
                        By14 = msg.ReadByte();
                        By02 = msg.ReadByte();
                        SrcSlot = msg.ReadByte();
                        Text = msg.ReadString();
                        Count = msg.ReadUInt16();
                        long nPrice = (long)msg.ReadUInt64();
                        Dw0C = msg.ReadUInt32();
                        SetCost(4, nPrice);
                        break;
                    default:
                        Diagnostics.AssertFail("STORAGE_UPDATE::Read: operation " + Operation);
                        break;
                }
            }
        }
        ClampGold();
    }

    /// <summary>
    /// STORAGE_UPDATE::Write (sub_4F76E0): the operation byte, then its fields: the answer form
    /// with <paramref name="bAnswer"/> (moved stacks, slot lists), else the request form. The gold
    /// amount is clamped first. An unknown operation asserts.
    /// </summary>
    public void Write(Msg msg, bool bAnswer)
    {
        msg.WriteByte(Operation);
        ClampGold();
        switch (Operation)
        {
            case 0x00:
            case 0x10:
                if (Operation == 0x10)
                    msg.WriteUInt32(Dw30);
                msg.WriteByte(SrcSlot).WriteByte(Slot).WriteUInt16(Count);
                if (bAnswer && Operation == 0x00)
                    WriteSubStacks(msg);
                break;
            case 0x01:
                msg.WriteByte(SrcSlot).WriteByte(Slot).WriteUInt16(Count);
                if (!bAnswer)
                    msg.WriteUInt32(Dw0C);
                break;
            case 0x02:
            case 0x03:
            case 0x1E:
            case 0x1F:
                msg.WriteByte(SrcSlot).WriteByte(Slot);
                if (!bAnswer)
                    msg.WriteUInt32(Dw0C);
                break;
            case 0x04:
                msg.WriteByte(SrcSlot);
                if (bAnswer)
                    msg.WriteByte(Slot);
                break;
            case 0x05:
                msg.WriteByte(SrcSlot);
                break;
            case 0x06:
            case 0x11:
            case 0x1C:
                if (Operation == 0x11)
                    msg.WriteUInt32(Dw30);
                else if (Operation == 0x1C)
                    msg.WriteUInt32(OwnerID);
                if (bAnswer)
                    msg.WriteByte(Slot);
                else
                    msg.WriteUInt32(Dw0C);
                break;
            case 0x07:
            case 0x12:
            case 0x17:
                if (Operation == 0x12)
                    msg.WriteUInt32(Dw30);
                if (Operation == 0x17)
                    msg.WriteUInt32(Dw118);
                msg.WriteByte(SrcSlot);
                break;
            case 0x08:
            case 0x13:
            case 0x2B:
                if (Operation == 0x13)
                    msg.WriteUInt32(Dw30);
                if (bAnswer)
                {
                    msg.WriteByte(By02).WriteByte(SrcSlot);
                    WriteBoughtSlots(msg);
                    msg.WriteUInt16(Count);
                    if (Operation == 0x2B)
                    {
                        msg.WriteByte(unchecked((byte)Subs.Count));
                        foreach (StorageUpdate sub in Subs)
                            msg.WriteByte(sub.SrcSlot).WriteUInt16(sub.Count);
                    }
                }
                else
                {
                    msg.WriteByte(By02).WriteByte(SrcSlot).WriteUInt16(Count).WriteUInt32(Dw0C);
                }
                break;
            case 0x09:
            case 0x14:
                if (Operation == 0x14)
                    msg.WriteUInt32(Dw30);
                msg.WriteByte(SrcSlot).WriteUInt16(Count).WriteUInt32(Dw0C);
                if (bAnswer)
                    msg.WriteByte(Index);
                break;
            case 0x0A:
                if (Costs[0] >= 0xFFFFFFFFL)
                    Diagnostics.AssertFail("STORAGE_UPDATE::Write: gold");
                msg.WriteUInt64((ulong)Costs[0]);
                break;
            case 0x0B:
            case 0x0C:
            case 0x0D:
            case 0x20:
            case 0x21:
                if (Costs[0] == long.MaxValue)
                    Diagnostics.AssertFail("STORAGE_UPDATE::Write: gold");
                msg.WriteUInt64((ulong)Costs[0]);
                break;
            case 0x0E:
            case 0x15:
                msg.WriteByte(Slot);
                if (bAnswer)
                    msg.WriteByte(By08);
                break;
            case 0x0F:
            case 0x16:
                msg.WriteByte(SrcSlot);
                if (bAnswer)
                    msg.WriteByte(By08);
                break;
            case 0x18:
                if (!bAnswer)
                {
                    if (Costs[4] >= 0xFFFFFFFFL)
                        Diagnostics.AssertFail("STORAGE_UPDATE::Write: price");
                    msg.WriteUInt16(W12).WriteByte(By14).WriteByte(By02).WriteByte(SrcSlot).WriteString(Text)
                       .WriteUInt16(Count).WriteUInt64((ulong)Costs[4]).WriteUInt32(Dw0C);
                }
                else
                {
                    msg.WriteUInt16(W12).WriteByte(By14).WriteByte(By02).WriteByte(SrcSlot);
                    WriteBoughtSlots(msg);
                    msg.WriteUInt16(Count);
                }
                break;
            case 0x1A:
            case 0x1B:
                msg.WriteUInt32(Dw0C).WriteByte(SrcSlot).WriteByte(Slot);
                break;
            case 0x1D:
                msg.WriteByte(SrcSlot).WriteByte(Slot).WriteUInt16(Count);
                if (!bAnswer)
                    msg.WriteUInt32(Dw0C);
                break;
            case 0x22:
                if (bAnswer)
                    msg.WriteByte(Slot).WriteByte(Index).WriteUInt16(Count);
                break;
            case 0x23:
            case 0x24:
                msg.WriteByte(SrcSlot).WriteByte(Slot);
                if (bAnswer)
                {
                    msg.WriteUInt16(Count);
                    WriteSubStacks(msg);
                }
                break;
            case 0x27:
                msg.WriteByte(SrcSlot).WriteByte(Slot).WriteUInt16(Count);
                break;
            case 0x28:
                msg.WriteUInt32(Params[3]).WriteByte(SrcSlot).WriteByte(Slot).WriteUInt16(Count);
                break;
            case 0x29:
                if (bAnswer)
                    msg.WriteByte(unchecked((byte)Params[2])).WriteUInt32(Params[3]).WriteUInt16(Count);
                break;
            case 0x2A:
                msg.WriteByte(Slot);
                break;
            default:
                Diagnostics.AssertFail("STORAGE_UPDATE::Write: operation " + Operation);
                break;
        }
    }

    // The sub-stacks of an answer: their count, then the update's operation and each sub's
    // slots and count.
    private void WriteSubStacks(Msg msg)
    {
        msg.WriteByte(unchecked((byte)Subs.Count));
        foreach (StorageUpdate sub in Subs)
            msg.WriteByte(Operation).WriteByte(sub.SrcSlot).WriteByte(sub.Slot).WriteUInt16(sub.Count);
    }

    private void WriteBoughtSlots(Msg msg)
    {
        msg.WriteByte(unchecked((byte)BoughtSlots.Count));
        foreach (byte bySlot in BoughtSlots)
            msg.WriteByte(bySlot);
    }
}
