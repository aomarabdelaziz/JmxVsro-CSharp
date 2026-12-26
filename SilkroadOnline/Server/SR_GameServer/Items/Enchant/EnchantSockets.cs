using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// The socket enchantments of Enchant_SocketMaker.cpp (CEnchant_SocketMaker,
/// CEnchant_SocketStoneEraser, CEnchant_SocketStoneInserter; the socket index at +44): what the
/// three share. Every change of a socket goes to the database through a
/// <see cref="BindOptionJob"/>.
/// </summary>
public abstract class SocketEnchant : Enchant
{
    /// <summary>The CEnchant constructor and the socket.</summary>
    protected SocketEnchant(Game game, PlayerCharacter player, byte bySocket) : base(game, player)
    {
        Socket = bySocket;
    }

    /// <summary>+44 m_bySocket.</summary>
    public byte Socket { get; }

    /// <summary>0x506380: 1.</summary>
    public override ushort Slot05() => 1;
    /// <summary>0x504D00: 100.</summary>
    public override int GetSuccessRatio() => 100;
    /// <summary>0x504D00: 100.</summary>
    public override int SumSuccessRatio() => 100;

    /// <summary>
    /// sub_504520 (the maker / eraser slot 0): an equipment into entry 0 of the object; a taken
    /// entry is refused.
    /// </summary>
    protected ushort SetOwnTarget(uint dwSlot, InventoryItem? item)
    {
        if (item == null)
            return 2;
        if (!item.IsEquip)
            return SocketEnchantError.WrongItem;
        if (OwnEntries[0].Item != null)
            return SocketEnchantError.EntryUsed;
        OwnEntries[0].Slot = dwSlot;
        OwnEntries[0].Item = item;
        OwnEntries[0].Count = 1;
        return 1;
    }

    /// <summary>
    /// sub_5048E0 / sub_504C00: the first item 3-3-11-<paramref name="nTypeID4"/> of the inventory
    /// (slots 13 up to the inventory size, inclusive) goes to entry 1 of the object.
    /// </summary>
    protected ushort FindOwnStone(int nTypeID4)
    {
        int nLast = Player.Inventory.Size;
        for (int nSlot = 13; nSlot <= nLast; ++nSlot)
        {
            InventoryItem? item = Player.Inventory[nSlot];
            if (item != null && RefTypeID.Is(item.TypeID, 0, 3, 3, 11, nTypeID4))
            {
                OwnEntries[1].Slot = (uint)nSlot;
                OwnEntries[1].Item = item;
                OwnEntries[1].Count = 1;
                break;
            }
        }
        return OwnEntries[1].Item != null ? (ushort)1 : SocketEnchantError.NoStone;
    }

    /// <summary>
    /// The table of the binding options, the way the socket functions check it (a missing table
    /// asserts).
    /// </summary>
    protected bool HasBindingOptionTable()
    {
        if (Services.Queries.HasTable(ShardTableSlot.BindingOptionWithItem))
            return true;
        Diagnostics.AssertFail("Enchant socket: no binding option table");
        return false;
    }

    /// <summary>The 0x9F log of a socket change: from the stone's slot to the target's, the job as the "item" and the kind as the parameter.</summary>
    protected void LogSocket(byte byStoneSlot, byte byTargetSlot, uint dw64, long n68, BindOptionJob job, int nKind) =>
        Log.LogItem(Player, null, EnchantLogOp.Socket, byStoneSlot, byTargetSlot, dw64, n68, job, nKind, 0);
}

/// <summary>CEnchant_SocketMaker (vftable 0xAF693C): a new empty socket, made with a socket maker 3-3-11-10.</summary>
public sealed class EnchantSocketMaker : SocketEnchant
{
    /// <summary>sub_5044D0.</summary>
    public EnchantSocketMaker(Game game, PlayerCharacter player, byte bySocket) : base(game, player, bySocket)
    {
    }

    /// <inheritdoc cref="SocketEnchant.SetOwnTarget"/>
    public override ushort SetItem(uint dwSlot, InventoryItem item) => SetOwnTarget(dwSlot, item);

