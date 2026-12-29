using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The avatar operations of the storage request (CGObjPC::StorageOp_AvatarItem,
/// GObjPC_StorageManipulator.cpp:1776): 0x23 an avatar item (or devil spirit) back into the
/// inventory, 0x24 an inventory avatar item (or devil spirit) into the avatar inventory.
/// </summary>
/// <remarks>
/// The database statements are those of the chest moves (AQ_StorageUpdater::BuildChestMove, ops
/// 35 / 36); the stats of the items follow through <see cref="PlayerCharacter.ApplyEquipChanges"/>.
/// </remarks>
public static partial class StorageCommands
{
    /// <summary>TypeID_Make(3, 2, 13, 0, 1): the avatar dress (3-1-13-2).</summary>
    public const ushort TypeIdAvatarDress = 0x16AC;
    /// <summary>TYPEID_AVATAR_ATTACHMENT (GObjPC_StorageManipulator.cpp:96): the avatar attachment (3-1-13-3).</summary>
    public const ushort TypeIdAvatarAttachment = 0x1EAC;
    /// <summary>The slots of the avatar inventory the same-TypeID searches cover (5).</summary>
    private const int AvatarSearchSlots = 5;
    /// <summary>The devil spirit's period has ended (0x18F9).</summary>
    public const ushort AvatarPeriodEnded = 0x18F9;

    private static void RegisterAvatarHandlers(StorageOpHandler?[] handlers)
    {
        handlers[StorageOp.AvatarToInventory] = AvatarItem;
        handlers[StorageOp.InventoryToAvatar] = AvatarItem;
    }

    /// <summary>CGObjPC::StorageOp_AvatarItem (GObjPC_StorageManipulator.cpp:1776): 0x23 detaches, 0x24 attaches.</summary>
    public static ushort AvatarItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (update.Operation == StorageOp.AvatarToInventory)
            return DetachAvatarItem(player, update);
        if (update.Operation == StorageOp.InventoryToAvatar)
            return AttachAvatarItem(game, player, update);
        Diagnostics.AssertFail("CGObjPC::StorageOp_AvatarItem: operation " + update.Operation);
        return StorageError.Dead;
    }

    /// <summary>
    /// CGObjPC::AttachAvatarItem (sub_525950): an inventory item into the avatar slot of the
    /// update. The source must be an inventory slot (3), hold an item (0x1809) in the database
    /// (3) that may go into the slot (CheckEquipSlot); it must be an avatar item or a devil spirit
    /// with no other of its TypeID in the avatar inventory (0x180E). An attachment (3-1-13-3) needs
    /// a dress (3-1-13-2) with children (0x180E); a devil spirit past its period answers 0x18F9.
    /// </summary>
    public static ushort AttachAvatarItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        byte bySrc = update.SrcSlot;
        if (bySrc < FirstInventorySlot || bySrc >= EndInventorySlot)
            return StorageError.NotInDB;
        ItemStorage inventory = player.Inventory;
        if (inventory[bySrc] is not { } item)
            return StorageError.NoItem;
        if (item.ID64 == 0)
            return StorageError.NotInDB;
        ushort wResult = item.CheckEquipSlot(player, update.Slot, game.LocalNow());
        if (wResult != StorageError.Ok)
            return wResult;
        if (!item.IsAvatarItem && !item.IsDevilSpirit)
            return StorageError.Denied;

        ItemStorage avatars = player.AvatarInventory;
        if (avatars.FindItemHasSameTID(true, 0, AvatarSearchSlots, item.TypeID, out _) != null)
            return StorageError.Denied;
        if (RefTypeID.Is(item.TypeID, 0, 3, 1, 13, 3))
        {
            if (avatars.FindItemHasSameTID(true, 0, AvatarSearchSlots, TypeIdAvatarDress, out _) is not { } dress)
                return StorageError.Denied;
            byte byChildren = dress.RefItem?.ChildItemCount ?? 0;
            if (byChildren == 0)
                return StorageError.Denied;
            if (byChildren != 1)
                Diagnostics.AssertFail("CGObjPC::AttachAvatarItem: dress with more than one child");
        }
        if (!item.IsAvatarPeriodValid(game.UnixNow()))
            return AvatarPeriodEnded;
        return inventory.MoveItemTo(update, avatars);
    }

    /// <summary>
    /// CGObjPC::DetachAvatarItem (sub_525AC0): the avatar item of the source slot into the first
    /// empty inventory slot (0x1807 without one). A dress (3-1-13-2) takes its attachment along
    /// (<see cref="DetachAvatarAttachment"/>), which needs a second empty slot.
    /// </summary>
    public static ushort DetachAvatarItem(PlayerCharacter player, StorageUpdate update)
    {
        ItemStorage avatars = player.AvatarInventory;
        ItemStorage inventory = player.Inventory;
        if (avatars[update.SrcSlot] is not { } item)
            return StorageError.NoItem;
        if (item.ID64 == 0)
            return StorageError.NotInDB;
        if (!item.IsAvatarItem && !item.IsDevilSpirit)
            return StorageError.Denied;
        byte byFree = inventory.FindFirstEmptySlot(FirstInventorySlot);
        if (byFree == StorageOp.None)
            return StorageError.Full;
        update.Slot = byFree;
        if (byFree < FirstInventorySlot)
        {
            Diagnostics.Log(LogFlags.Fatal,
                $"Ooops! Trying to move Avatar Inventory to PC equip chest! [char: {player.Name}, from: AvatarInventory({update.SrcSlot}), to: PC Inventory({byFree})]");
            return StorageError.Dead;
        }
        if (!RefTypeID.Is(item.TypeID, 0, 3, 1, 13, 2))
            return avatars.MoveItemTo(update, inventory);

        bool bNoAttachment = avatars.FindItemHasSameTID(true, 0, avatars.Size, TypeIdAvatarAttachment, out _) == null;
        if (inventory.CountEmptySlot(FirstInventorySlot, -1) < (bNoAttachment ? 1 : 2))
            return StorageError.Full;
        ushort wResult = DetachAvatarAttachment(player, update);
        if (wResult is StorageError.NoItem or StorageError.Ok)
            return avatars.MoveItemTo(update, inventory);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::DetachAvatarAttachment (sub_525C50): the attachment (3-1-13-3) of the avatar
    /// inventory goes to an empty inventory slot other than the update's (a sub-update of
    /// operation 0x23 appended first); 0x1809 without an attachment, 0x1807 without a slot.
    /// </summary>
    private static ushort DetachAvatarAttachment(PlayerCharacter player, StorageUpdate update)
    {
        ItemStorage avatars = player.AvatarInventory;
        ItemStorage inventory = player.Inventory;
        if (avatars.FindItemHasSameTID(true, 0, avatars.Size, TypeIdAvatarAttachment, out byte byAttachSlot) == null)
            return StorageError.NoItem;
        int nFirst = FirstInventorySlot;
        byte byFree = StorageOp.None;
        if (inventory.Size > FirstInventorySlot)
        {
            for (;;)
            {
                byFree = inventory.FindFirstEmptySlot(nFirst);
                if (byFree == StorageOp.None)
                    return StorageError.Full;
                if (byFree != update.Slot)
                    break;
                // The update's own slot is taken only when it is the last one.
                nFirst = byFree + 1;
                if (nFirst >= inventory.Size)
                    break;
            }
        }
        StorageUpdate sub = new()
        {
            Operation = StorageOp.AvatarToInventory,
            Move = StorageUpdate.MoveType.Move,
            SrcSlot = byAttachSlot,
            Slot = byFree,
            PC = update.PC,
            PC2 = update.PC2,
        };
        update.Subs.Add(sub);
        // The target slot is empty, so the move keeps the slot the sub-update was appended with.
        return avatars.MoveItemTo(sub, inventory);
    }
}
