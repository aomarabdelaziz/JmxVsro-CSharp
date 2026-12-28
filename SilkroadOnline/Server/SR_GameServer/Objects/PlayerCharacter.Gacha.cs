using JmxVsro.GameServer.Items;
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

    private static int s_nGachaReturnNoted;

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
            InstanceItem copy = new();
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
    /// (3-3-14-2, rent state 1) of the inventory from slot 13 becomes the ticket it came from again.
    /// True when there is none.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the change of a capsule needs CRefDropData::InitItemOptions with an option
    /// block (ITEM_OPTION_BLOCK: the data, magic options, plus and variance of the capsule), which
    /// the drop generator of the port does not have; a player with a rented capsule gets false (the
    /// NPC answers 5, as for a failed save) and the step is noted once.
    /// </remarks>
    public bool ReturnGachaCapsules(Game game)
    {
        int nCapacity = Inventory.Capacity;
        DateTime now = game.LocalNow();
        for (int nSlot = FirstBagSlot; nSlot < nCapacity; ++nSlot)
        {
            InventoryItem? item = Inventory[nSlot];
            if (item == null || !RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 2) || item.GetRentState(now) != 1)
                continue;
            NoteOnce(ref s_nGachaReturnNoted, "CGObjPC::Sub4ED910 (a rented gacha capsule becomes its ticket again: InitItemOptions with an option block)");
            return false;
        }
        return true;
    }
}