    /// <summary>
    /// CEnchant_SocketMaker::vf01 (0x5045C0): slot 4; the socket count of the target is below the
    /// reference's Params[19] and the socket is new; then slot 9.
    /// </summary>
    public override ushort Execute(ref uint dwFlags)
    {
        dwFlags = 0;
        ushort wResult = CheckItems();
        if (wResult != 1)
            return wResult;
        InventoryItem target = OwnEntries[0].Item!;
        uint dwMax = (uint)(target.RefItem?.Params[19].Param ?? 0);
        if ((uint)target.GetBindingOption1() >= dwMax)
            return SocketEnchantError.SocketsFull;
        if (target.GetSocketState(Socket) != 0)
            return SocketEnchantError.SocketExists;
        return BlessItem(ref dwFlags);
    }

    /// <summary>sub_504810: CEnchant::ConsumeItems on the entries of the object.</summary>
    public override void ConsumeItems(bool bWithTarget) => ConsumeEntries(OwnEntries, bWithTarget);

    /// <summary>CEnchant_SocketMaker::vf04 (0x504580): the target, the stone, a socket allowed (Params[19] above 0).</summary>
    public override ushort CheckItems()
    {
        InventoryItem? target = OwnEntries[0].Item;
        if (target == null)
            return SocketEnchantError.NoTarget;
        if (OwnEntries[1].Item == null)
            return SocketEnchantError.NoStone;
        if (target.RefItem is { } reference && reference.Params[19].Param > 0)
            return 1;
        return SocketEnchantError.NoSockets;
    }

    /// <summary>
    /// CEnchant_SocketMaker::vf09 (0x504650): a new binding option (type 1) of the socket; the job
    /// (kind 0) is posted first, then the option goes onto the item and the change is logged
    /// (0x9F, kind 1).
    /// </summary>
    public override ushort BlessItem(ref uint dwFlags)
    {
        if (!HasBindingOptionTable())
            return 2;
        InventoryItem target = OwnEntries[0].Item!;
        InstanceBindingOptionWithItem option = new();
        option.InitData();
        option.nItemDBID = target.ID64;
        option.nSlot = Socket;
        option.bOptType = InventoryItem.SocketBindingOptionType;
        option.ClearAllDirty();
        BindOptionJob job = Enchanting.CreateBindOptionJob(Player, BindOptionJob.KindAdd, option);
        if (!Enchanting.PostBindOption(job))
            return 2;
        target.Record.AddBindingOption(InventoryItem.SocketBindingOptionType, option);
        LogSocket((byte)OwnEntries[1].Slot, (byte)OwnEntries[0].Slot, 1, 0, job, 1);
        dwFlags = 1;
        return 1;
    }

    /// <summary>sub_5048E0: the first socket maker 3-3-11-10 of the inventory goes to entry 1.</summary>
    public ushort FindStone() => FindOwnStone(10);
}

/// <summary>CEnchant_SocketStoneEraser (vftable 0xAF6974): empties a socket, with a socket eraser 3-3-11-9.</summary>
public sealed class EnchantSocketStoneEraser : SocketEnchant
{
    /// <summary>sub_504990.</summary>
    public EnchantSocketStoneEraser(Game game, PlayerCharacter player, byte bySocket) : base(game, player, bySocket)
    {
    }

    /// <inheritdoc cref="SocketEnchant.SetOwnTarget"/>
    public override ushort SetItem(uint dwSlot, InventoryItem item) => SetOwnTarget(dwSlot, item);

    /// <summary>CEnchant_SocketStoneEraser::vf01 (0x504A00): slot 4; the socket holds a stone; then slot 9.</summary>
    public override ushort Execute(ref uint dwFlags)
    {
        dwFlags = 0;
        ushort wResult = CheckItems();
        if (wResult != 1)
            return wResult;
        if (OwnEntries[0].Item!.GetSocketState(Socket) == 2)
            return BlessItem(ref dwFlags);
        return SocketEnchantError.SocketEmpty;
    }

    /// <summary>sub_504810: CEnchant::ConsumeItems on the entries of the object.</summary>
    public override void ConsumeItems(bool bWithTarget) => ConsumeEntries(OwnEntries, bWithTarget);

