using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Drops;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Items.Gacha;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The gacha of the player: the ticket that becomes a capsule (GObjPC.cpp:9596 SaveMutatedItem,
// 9776 ExchangeGachaItem, 9833 SendGachaNotice, 1221 OnItemMutated).
public sealed partial class PlayerCharacter
{
    /// <summary>MSG_GACHA_ACK.</summary>
    public const ushort MsgGachaAck = 0xB118;
    /// <summary>The gacha notice to every player: {DWORD RefItemID, WORD count}.</summary>
    public const ushort MsgGachaNotice = 0x3120;
    /// <summary>The 0x3040 mask of a ticket that became a capsule: the reference and the magic parameters.</summary>
    public const byte GachaExchangeFlags = 0x21;

    /// <summary>
    /// CGObjPC::SaveMutatedItem (sub_4EF8B0, GObjPC.cpp:9596): the record of the item in an
    /// inventory slot (13 .. 111, asserted) changed: bit 1 resolves the reference again; the bits
    /// 2 / 4 / 8 / 0x10 / 0x20 stay only while the groups 3 / 4 / 2 / 2 / 5 of the record are dirty.
    /// Nothing left: true. Otherwise the update goes to the database (<see cref="MutatedItemJob"/>,
    /// <paramref name="dwKind"/> what follows it) and the player gets 0x3040 with the flags. False
    /// without the item or when the job is not posted.
    /// </summary>
    /// <remarks>The original does not test the result of the job's Init; a statement that cannot be built is refused here (false).</remarks>
    public bool SaveMutatedItem(Game game, byte bySlot, byte byFlags, uint dwKind, ushort wOldTypeID, RefGachaItemSet? reward)
    {
        if ((byte)(bySlot - FirstBagSlot) > 0x62)
        {
            Diagnostics.AssertFail("CGObjPC::SaveMutatedItem: slot " + bySlot);
            return false;
        }
        InventoryItem? item = Inventory[bySlot];
        if (item == null)
            return false;
        InstanceItem record = item.Record;
        if ((byFlags & MutatedItemJob.FlagRefItemID) != 0)
        {
            record.RefObj = null;
            record.ResolveRefObj(game.Services.RefData);
        }
        if ((byFlags & 0x02) != 0 && !record.IsDirty(3))
            byFlags &= unchecked((byte)~0x02);
        if ((byFlags & 0x04) != 0 && !record.IsDirty(4))
            byFlags &= unchecked((byte)~0x04);
        if ((byFlags & 0x08) != 0 && !record.IsDirty(2))
            byFlags &= unchecked((byte)~0x08);
        if ((byFlags & 0x10) != 0 && !record.IsDirty(2))
            byFlags &= unchecked((byte)~0x10);
        if ((byFlags & 0x20) != 0 && !record.IsDirty(5))
            byFlags &= unchecked((byte)~0x20);
        if (byFlags == 0)
            return true;

        MutatedItemJob job = new(game);
        if (!job.Init(byFlags, JID, bySlot, record, dwKind, wOldTypeID, reward))
            return false;
        if (!job.Post())
            return false;
        InventoryOps.SendItemChange(this, bySlot, byFlags, 0, 0);
        return true;
    }

    /// <summary>
    /// CGObjPC::ExchangeGachaItem (sub_4EDD20, GObjPC.cpp:9776): the ticket (3-3-14-1) of the slot
    /// becomes the capsule (3-3-14-2) whose code name is the Desc of its parameter
    /// <paramref name="bWin"/> (0 lose, 1 win): MagParam[0] the reward's RefItemID, [1] the count,
    /// then two values for each free parameter entry of the reward that is valid (the packed
    /// bytes, the value). The record is saved (flags 0x21, kind 1). False on failure (a RefItemID
    /// of 0 asserts).
    /// </summary>
    public bool ExchangeGachaItem(Game game, bool bWin, byte bySlot, uint dwRefItemID, ushort wCount, RefGachaItemSet reward)
    {
        int nIndex = bWin ? 1 : 0;
        if (dwRefItemID == 0)
        {
            Diagnostics.AssertFail("CGObjPC::ExchangeGachaItem: no RefItemID");
            return false;
        }
        InventoryItem? item = Inventory[bySlot];
        if (item == null || !RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 1))
            return false;
        string? codeName = item.RefItem is { } refItem && nIndex < refItem.Params.Count ? refItem.Params[nIndex].Desc : null;
        if (codeName == null || game.Services.RefData.ObjectsByCodeName.GetValueOrDefault(codeName) is not { } capsule)
            return false;
        if (!RefTypeID.Is(capsule.TypeID, 0, 3, 3, 14, 2))
            return false;

        InstanceItem record = item.Record;
        ushort wOldTypeID = item.TypeID;
        record.RefItemID = capsule.ID;
        record.MagParamNum = 2;
        record.SetMagParam(0, dwRefItemID);
        record.SetMagParam(1, wCount);
        int nParam = 2;
        foreach (GachaFreeParamEntry entry in reward.FreeParam.Entries)
        {
            if (record.MagParamNum > 12)
                Diagnostics.AssertFail("CGObjPC::ExchangeGachaItem: MagParamNum above 12");
            if (record.MagParamNum > 9)
                Diagnostics.AssertFail("CGObjPC::ExchangeGachaItem: MagParamNum above 9");
            if (!entry.Valid)
                continue;
            record.SetMagParam(nParam, unchecked((long)PackBytes3Dword(entry)));
            record.SetMagParam(nParam + 1, entry.Value);
            record.MagParamNum = (byte)(record.MagParamNum + 2);
            nParam += 2;
        }
        return SaveMutatedItem(game, bySlot, GachaExchangeFlags, 1, wOldTypeID, reward);
    }

    /// <summary>
    /// PackBytes3Dword (GObjPC.cpp:2262): the DWORD at +4 of a free parameter entry (the code), then
    /// its bytes 2 (level), 1 (type) and 0 (valid), each shifted in by 8 bits.
    /// </summary>
    public static ulong PackBytes3Dword(GachaFreeParamEntry entry)
    {
        ulong n = entry.Code;
        n = (n << 8) | entry.Level;
        n = (n << 8) | (byte)entry.Type;
        return (n << 8) | (entry.Valid ? 1UL : 0UL);
    }

    /// <summary>
    /// CGObjPC::SendGachaNotice (sub_4EDF80, GObjPC.cpp:9833): 0xB118 {1, the notice flag} (the
    /// Param of the capsule's first parameter); with the flag (and the reward's byte +0x14 when there
    /// is a reward) 0x3120 {DWORD RefItemID, WORD count} of the capsule to every player. A missing
    /// item or one that is not a capsule asserts.
    /// </summary>
    public void SendGachaNotice(Game game, InventoryItem? item, RefGachaItemSet? reward)
    {
        if (item == null)
        {
            Diagnostics.AssertFail("CGObjPC::SendGachaNotice: no item");
            return;
        }
        if (!RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 2))
        {
            Diagnostics.AssertFail("CGObjPC::SendGachaNotice: not a capsule");
            return;
        }
        byte byNotice = item.RefItem is { Params.Count: > 0 } refItem ? unchecked((byte)refItem.Params[0].Param) : (byte)0;
        if (AllocClientMsg(MsgGachaAck) is { } ack)
        {
            ack.WriteByte(1).WriteByte(byNotice);
            SendClientMsg(ack);
        }
        if (byNotice == 0 || (reward != null && reward.B14 == 0))
            return;
        uint dwRefItemID = unchecked((uint)item.Record.GetMagParam(0));
        ushort wCount = unchecked((ushort)item.Record.GetMagParam(1));
        Msg notice = new(MsgGachaNotice);
        notice.WriteUInt32(dwRefItemID);
        notice.WriteUInt16(wCount);
        game.Worlds.Broadcast(game.Map.Multicast, notice);
    }

    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for an AQ_MutatedItem (type 14). Succeeded: OnItemMutated; a
    /// done result frees the player (OnUnpost), a failed one logs "AQ succeeded but
    /// AsyncQueryCompleted() error occurred [AQType: 14]" and disconnects (4). Failed
    /// (OnQueryFailed, no case of its own): "AQ Failed! Log out!! [AQType: 14]" and the player is
    /// disconnected (4).
    /// </summary>
    internal void OnMutatedItemJobResult(Game game, MutatedItemJob job, bool bSucceeded)
    {
        if (!bSucceeded)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {MutatedItemJob.QueryType}]");
            game.DisconnectPlayer(this, 4);
            return;
        }
        if (OnItemMutated(game, job))
            job.OnUnpost();
        else
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ succeeded but AsyncQueryCompleted() error occurred [AQType: {MutatedItemJob.QueryType}]");
            game.DisconnectPlayer(this, 4);
        }
    }

    /// <summary>
    /// OnItemMutated (GObjPC.cpp:1221): an item whose TypeID changed is made anew from a copy of
    /// its record in the same slot (false, QUERY_FAILED, when it cannot be made); kind 1 then sends
    /// the gacha notice of the item, kind 2 nothing (another kind asserts). True (QUERY_DONE).
    /// </summary>
    /// <remarks>
    /// The original copies every column (CopyColumns, not ported); the port copies the record
    /// (CopyTo) and keeps its ID64 and serial, which CopyTo clears.
    /// </remarks>
    private bool OnItemMutated(Game game, MutatedItemJob job)
    {
        InventoryItem? item = Inventory[job.Slot];
        if (item == null)
        {
            Diagnostics.AssertFail("OnItemMutated: no item");
            return true;
        }
        if (item.TypeID != job.OldTypeID)
        {
            InstanceItem record = item.Record;
            InstanceItem copy = ItemRecords.CreateLike(record);
            record.CopyTo(copy);
            copy.ID64 = record.ID64;
            copy.Serial64 = record.Serial64;
            if (InventoryItem.Create(copy, game.Services.RefData) is not { } created)
                return false;
            Inventory.RemoveItem(job.Slot);
            Inventory.SetItem(job.Slot, created);
        }
        switch (job.Kind)
        {
            case 1:
                SendGachaNotice(game, Inventory[job.Slot], job.Reward);
                return true;
            case 2:
                return true;
            default:
                Diagnostics.AssertFail("OnItemMutated: kind " + job.Kind);
                return true;
        }
    }

    /// <summary>
    /// CGObjPC::Sub4ED910 (sub_4ED910, GObjPC.cpp:9640; interaction 18): every rented capsule
    /// (3-3-14-2, rent state 1) of the inventory from slot 13 becomes the ticket it came from again:
    /// the RefItemID from MagParam[0], the Data of an expendable from MagParam[1] (else 0); the
    /// values of its entries (two parameters each from MagParam[2], byte 0 must be 1: 'D' the data,
    /// 'M' a magic option of the parameter code and level, 'O' the plus, 'V' the variance) go into
    /// an option block (<see cref="ItemOptionBlock"/>) and the magic parameters are cleared, then
    /// CRefDropData::InitItemOptions with the block. The record is saved (flags 0x27, 0x37 for
    /// equipment, 0x2F for expendables; kind 2) and logged (0x71, the Data). False when a save
    /// fails (the rest stays), else true.
    /// </summary>
    /// <remarks>
    /// With up to two parameters the C++ zeroes each of them; with more it only sets MagParamNum 0
    /// (the old values stay in the columns until they are written over), as the port does.
    /// </remarks>
    public bool ReturnGachaCapsules(Game game)
    {
        ReferenceData refData = game.Services.RefData;
        int nCapacity = Inventory.Capacity;
        DateTime now = game.LocalNow();
        ItemOptionBlock? mutation = null;
        for (int nSlot = FirstBagSlot; nSlot < nCapacity; ++nSlot)
        {
            InventoryItem? item = Inventory[nSlot];
            if (item == null || !RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 2) || item.GetRentState(now) != 1)
                continue;
            ushort wTypeID = item.TypeID;
            InstanceItem record = item.Record;
            record.RefItemID = unchecked((int)(uint)record.GetMagParam(0));
            record.RefObj = null;
            record.ResolveRefObj(refData);
            ushort wRefTypeID = record.RefObj?.TypeID ?? 0;
            if (RefTypeID.Is(wRefTypeID, 0, 3, 3))
                record.Data = unchecked((int)(uint)record.GetMagParam(1));
            else
                record.Data = 0;

            mutation ??= new ItemOptionBlock();
            mutation.Reset();
            byte byParamNum = record.MagParamNum;
            if (byParamNum <= 2)
            {
                for (int i = 0; i < record.MagParamNum; ++i)
                {
                    if (i >= 12)
                        Diagnostics.AssertFail("CGObjPC::Sub4ED910: MagParam index");
                    record.SetMagParam(i, 0);
                }
                record.MagParamNum = 0;
            }
            else
            {
                int nValues = byParamNum - 2;
                record.MagParamNum = 0;
                int nEntry = 2;
                for (int n = ((nValues - 1) >> 1) + 1; n != 0; --n, nEntry += 2)
                    ReadGachaValue(refData, record.GetMagParam(nEntry), record.GetMagParam(nEntry + 1), mutation);
            }
            game.DropGenerator.InitItemOptions(record, mutation);

            byte byFlags = 0x27;
            if (record.RefObj == null)
                Diagnostics.AssertFail("CGObjPC::Sub4ED910: no reference");
            ushort wNewTypeID = record.RefObj?.TypeID ?? 0;
            if (RefTypeID.Is(wNewTypeID, 0, 3, 1))
                byFlags = 0x37;
            else if (RefTypeID.Is(wNewTypeID, 0, 3, 3))
                byFlags = 0x2F;
            if (!SaveMutatedItem(game, (byte)nSlot, byFlags, 2, wTypeID, null))
                return false;
            game.Services.Log.LogItem(this, null, LogOpGachaReturn, (byte)nSlot, 0xFF, unchecked((uint)record.Data), 0, null, null, 0);
        }
        return true;
    }

    /// <summary>The item log operation of a capsule that became its ticket again (0x71).</summary>
    public const byte LogOpGachaReturn = 0x71;

    // The value kinds of a capsule's entries (GACHA_VALUE_*, GObjPC.cpp:700).
    private const byte GachaValueData = (byte)'D';
    private const byte GachaValueMagicOpt = (byte)'M';
    private const byte GachaValueOptLevel = (byte)'O';
    private const byte GachaValueVariance = (byte)'V';

    // One entry of a capsule (GObjPC.cpp:9682): byte 0 must be 1, byte 1 the kind, byte 2 the
    // level, the bytes from 3 the parameter code; the second value the amount.
    private static void ReadGachaValue(ReferenceData refData, long nPacked, long nAmount, ItemOptionBlock mutation)
    {
        ulong qw = unchecked((ulong)nPacked);
        if ((byte)qw != 1)
        {
            Diagnostics.AssertFail("CGObjPC::Sub4ED910: entry");
            return;
        }
        byte byKind = (byte)(qw >> 8);
        byte byLevel = (byte)(qw >> 16);
        uint dwParam = unchecked((uint)(nPacked >> 24));
        switch (byKind)
        {
            case GachaValueData:
                mutation.Flags |= ItemOptionBlock.FlagData;
                mutation.Data = unchecked((uint)nAmount);
                break;
            case GachaValueMagicOpt:
            {
                RefMagicOptGroupByName? group = refData.MagicOpt.FindMagicOptById(dwParam);
                if (group == null)
                {
                    Diagnostics.AssertFail("CGObjPC::Sub4ED910: magic option group");
                    break;
                }
                RefMagicOptLevel? level = group.FindByMLevel(byLevel);
                if (level == null)
                {
                    Diagnostics.AssertFail("CGObjPC::Sub4ED910: magic option level");
                    break;
                }
                byte byIndex = mutation.MagParamNum;
                if (byIndex < ItemOptionBlock.MagParamCapacity)
                {
                    mutation.Flags |= ItemOptionBlock.FlagMagicOptions;
                    mutation.MagParams[byIndex] = unchecked((long)(((ulong)(uint)nAmount << 32) | level.ID));
                    mutation.MagParamNum = (byte)(byIndex + 1);
                }
                break;
            }
            case GachaValueOptLevel:
                mutation.Flags |= ItemOptionBlock.FlagOptLevel;
                mutation.OptLevel = (byte)nAmount;
                break;
            case GachaValueVariance:
                mutation.Flags |= ItemOptionBlock.FlagVariance;
                mutation.Variance = nAmount;
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::Sub4ED910: value kind " + byKind);
                break;
        }
    }
}
