using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Consumables;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The item use request 0x704C of a player (CGObjPC::OnUseItemReq, GObjPC_MsgHandler.cpp:3017,
/// 0x510980): {BYTE slot, WORD TypeID} and what the item's use reads; the answer 0xB04C and the
/// notice 0x305C to the region.
/// </summary>
public static class UseItemCommands
{
    /// <summary>MSG_USE_ITEM_REQ.</summary>
    public const ushort MsgUseItemReq = 0x704C;
    /// <summary>MSG_USE_ITEM_ACK: {1, slot, WORD count left, WORD TypeID} or {2, WORD error}.</summary>
    public const ushort MsgUseItemAck = 0xB04C;
    /// <summary>QB_USE_ITEM: the quest block of item use.</summary>
    public const uint QuestBlockUseItem = 8;
    /// <summary>MSG_USE_ITEM_REGION: {DWORD game ID, DWORD RefObjID} to the region.</summary>
    public const ushort MsgUseItemRegion = 0x305C;

    /// <summary>USE_ITEM_FIRST_SLOT: the first inventory slot an item may be used from (13 .. 111).</summary>
    public const byte FirstSlot = 13;
    /// <summary>USE_ITEM_SLOT_RANGE: the slots after the first.</summary>
    public const byte SlotRange = 0x62;
    /// <summary>LOG_OP_USE_ITEM: the item log operation of a used cash item.</summary>
    public const byte LogOpUseItem = 0x10;
    /// <summary>The DelItem_EXT byte (+08) of the delete of a used-up stack.</summary>
    public const byte DeleteBy08 = 2;

    /// <summary>The errors of 0xB04C (USE_ITEM_ERR_*).</summary>
    public static class Error
    {
        public const ushort Slot = 0x1806, NoItem = 0x1809, Count = 0x1814, Delete = 0x1811, State = 0x1835,
            Rent = 0x183D, CantUse = 0x183E, CoolTime = 0x185B, Blocked = 0x185F, Life = 0x1889,
            Guild = 0x18CB, Siege = 0x18F3;
    }

    /// <summary>Registers the request in the player's table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(MsgUseItemReq, OnUseItemRequest);

    /// <summary>
    /// CGObjPC::OnUseItemReq (0x510980): the request of a client that did not encode it is logged
    /// ("Not Encoded Item Request") and the player disconnected, and the item is still used. Refused:
    /// a stall state other than 0 / 1 (0x1835), a player held by a database job (2), a slot outside
    /// 13 .. 111 (0x1806), no item (0x1809), a rented item out of its period (0x183D), a player who
    /// is not alive (0x1889; a dead player may use the 3-3-13 TypeID4 6 items), an item that may not
    /// be used (0x183E), another TypeID or an item without ID64 (3), an empty stack (asserted, the
    /// count becomes 1, 0x1814), a running cool time (0x185B), a quest / event item (TypeID3 9 or 15)
    /// in a siege world (0x18F3, the player stopped first) or one no quest or flag event takes (2),
    /// an unmet level (the requirement's error), a guild point item of a player who is not the guild
    /// master (0x18CB). Then the item is used (DoJob) while it is locked; a used cash item (and the
    /// 3-3-12 TypeID4 1 .. 3, 3-3-1-8 items, not 3-3-1-1 / 3-3-1-2) is logged (operation 0x10); the
    /// stack keeps the count left, or the last item is deleted (DelItem_EXT; 0x1811 when it fails);
    /// the answer is {1, slot, count, TypeID}, 0x305C goes to the region and the cool time starts.
    /// </summary>
    /// <remarks>
    /// A stone buff refuses first (0x183E, the packet unread), the quest block 8 after the encoding
    /// check (0x185F). A quest or event item (3-3-9 / 3-3-15) is offered to the quests
    /// (Quest::CQuestManager::RaiseUseItemEvent); none taking it answers 2. The region notice carries the source DoJob leaves (the player, or the pet of
    /// a pet item). A flag event item (SPECIAL_FLAG_FLAG_EVENT) adds the
    /// player to the flag event participants and the use goes on. The use events (event 12, kinds 0
    /// and 2) fire on the player's event handlers (FireUseItemEvent). A GP item
    /// needs the guild master (else 0x18CB). An item of the
    /// inventory always has its owner (SPECIAL_FLAG_OWNED). The item lock (SetItemLock) guards
    /// nothing in the port: no other path reaches the item during DoJob.
    /// </remarks>
    public static void OnUseItemRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.SkillBlock.StoneBuff != null)
        {
            player.SendError(MsgUseItemAck, Error.CantUse);
            return;
        }
        if (!msg.IsEncrypted)
        {
            game.DisconnectPlayer(player, 4);
            Diagnostics.Log(LogFlags.Fatal, $"Not Encoded Item Request ({player.Name})");
        }
        if (player.IsQuestBlocked(QuestBlockUseItem))
        {
            msg.SkipRemaining();
            player.SendError(MsgUseItemAck, Error.Blocked);
            return;
        }
        if (player.StallState is not (0 or 1))
        {
            msg.SkipRemaining();
            player.SendError(MsgUseItemAck, Error.State);
            return;
        }
        if (player.AsyncQueryPending)
        {
            msg.SkipRemaining();
            player.SendError(MsgUseItemAck, 2);
            return;
        }

        int nCount = 0;
        byte bySlot = msg.ReadByte();
        ushort wTypeID = msg.ReadUInt16();
        if (unchecked((byte)(bySlot - FirstSlot)) > SlotRange)
        {
            SendUseItemError(game, player, msg, Error.Slot);
            return;
        }
        if (player.Inventory[bySlot] is not { } item)
        {
            SendUseItemError(game, player, msg, Error.NoItem);
            return;
        }
        if (item.GetRentState(game.LocalNow()) != 1)
        {
            SendUseItemError(game, player, msg, Error.Rent);
            return;
        }
        // The use event of kind 0 (EVENT_USE_ITEM): a handler that takes it answers the error 1
        // (the result's starting value).
        if (!player.IsEventBlocked(Events.GameEvents.KindBefore, Events.GameEvents.UseItem)
            && FireUseItemEvent(player, Events.GameEvents.KindBefore, item))
        {
            SendUseItemError(game, player, msg, 1);
            return;
        }

        ushort wItemTypeID = item.TypeID;
        bool bJobItem = IsTypeID3_3_13(wItemTypeID) && (wItemTypeID & 0xF800) == 0x3000;
        if (player.LifeState != 1 && (player.LifeState != 2 || !bJobItem))
        {
            msg.SkipRemaining();
            SendUseItemError(game, player, msg, Error.Life);
            return;
        }
        RefObjItem? refItem = item.RefItem;
        if (refItem == null || (refItem.Flags & RefObjFlags.CanUse) == 0)
        {
            SendUseItemError(game, player, msg, Error.CantUse);
            return;
        }
        if (wItemTypeID != wTypeID || !item.HasID64)
        {
            SendUseItemError(game, player, msg, 3);
            return;
        }
        if (item.IsExpendable && item.Record.Data <= 0)
        {
            Diagnostics.AssertFail("CGObjPC::OnUseItemReq: empty stack");
            item.StockCount = 1;
            SendUseItemError(game, player, msg, Error.Count);
            return;
        }
        uint dwNow = game.TickCount;
        if (refItem.CoolTime != 0 && !player.CoolTimes.IsCoolTimeOver(refItem.CoolTimeID, (uint)item.Record.RefItemID, dwNow, game))
        {
            SendUseItemError(game, player, msg, Error.CoolTime);
            return;
        }
        if (RefTypeID.Is(wItemTypeID, 0, 3, 3, 9) || RefTypeID.Is(wItemTypeID, 0, 3, 3, 15))
        {
            player.StopMove(player.Movement.MoveAngle, true);
            if (game.IsSiegeWorld(player.WorldID))
            {
                SendUseItemError(game, player, msg, Error.Siege);
                return;
            }
            // SPECIAL_FLAG_FLAG_EVENT: CFlagWorldManager::AddEventParticipant (the use goes on);
            // otherwise Quest::CQuestManager::RaiseUseItemEvent: a quest must take the use (else 2).
            if ((refItem.SpecialFlag1 & 2) != 0)
            {
                if (!World.FlagEvent.FlagWorldManager.AddEventParticipant(game, player))
                {
                    SendUseItemError(game, player, msg, 2);
                    return;
                }
            }
            else if (!game.Quests.RaiseUseItemEvent(player, item))
            {
                SendUseItemError(game, player, msg, 2);
                return;
            }
        }
        if (!item.CheckReqLevel(player, out ushort wReqError))
        {
            SendUseItemError(game, player, msg, wReqError);
            return;
        }
        if (refItem.GP > 0)
        {
            // The guild master check (CGuildCommon::IsMemberMaster).
            if (player.Guild is not { } guild || !guild.IsMemberMaster(player.CharID))
            {
                SendUseItemError(game, player, msg, Error.Guild);
                return;
            }
        }

        uint dwRefObjID = (uint)item.Record.RefItemID;
        long nSerial = item.Record.Serial64;
        uint dwSourceID = player.GameID;
        ushort wResult = ItemUse.DoJob(game, player, item, msg, ref nCount, ref dwSourceID);
        // The use event of kind 2: a handler that takes it answers DoJob's result.
        if (!player.IsEventBlocked(Events.GameEvents.KindAfter, Events.GameEvents.UseItem)
            && FireUseItemEvent(player, Events.GameEvents.KindAfter, item))
        {
            SendUseItemError(game, player, msg, wResult);
            return;
        }
        if (wResult == UseItemResult.Ok && IsLoggedUse(wItemTypeID))
            game.Services.Log.LogItem(player, null, LogOpUseItem, bySlot, 0xFF, unchecked((uint)nCount), dwRefObjID, null, null, 0);
        if (nCount != 0)
        {
            if (wResult != UseItemResult.Ok)
            {
                SendUseItemError(game, player, msg, wResult);
                return;
            }
            SetStockCount(item, nCount);
        }
        // The last item of the stack is deleted whatever DoJob answered. DelItem_EXT writes its
        // result into the low WORD of the same variable, so a successful delete makes it 1.
        else if (!game.DeleteWholeInventoryItem(player, bySlot, DeleteBy08, out ushort wDeleteResult))
        {
            SendUseItemError(game, player, msg, Error.Delete);
            return;
        }
        else
            wResult = wDeleteResult;
        if (wResult != UseItemResult.Ok)
        {
            SendUseItemError(game, player, msg, wResult);
            return;
        }

        if (player.AllocClientMsg(MsgUseItemAck) is { } ack)
        {
            ack.WriteByte(1).WriteByte(bySlot).WriteUInt16(unchecked((ushort)nCount)).WriteUInt16(wItemTypeID);
            player.SendClientMsg(ack);
        }
        Msg notice = new(MsgUseItemRegion);
        notice.WriteUInt32(dwSourceID).WriteUInt32(dwRefObjID);
        player.SendToBlock(notice);
        if (refItem.CoolTime != 0)
            player.CoolTimes.StartItemCoolTime(dwRefObjID, refItem.CoolTimeID, refItem.CoolTime, nSerial, dwNow, game, player);
    }

    /// <summary>FireUseItemEvent (GObjPC_MsgHandler.cpp): the use event of the kind with {player, item}; true when a handler took it (3).</summary>
    private static bool FireUseItemEvent(PlayerCharacter player, int nKind, InventoryItem item)
    {
        Events.GameEventArg arg = new();
        arg.WriteObject(player).WriteObject(item);
        return player.FireEvent(nKind, Events.GameEvents.UseItem, arg) == Events.GameEvents.Handled;
    }

    /// <summary>
    /// SendUseItemError (loc_511150): the rest of the request is skipped and {2, WORD error}
    /// answered; a broken stack count (0x1814) or a failed delete (0x1811) is logged and disconnects
    /// the player.
    /// </summary>
    public static void SendUseItemError(Game game, PlayerCharacter player, Msg msg, ushort wResult)
    {
        msg.SkipRemaining();
        player.SendError(MsgUseItemAck, wResult);
        if (wResult is Error.Count or Error.Delete)
        {
            Diagnostics.Log(LogFlags.Warning, $"PC::UseItem error occurred!! [error_code: {wResult}]");
            game.DisconnectPlayer(player, 4);
        }
    }

    /// <summary>TypeID_Is3_3_13 (GItem.h): an item of TypeID 3-3-13 (not bionic).</summary>
    public static bool IsTypeID3_3_13(ushort w) => RefTypeID.Is(w, 0, 3, 3, 13);

    /// <summary>
    /// The use that is logged (operation 0x10): a cash item (TypeID_IsCashItem: TypeID1 3 with the
    /// cash bit, sub_47ED60), a 3-3-12 item of TypeID4 1 .. 3 (sub_51DC70) or a 3-3-1-8 item
    /// (sub_51DC30); never a 3-3-1-1 or 3-3-1-2 item.
    /// </summary>
    public static bool IsLoggedUse(ushort w)
    {
        bool bCash = (w & 2) == 0 && (w & 0x1C) == 0xC && (w & 1) != 0;
        bool bGuildItem = RefTypeID.Is(w, 0, 3, 3, 12) && (w >> 11) is 1 or 2 or 3;
        bool bLogged = bCash || bGuildItem || RefTypeID.Is(w, 0, 3, 3, 1, 8);
        return bLogged && !RefTypeID.Is(w, 0, 3, 3, 1, 1) && !RefTypeID.Is(w, 0, 3, 3, 1, 2);
    }

    /// <summary>
    /// CGItem::SetStockCount (slot 315): the count of an expendable (CGItemExpendable: a negative
    /// count asserts and becomes 0); equipment and COS items keep no count (their slot does nothing).
    /// </summary>
    private static void SetStockCount(InventoryItem item, int nCount)
    {
        if (!item.IsExpendable)
            return;
        if (nCount < 0)
        {
            Diagnostics.AssertFail("CGItemExpendable::SetStockCount: negative");
            nCount = 0;
        }
        item.Record.Data = nCount;
    }
}