    /// <summary>CEnchant_SocketStoneEraser::vf04 (0x5049E0): the target and the stone.</summary>
    public override ushort CheckItems()
    {
        if (OwnEntries[0].Item == null)
            return SocketEnchantError.NoTarget;
        return OwnEntries[1].Item != null ? (ushort)1 : SocketEnchantError.NoStone;
    }

    /// <summary>
    /// CEnchant_SocketStoneEraser::vf09 (0x504A50): the option of the socket back to 0, the job
    /// (kind 1) and the log (0x9F, kind 3, with the old option ID and level).
    /// </summary>
    /// <remarks>
    /// The missing socket's log line: the original passes neither the file, the function nor the
    /// line its format names; the port passes the C++ source's file name, function and line.
    /// </remarks>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem target = OwnEntries[0].Item!;
        InstanceBindingOptionWithItem? option = target.GetBindOption(Socket);
        if (option == null)
        {
            Diagnostics.Log(LogFlags.Warning,
                $"## Invalid socket slot used!! [Slot:{Socket} / JID:{Player.JID} / ITEMDBID:{target.ID64}] ## Enchant_SocketMaker.cpp CEnchant_SocketStoneEraser::BlessItem 297");
            return SocketEnchantError.InvalidSlot;
        }
        int nOldOptID = option.nOptID;
        byte byOldOptLvl = option.nOptLvl;
        option.nOptID = 0;
        option.nOptLvl = 0;
        option.nOptValue = 0;
        option.nParam1 = 0;
        option.nParam2 = 0;
        BindOptionJob job = Enchanting.CreateBindOptionJob(Player, BindOptionJob.KindUpdate, option);
        if (!Enchanting.PostBindOption(job))
            return 2;
        LogSocket((byte)OwnEntries[1].Slot, (byte)OwnEntries[0].Slot, (uint)nOldOptID, byOldOptLvl, job, 3);
        dwFlags = 1;
        return 1;
    }

    /// <summary>sub_504C00: the first socket eraser 3-3-11-9 of the inventory goes to entry 1.</summary>
    public ushort FindStone() => FindOwnStone(9);
}

/// <summary>
/// CEnchant_SocketStoneInserter (vftable 0xAF69AC): a socket stone (3-3-11-8) into a socket; it
/// uses the make-stuff entries of the player (the tick step of kind 9).
/// </summary>
public sealed class EnchantSocketStoneInserter : SocketEnchant
{
    /// <summary>sub_504CB0.</summary>
    public EnchantSocketStoneInserter(Game game, PlayerCharacter player, byte bySocket) : base(game, player, bySocket)
    {
    }

