using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The storage request 0x7034 of a player (CGObjPC::StorageOperation, GObjPC_MsgHandler.cpp:2512)
/// and its operation handlers (g_apfnPCStorageOp, GObjPC_StorageManipulator.cpp).
/// </summary>
public static partial class StorageCommands
{
    /// <summary>The storage request (MSG_STORAGE_REQ); the answer is <see cref="PlayerCharacter.MsgStorageUpdate"/>.</summary>
    public const ushort MsgStorageReq = 0x7034;

    /// <summary>SLOT_FIRST_INVENTORY: the first slot after the equipment.</summary>
    public const byte FirstInventorySlot = 13;
    /// <summary>SLOT_END_INVENTORY: the end of the slots an inventory move may use.</summary>
    public const byte EndInventorySlot = 0x70;
    /// <summary>SLOT_JOB: the equipment slot of the job suit.</summary>
    public const byte JobSlot = 8;

    /// <summary>The handler of a storage operation: <see cref="StorageError.Ok"/> or the error.</summary>
    public delegate ushort StorageOpHandler(Game game, PlayerCharacter player, StorageUpdate update);

    // g_apfnPCStorageOp (PC_STORAGE_OP_TABLE_INIT): the operations the original handles (0x00 ..
    // 0x0D, 0x10 .. 0x14, 0x17, 0x18, 0x1A, 0x1B, 0x1D .. 0x21, 0x23, 0x24, 0x27, 0x28, 0x2A,
    // 0x2B); the null slots are refused as the original refuses them (the buy back 0x22 has its own
    // request, 0x7168).
    private static readonly StorageOpHandler?[] s_handlers = BuildHandlers();

    private static StorageOpHandler?[] BuildHandlers()
    {
        var handlers = new StorageOpHandler?[StorageOp.Count];
        handlers[StorageOp.InventoryMove] = MoveItem;
        handlers[StorageOp.PetMove] = MoveItem;
        handlers[StorageOp.TradeAdd] = TradeAddItem;
        handlers[StorageOp.TradeRemove] = TradeRemoveItem;
        handlers[StorageOp.TradeSetGold] = TradeSetGold;
        handlers[StorageOp.BuySilkmall] = MallCommands.BuySilkmallItem;
        RegisterChestHandlers(handlers);
        RegisterGuildChestHandlers(handlers);
        RegisterShopHandlers(handlers);
        RegisterAlliedPetHandlers(handlers);
        RegisterAvatarHandlers(handlers);
        handlers[StorageOp.Pick] = PickItem;
        handlers[StorageOp.PetPick] = PickItem;
        handlers[StorageOp.Drop] = DropItem;
        handlers[StorageOp.PetDrop] = DropItem;
        handlers[StorageOp.ServerDrop] = DropItem;
        handlers[StorageOp.DropGold] = DropGold;
        handlers[StorageOp.PushToLinkedStorage] = PushToLinkedStorage;
        handlers[StorageOp.PopFromLinkedStorage] = PopFromLinkedStorage;
        handlers[StorageOp.CheckItemData] = CheckItemData;
        return handlers;
    }

    /// <summary>Registers the request in both tables (the character's and the player's share the handler, as in the original).</summary>
    public static void RegisterCharacter(PlayerCommandTable table) => table.RegisterCharacter(MsgStorageReq, OnStorageRequest);

    /// <inheritdoc cref="RegisterCharacter"/>
    public static void RegisterPlayer(PlayerCommandTable table) => table.RegisterPlayer(MsgStorageReq, OnStorageRequest);

