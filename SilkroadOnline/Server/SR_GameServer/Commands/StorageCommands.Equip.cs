using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The equipment moves of operation 0 (GObjPC_StorageManipulator.cpp): putting items on and
/// taking them off, with the other hand's item and the ammunition moved along as sub-updates.
/// </summary>
public static partial class StorageCommands
{
    /// <summary>The equipment slots of the hands.</summary>
    public const byte WeaponSlot = 6, ShieldSlot = 7;

    private const byte NoSlot = 0xFF;
    private const string ManipulatorSource = @"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\GObjPC_StorageManipulator.cpp";

    /// <summary>
    /// LogAbuser (GObjPC_StorageManipulator.cpp:156): "function, source, line, name" appended to
    /// InteractionAbuser.log.
    /// </summary>
    private static void LogAbuser(string function, int nLine, PlayerCharacter player) =>
        Log.AppendTimestampedLine("InteractionAbuser.log", $"{function}, {ManipulatorSource}, {nLine}, {player.Name}");

    // InitSubUpdate: a sub-update of operation 0 with the players of the update.
    private static StorageUpdate SubUpdate(StorageUpdate update, byte byMove, byte bySrc, byte byDst) =>
        new() { Operation = StorageOp.InventoryMove, Move = byMove, SrcSlot = bySrc, Slot = byDst, PC = update.PC, PC2 = update.PC2 };

    private static void Move(ItemStorage inventory, StorageUpdate update)
    {
        update.Move = StorageUpdate.MoveType.Move;
        inventory.MoveItem(update.SrcSlot, update.Slot);
    }

    private static void Swap(ItemStorage inventory, StorageUpdate update)
    {
        update.Move = StorageUpdate.MoveType.Swap;
        inventory.SwapItem(update.SrcSlot, update.Slot);
    }