    /// <summary>
    /// CEnchant_SocketStoneInserter::vf00 (0x504D10): an equipment to entry 0, a 3-3-11-8 stone to
    /// entry 1 of the player; a taken entry is refused.
    /// </summary>
    public override ushort SetItem(uint dwSlot, InventoryItem item)
    {
        int nIndex;
        if (item.IsEquip)
        {
            nIndex = 0;
        }
        else
        {
            if (!RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 8))
                return SocketEnchantError.WrongItem;
            nIndex = 1;
        }
        MakeStuffEntry entry = GetEntries()[nIndex];
        if (entry.Item != null)
            return SocketEnchantError.EntryUsed;
        entry.Slot = dwSlot;
        entry.Item = item;
        entry.Count = 1;
        return 1;
    }

    /// <summary>CEnchant_SocketStoneInserter::vf01 (0x504DC0): slot 4, then slot 9.</summary>
    public override ushort Execute(ref uint dwFlags)
    {
        dwFlags = 0;
        ushort wResult = CheckItems();
        if (wResult == 1)
            return BlessItem(ref dwFlags);
        return wResult;
    }

    /// <summary>
    /// CEnchant_SocketStoneInserter::vf09 (0x504E00): the socket exists and is empty, no stone of
    /// this reference object is inserted, the item's degree is not below the stone's and the stone
    /// fits the item kind; the option comes from the magic option group of the stone's Params[0]
    /// (the lowest MLevel of the last row and three random rows), then the job (kind 1) and the
    /// log (0x9F, kind 2).
    /// </summary>
    /// <remarks>
    /// An empty group throws in the original (vector::at with the BYTE count 0xFF); the port asserts
    /// and answers 2.
    /// </remarks>
    public override ushort BlessItem(ref uint dwFlags)
    {
        InventoryItem target = GetTarget()!;
        InventoryItem stone = GetStone()!;
        InstanceBindingOptionWithItem? option = target.GetBindOption(Socket);
        if (option == null)
            return SocketEnchantError.NoSocket;
        if (option.nOptID != 0)
            return SocketEnchantError.SocketUsed;
        var list = target.Record.FindBindingOptions(InventoryItem.SocketBindingOptionType)!;
        uint dwStoneID = (uint)stone.Record.RefItemID;
        foreach (InstanceBindingOptionWithItem? other in list)
        {
            if ((uint)other!.nParam1 == dwStoneID)
                return SocketEnchantError.SameStone;
        }
        int nStoneDegree = stone.GetDegree();
        if (target.GetDegree() < nStoneDegree)
            return SocketEnchantError.Degree;
        if (CheckStoneKind(stone, target) != 1)
            return SocketEnchantError.StoneKind;

        uint dwGroupID = (uint)(stone.RefItem?.Params[0].Param ?? 0);
        if (!RefData.HasMagicOptGroup(dwGroupID))
        {
            Diagnostics.AssertFail("CEnchant_SocketStoneInserter::BlessItem: no magic option group");
            Diagnostics.Log(LogFlags.Fatal, $"Invalid RefMagicOptGroup ID is used!! [MagicOptGroupID:{unchecked((int)dwGroupID)}]");
            return 2;
        }
        IReadOnlyList<RefMagicOptGroup> rows = RefData.FindMagicOptGroup(dwGroupID);
        if (rows.Count == 0)
        {
            Diagnostics.AssertFail("CEnchant_SocketStoneInserter::BlessItem: empty magic option group");
            return 2;
        }
        byte byLast = (byte)(rows.Count - 1);
        RefMagicOptGroup row = rows[byLast];
        int nCount = byLast + 1;
        byte byPick = 0;
        do
        {
            byte byIndex = (byte)(Math.Abs(Rand()) % nCount);
            if (row.MLevel > rows[byIndex].MLevel)
                row = rows[byIndex];
            ++byPick;
        }
        while (byPick < 3);
        option.nOptID = (int)row.MagicOptID;
        option.nOptLvl = row.MLevel;
        option.nParam1 = stone.Record.RefItemID;
        BindOptionJob job = Enchanting.CreateBindOptionJob(Player, BindOptionJob.KindUpdate, option);
        if (!Enchanting.PostBindOption(job))
            return 2;
        LogSocket((byte)GetEntry(1).Slot, (byte)GetEntry(0).Slot, (uint)option.nOptID, option.nOptLvl, job, 2);
        dwFlags = 1;
        return 1;
    }

    /// <summary>
    /// sub_505150: Params[1] of the stone names the item kind it fits: 1 the weapons (TID3 6,
    /// TID4 2 .. 15), 2 the armor parts of TypeID4 3.
    /// </summary>
    private static ushort CheckStoneKind(InventoryItem stone, InventoryItem target)
    {
        RefObjItem? reference = stone.RefItem;
        if (reference == null)
            return SocketEnchantError.StoneKind;
        int nKind = reference.Params[1].Param;
        ushort wTypeID = target.TypeID;
        int wTID3 = wTypeID & 0x780;
        int wTID4 = wTypeID & 0xF800;
        if (nKind == 1)
        {
            if (wTID3 == 0x300 && wTID4 >= 0x1000 && wTID4 <= 0x7800)
                return 1;
            return SocketEnchantError.StoneKind;
        }
        if (nKind != 2 || (wTID3 != 0x80 && wTID3 != 0x100 && wTID3 != 0x180 && wTID3 != 0x480 && wTID3 != 0x500 && wTID3 != 0x580))
            return SocketEnchantError.StoneKind;
        if (wTID4 != 0x1800)
            return SocketEnchantError.StoneKind;
        return 1;
    }
}