    /// <summary>
    /// CGObjPC::StorageOperation (0x7034): the player stops; the update is read and checked (busy,
    /// dead, the refused operations, the stall state, state 0x13), the operation's handler runs,
    /// and the update is posted to the database; its job answers 0xB034. Operations 4 / 5 / 0x0A /
    /// 0x0D answer at once, 0x1A / 0x1B not at all. An error answers {2, error}; a post failure
    /// also disconnects the player.
    /// </summary>
    /// <remarks>
    /// A move (operation 0) from or to an equipment slot is busy in the motion state 15 or under a
    /// stone buff; while casting, a shield into slot 7 or anything into slot 6 is busy. The world's
    /// check of the job slot (CGameWorld::CheckEquipItem) always passes: no world overrides it.
    /// The chest and guild chest gold go back after a failed post.
    /// </remarks>
    public static void OnStorageRequest(Game game, PlayerCharacter player, Msg msg)
    {
        player.StopMove(player.Movement.MoveAngle, true);
        StorageUpdate update = new();
        update.Read(msg);

        ushort wResult = 0;
        byte byOperation = update.Operation;
        if ((player.MotionState == 15 || player.SkillBlock.StoneBuff != null) && byOperation == StorageOp.InventoryMove
            && (update.SrcSlot < FirstInventorySlot || update.Slot < FirstInventorySlot))
            wResult = StorageError.Busy;
        else if (player.LifeState == 2 && byOperation != StorageOp.BuySilkmall && byOperation != StorageOp.ServerDrop)
            wResult = StorageError.Dead;
        else if (byOperation is 0x0E or 0x0F or 0x15 or 0x16 or 0x22)
            wResult = StorageError.PostFailed;
        else if (byOperation == StorageOp.ServerDrop)
        {
            // Only an operation 0x17 the server made itself (no session) passes.
            if (msg.SessionId != 0)
                wResult = StorageError.PostFailed;
        }
        else
        {
            if (byOperation == StorageOp.InventoryMove && player.IsCasting)
            {
                if (update.Slot == 7)
                {
                    if (player.Inventory[update.SrcSlot] is { IsShield: true })
                        wResult = StorageError.Busy;
                }
                else if (update.Slot == 6)
                {
                    wResult = StorageError.Busy;
                }
            }
            // An operation without handler is refused like one out of range.
            if (wResult == 0 && (byOperation >= StorageOp.Count || s_handlers[byOperation] == null))
                wResult = StorageError.InvalidOp;
        }

        if (wResult == 0)
        {
            byte byState = player.StallState;
            if (byState == 4)
                wResult = StorageError.Busy;
            else if (byState is 2 or 7 && update.Operation is not (StorageOp.TradeAdd or StorageOp.TradeRemove or StorageOp.TradeSetGold))
                wResult = StorageError.Busy;
        }

        if (wResult == 0)
        {
            if (player.State13 != 0)
            {
                player.ClearStateByte13();
                wResult = StorageError.Denied;
            }
            else
            {
                update.PC = player;
                update.PC2 = player;
                wResult = s_handlers[update.Operation]!(game, player, update);
                DateTime now = game.LocalNow();
                if (!player.CheckEquipsetIntegrity(game.Services.RefData, now) || !player.CheckAvatarsetIntegrity(game.Services.RefData, now))
                {
                    game.DisconnectPlayer(player, 4);
                    return;
                }
                if (wResult == StorageError.Silent)
                    return;
                if (wResult == StorageError.Ok)
                {
                    switch (update.Operation)
                    {
                        case StorageOp.TradeAdd:
                        case StorageOp.TradeRemove:
                        case StorageOp.DropGold:
                        case StorageOp.TradeSetGold:
                            if (player.AllocClientMsg(PlayerCharacter.MsgStorageUpdate) is { } ack)
                            {
                                ack.WriteByte(1);
                                update.Write(ack, true);
                                player.SendClientMsg(ack);
                            }
                            return;
                        case StorageOp.FromAlliedPet:
                        case StorageOp.ToAlliedPet:
                            return;
                    }
                    wResult = player.ApplyEquipChanges(update, game.SkillEngine);
                    if (wResult == StorageError.Ok)
                    {
                        wResult = game.PostStorageUpdate(player, update);
                        if (wResult == StorageError.Ok)
                            return;
                        GiveBackChestGold(game, player, update);
                        GiveBackGuildChestGold(game, player, update);
                    }
                }
            }
        }

        msg.SkipRemaining();
        player.SendError(PlayerCharacter.MsgStorageUpdate, wResult);
        if (wResult == StorageError.PostFailed)
        {
            Diagnostics.Log(LogFlags.Warning,
                $"PC::StorageOperation posting AsyncQuery failed. will be disconnected!!! [op: {update.Operation}][MsgProcState: {(player.AsyncQueryPending ? 1 : 0)}]");
            game.DisconnectPlayer(player, 4);
        }
    }

    /// <summary>
    /// CGObjPC::StorageOp_MoveItem (GObjPC_StorageManipulator.cpp:1096) for operation 0: a move
    /// inside the inventory (<see cref="ItemStorage.MoveItemInside"/>); an equipment slot as the
    /// source needs an inventory slot as the target and the other way round (else
    /// <see cref="StorageError.InvalidOp"/>).
    /// </summary>
    /// <remarks>
    /// Operation 0x10 moves inside the inventory of the player's COS of the game ID Dw30 (none:
    /// <see cref="StorageError.InvalidOp"/>), which becomes m_pPC2, the owner of the storage; any
    /// other operation is asserted and answers <see cref="StorageError.InvalidOp"/>.
    /// </remarks>
    public static ushort MoveItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (update.Operation != StorageOp.InventoryMove)
        {
            if (update.Operation != StorageOp.PetMove)
            {
                Diagnostics.AssertFail("CGObjPC::StorageOp_MoveItem: operation " + update.Operation);
                return StorageError.InvalidOp;
            }
            if (player.CosMgr.FindCos(update.Dw30) is not { } cos)
                return StorageError.InvalidOp;
            update.PC2 = cos;
            return cos.Inventory.MoveItemInside(update, game.Services.RefData);
        }
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        if (bySrc < FirstInventorySlot)
        {
            if (byDst < FirstInventorySlot || byDst >= EndInventorySlot)
                return StorageError.InvalidOp;
            return bySrc == JobSlot ? DetachJobEquipItem(game, player, update) : DetachEquipItem(game, player, update);
        }
        if (bySrc >= EndInventorySlot || byDst < FirstInventorySlot || byDst >= EndInventorySlot)
        {
            if (bySrc >= EndInventorySlot || byDst >= FirstInventorySlot)
                return StorageError.InvalidOp;
            return byDst == JobSlot ? AttachJobEquipItem(game, player, update) : AttachEquipItem(game, player, update);
        }
        return player.Inventory.MoveItemInside(update, game.Services.RefData);
    }
}