    /// <summary>
    /// CGObjPC::AttachJobEquipItem (sub_524950): an inventory item into the job slot 8: job
    /// equipment (0x180E) in the database (3), an empty slot (0x1846), the slot and equip checks.
    /// </summary>
    /// <remarks>A job suit waits for its change (SendJobSuitChange, 0x3041): it comes with the jobs (Phase 6).</remarks>
    public static ushort AttachJobEquipItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        if (bySrc == byDst)
            return StorageError.BadSlot;
        ItemStorage inventory = player.Inventory;
        if (bySrc >= inventory.Size || byDst >= inventory.Size)
            return StorageError.BadSlot;
        if (inventory[bySrc] is not { } item)
            return StorageError.NoItem;
        if (item.ID64 == 0)
            return StorageError.NotInDB;
        if (!item.IsJobEquip)
            return StorageError.Denied;
        if (inventory[byDst] != null)
            return 0x1846;
        DateTime now = game.LocalNow();
        ushort wResult = item.CheckEquipSlot(player, byDst, now);
        if (wResult != StorageError.Ok)
            return wResult;
        if (!item.CheckEquip(now, out wResult))
            return wResult;
        if (item.IsJobSuit)
            return Pending(game, player, update); // SendJobSuitChange (Phase 6)
        Move(inventory, update);
        return StorageError.Ok;
    }

    /// <summary>
    /// CGObjPC::DetachJobEquipItem (sub_524B20): the item of the job slot 8 into the first empty
    /// inventory slot: not in state 0x13 (0x1847), job equipment (0x180E), a free slot (0x1807),
    /// the unequip check.
    /// </summary>
    /// <remarks>A job suit waits for its change (SendJobSuitChange): it comes with the jobs (Phase 6).</remarks>
    public static ushort DetachJobEquipItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        if (bySrc == byDst)
            return StorageError.BadSlot;
        ItemStorage inventory = player.Inventory;
        if (bySrc >= inventory.Size || byDst >= inventory.Size)
            return StorageError.BadSlot;
        if (player.State13 != 0)
            return 0x1847;
        if (inventory[bySrc] is not { } item)
            return StorageError.NoItem;
        if (!item.IsJobEquip)
            return StorageError.Denied;
        byte byFree = inventory.FindFirstEmptySlot(FirstInventorySlot);
        if (byFree == NoSlot)
            return StorageError.Full;
        if (!item.CheckUnequip(out ushort wResult))
            return wResult;
        if (item.IsJobSuit)
            return Pending(game, player, update); // SendJobSuitChange (Phase 6)
        update.Slot = byFree;
        Move(inventory, update);
        return StorageError.Ok;
    }

    /// <summary>
    /// CGObjPC::AttachEquipItem (sub_524CD0): an inventory item into an equipment slot (0 .. 12
    /// but 8). Armour must match the kind worn (robes or not, 0x1832) and swaps with the item of
    /// the slot; accessories swap; a weapon, a shield or bullets may move the other hand's item out
    /// (a sub-update) and, for a bow or a crossbow, fetch the matching ammunition from the inventory.
    /// </summary>
    /// <remarks>A siege weapon needs the guild member's siege authority (the reference's Params[4]), else 0x18E0.</remarks>
    public static ushort AttachEquipItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.StallState is 2 or 7)
        {
            Diagnostics.AssertFail("CGObjPC::AttachEquipItem: stall state");
            LogAbuser("CGObjPC::AttachEquipItem", 1584, player);
            return StorageError.PostFailed;
        }
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        if (bySrc == byDst)
            return StorageError.BadSlot;
        ItemStorage inventory = player.Inventory;
        int nSize = inventory.Size;
        if (bySrc >= nSize || byDst >= nSize || bySrc < FirstInventorySlot || (byDst >= FirstInventorySlot && byDst < EndInventorySlot))
            return StorageError.BadSlot;
        if (inventory[bySrc] is not { } item)
            return StorageError.NoItem;
        if (!item.HasID64)
            return StorageError.NotInDB;
        if (!item.IsEquip && !item.IsBullet)
            return StorageError.Denied;
        ushort wResult = item.CheckEquipSlot(player, byDst, game.LocalNow());
        if (wResult != StorageError.Ok)
            return wResult;

        if (item.IsArmor)
            return AttachArmor(inventory, item, update);
        if (item.IsAccessory)
        {
            if (inventory[byDst] != null)
                Swap(inventory, update);
            else
                Move(inventory, update);
            return StorageError.Ok;
        }
        if (!item.IsHandEquip)
            return StorageError.Denied;

        InventoryItem? weapon = inventory[WeaponSlot];
        InventoryItem? shield = inventory[ShieldSlot];
        bool bRanged = item.IsBow || item.IsCrossBow;
        byte byAmmoSlot = NoSlot;
        if (bRanged)
        {
            ushort wAmmoTypeID = RefTypeID.Pack(0, 0, 3, 3, 4, (byte)(item.IsBow ? 1 : 2));
            inventory.FindItemHasSameTID(true, FirstInventorySlot, inventory.Capacity, wAmmoTypeID, out byAmmoSlot);
        }
        byte byFree = inventory.FindFirstEmptySlot(FirstInventorySlot);
        bool bRoom = weapon == null || byFree != NoSlot;

        if (!item.IsBullet && !item.IsShield)
            return AttachWeapon(player, item, update, inventory, weapon, shield, bRanged, byAmmoSlot, byFree, bRoom);
        return AttachShieldOrBullets(item, update, inventory, weapon, shield, byFree, bRoom);
    }

    // The armour part of AttachEquipItem (the worn armour is slots 0 .. 5).
    private static ushort AttachArmor(ItemStorage inventory, InventoryItem item, StorageUpdate update)
    {
        int nWorn = inventory.CountItem(0, 6, true);
        bool bMove;
        if (nWorn == 0)
        {
            if (inventory[update.Slot] != null)
            {
                Diagnostics.AssertFail("CGObjPC::AttachEquipItem: armour slot taken");
                return 0x180A;
            }
            bMove = true;
        }
        else
        {
            InventoryItem? worn = inventory.GetFirstItem(6, out byte byWornSlot);
            if (worn == null)
            {
                Diagnostics.AssertFail("CGObjPC::AttachEquipItem: no worn armour");
                return StorageError.Dead;
            }
            if (!worn.IsCompatibleWith(item))
            {
                if (nWorn == 1 && byWornSlot == update.Slot)
                {
                    Swap(inventory, update);
                    return StorageError.Ok;
                }
                return 0x1832;
            }
            bMove = inventory[update.Slot] == null;
        }
        if (bMove)
            Move(inventory, update);
        else
            Swap(inventory, update);
        return StorageError.Ok;
    }

    // The weapon part of AttachEquipItem: the shield or bullets of slot 7 may go out (to the free
    // slot, or swapped with the ammunition), or the ammunition comes into slot 7.
    private static ushort AttachWeapon(PlayerCharacter player, InventoryItem item, StorageUpdate update, ItemStorage inventory, InventoryItem? weapon,
                                       InventoryItem? shield, bool bRanged, byte byAmmoSlot, byte byFree, bool bRoom)
    {
        bool bMoveShield = false;
        if (shield != null)
        {
            if (bRanged)
            {
                if (shield.IsShield)
                {
                    if (bRoom)
                    {
                        bMoveShield = true;
                        if (byFree == NoSlot)
                            byFree = update.SrcSlot;
                    }
                    else if (byAmmoSlot != NoSlot)
                        bMoveShield = true;
                    else
                        return StorageError.Full;
                }
            }
            else if (item.RefItem!.TwoHanded != 1)
            {
                if (bRoom)
                {
                    if (shield.IsBullet)
                        bMoveShield = true;
                    else if (!shield.IsShield)
                        Diagnostics.AssertFail("CGObjPC::AttachEquipItem: slot 7 holds neither a shield nor bullets");
                }
                else if (!shield.IsShield)
                    return StorageError.Full;
            }
            else if (bRoom)
            {
                if (byFree == NoSlot)
                    byFree = update.SrcSlot;
                bMoveShield = true;
            }
            else
                return StorageError.Full;
        }

        if (bRanged && byAmmoSlot != NoSlot && shield == null && inventory[byAmmoSlot] is not { HasID64: true })
            return StorageError.NotInDB;
        if (item.IsWeaponType16)
        {
            // A siege weapon needs the siege authority of the reference (the low byte of Params[4]).
            if (item.RefItem is not { } refSiege || player.Guild?.FindMember(player.CharID) is not { } member)
                return 0x18E0;
            if ((member.GetSiegeAuthority() & unchecked((byte)refSiege.Params[4].Param)) == 0)
                return 0x18E0;
        }
        if (weapon != null)
            Swap(inventory, update);
        else
            Move(inventory, update);

        if (bMoveShield)
        {
            StorageUpdate sub;
            if (bRanged && byAmmoSlot != NoSlot)
            {
                sub = SubUpdate(update, StorageUpdate.MoveType.Swap, ShieldSlot, byAmmoSlot);
                inventory.SwapItem(ShieldSlot, byAmmoSlot);
            }
            else
            {
                sub = SubUpdate(update, StorageUpdate.MoveType.Move, ShieldSlot, byFree);
                inventory.MoveItem(ShieldSlot, byFree);
            }
            update.Subs.Add(sub);
        }
        else if (bRanged && byAmmoSlot != NoSlot && shield == null)
        {
            update.Subs.Add(SubUpdate(update, StorageUpdate.MoveType.Move, byAmmoSlot, ShieldSlot));
            inventory.MoveItem(byAmmoSlot, ShieldSlot);
        }
        return StorageError.Ok;
    }

    // The shield / bullets part of AttachEquipItem: a shield sends a two-handed weapon out, bullets
    // need the matching bow or crossbow; an empty stack of bullets in slot 7 is removed first.
    private static ushort AttachShieldOrBullets(InventoryItem item, StorageUpdate update, ItemStorage inventory, InventoryItem? weapon,
                                                InventoryItem? shield, byte byFree, bool bRoom)
    {
        bool bMoveWeapon = false;
        if (!item.IsBullet)
        {
            if (weapon != null && weapon.RefItem!.TwoHanded == 1)
            {
                if ((weapon.IsBow || weapon.IsCrossBow) && shield != null)
                {
                    if (!shield.IsBullet)
                        Diagnostics.AssertFail("CGObjPC::AttachEquipItem: a bow with a shield");
                    if (!bRoom)
                        return StorageError.Full;
                }
                bMoveWeapon = true;
                if (byFree == NoSlot)
                    byFree = update.SrcSlot;
            }
        }
        else if (weapon != null && ((weapon.IsBow && item.IsArrow) || (weapon.IsCrossBow && item.IsBolt)))
        {
            if (byFree == NoSlot)
                byFree = update.SrcSlot;
        }
        else
            return StorageError.Denied;

        InventoryItem? other = shield;
        if (other == null)
            Move(inventory, update);
        else if (other.IsBullet && item.IsBullet && other.Record.Data == 0)
        {
            update.Move = StorageUpdate.MoveType.MoveFlagged;
            inventory.RemoveItemByUpdate(update, 1);
            inventory.MoveItem(update.SrcSlot, update.Slot);
        }
        else
        {
            if (other.IsBullet && item.IsBullet && item.Record.Data == 0)
                Diagnostics.AssertFail("CGObjPC::AttachEquipItem: empty bullets");
            Swap(inventory, update);
        }

        if (!bMoveWeapon)
            return StorageError.Ok;
        if (byFree == NoSlot)
            Diagnostics.AssertFail("CGObjPC::AttachEquipItem: no slot for the weapon");
        update.Subs.Add(SubUpdate(update, StorageUpdate.MoveType.Move, WeaponSlot, byFree));
        inventory.MoveItem(WeaponSlot, byFree);
        return StorageError.Ok;
    }

    /// <summary>
    /// CGObjPC::DetachEquipItem (sub_5255E0): an equipped item into the first empty inventory slot
    /// (the requested target is not used). A bow or crossbow takes its ammunition of slot 7 along
    /// (a sub-update, two free slots needed); a shield or bullets of slot 7 become the update itself.
    /// </summary>
    public static ushort DetachEquipItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.StallState is 2 or 7)
        {
            Diagnostics.AssertFail("CGObjPC::DetachEquipItem: stall state");
            LogAbuser("CGObjPC::DetachEquipItem", 2013, player);
            return StorageError.PostFailed;
        }
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        if (bySrc == byDst)
            return StorageError.BadSlot;
        ItemStorage inventory = player.Inventory;
        if (bySrc >= inventory.Size || byDst >= inventory.Size)
            return StorageError.BadSlot;
        if (inventory[bySrc] is not { } item)
            return StorageError.NoItem;
        if (!item.IsEquip && !item.IsBullet)
            return StorageError.Dead;
        if (inventory.FindFirstEmptySlot(FirstInventorySlot) == NoSlot)
            return StorageError.Full;
        if (!item.IsHandEquip)
        {
            if (bySrc is WeaponSlot or ShieldSlot or JobSlot)
                return StorageError.BadSlot;
            update.Slot = inventory.FindFirstEmptySlot(FirstInventorySlot);
            Move(inventory, update);
            return StorageError.Ok;
        }
        if (bySrc is not (WeaponSlot or ShieldSlot))
            return StorageError.BadSlot;

        bool bMoveItem = false, bMoveShield = false;
        if (item.IsBow || item.IsCrossBow)
        {
            bMoveItem = true;
            if (inventory[ShieldSlot] != null)
            {
                if (inventory.CountEmptySlot(FirstInventorySlot, -1) < 2)
                    return StorageError.Full;
                bMoveShield = true;
            }
        }
        else if (item.IsBullet || item.IsShield)
            bMoveShield = true;
        else
            bMoveItem = true;

        byte byFree = NoSlot;
        if (bMoveItem)
        {
            byFree = inventory.FindFirstEmptySlot(FirstInventorySlot);
            if (byFree == NoSlot)
                Diagnostics.AssertFail("CGObjPC::DetachEquipItem: no free slot");
            update.SrcSlot = WeaponSlot;
            update.Slot = byFree;
            if (inventory[WeaponSlot] == null || inventory[byFree] != null)
                Diagnostics.AssertFail("CGObjPC::DetachEquipItem: weapon move");
            Move(inventory, update);
        }
        else
        {
            update.Operation = StorageOp.None;
            update.Move = StorageUpdate.MoveType.Reset;
            update.Slot = NoSlot;
            update.SrcSlot = NoSlot;
        }
        if (bMoveShield)
        {
            byte bySlot = inventory.FindFirstEmptySlot(byFree == NoSlot ? FirstInventorySlot : byFree + 1);
            if (inventory[ShieldSlot] == null || inventory[bySlot] != null)
                Diagnostics.AssertFail("CGObjPC::DetachEquipItem: shield move");
            inventory.MoveItem(ShieldSlot, bySlot);
            if (bMoveItem)
                update.Subs.Add(SubUpdate(update, StorageUpdate.MoveType.Move, ShieldSlot, bySlot));
            else
            {
                // *pUpdate = sub: the update becomes the shield's move.
                update.Reset();
                update.Operation = StorageOp.InventoryMove;
                update.Move = StorageUpdate.MoveType.Move;
                update.SrcSlot = ShieldSlot;
                update.Slot = bySlot;
            }
        }
        return StorageError.Ok;
    }
}
