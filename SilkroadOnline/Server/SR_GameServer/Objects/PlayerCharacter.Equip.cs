using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The equipment of a player after a storage update: the notices to the region, the lists of the
/// items put on and taken off (CGObjPC::ApplyEquipChanges / OnEquipMoved) and the checks of the
/// equipment and avatar sets (CGPCInventoryOP / CGAvatarInventoryOP).
/// </summary>
public sealed partial class PlayerCharacter
{
    /// <summary>The notice of an item put on (MSG_EQUIP_NOTICE): {game ID, slot, item (mode 2)}.</summary>
    public const ushort MsgEquipNotice = 0x3038;
    /// <summary>The notice of an item taken off (MSG_UNEQUIP_NOTICE): {game ID, slot, RefObjID}.</summary>
    public const ushort MsgUnequipNotice = 0x3039;

    public const int EquipSlots = 13;

    /// <summary>
    /// CGObjPC::ApplyEquipChanges (GObjPC_MsgHandler.cpp:2435): for an update that moves into or
    /// out of the equipment (operation 0, or 7 from an equipment slot; the avatar operations 0x23 /
    /// 0x24 with their sub-updates first), each move tells the region and collects the items put
    /// on and taken off; then their effects on the player. <see cref="StorageError.Ok"/> or the
    /// error of the effects.
    /// </summary>
    /// <remarks>
    /// The effects: the stats of the items taken off leave (RemoveItemParamEntries), a devil spirit
    /// loses its plus skills (DetachOptLevelBonus; a failure is logged), a set item taken off while
    /// nothing is put on loses its set options first (ApplyItemAbility 2) and every item taken off
    /// its socket skills (ApplyItemAbility 3, 2); a failure ends the effects with its error. The
    /// items put on give theirs (ApplyEquipToOwner), then the 'reqi' buffs and passives follow the
    /// items (<paramref name="skills"/>' ReapplyItemBuffs) and the stats go to the client
    /// (SendCharStats). The put-on event (0x0C) is raised by <see cref="OnEquipMoved"/>.
    /// </remarks>
    public ushort ApplyEquipChanges(StorageUpdate update, Skills.SkillEngine? skills = null)
    {
        List<InventoryItem> equipped = [], unequipped = [];
        byte byOperation = update.Operation;
        if ((byOperation == StorageOp.InventoryMove && (update.SrcSlot < EquipSlots || update.Slot < EquipSlots))
            || (byOperation == StorageOp.Drop && update.SrcSlot < EquipSlots))
        {
            OnEquipMoved(update, equipped, unequipped);
            foreach (StorageUpdate sub in update.Subs)
                OnEquipMoved(sub, equipped, unequipped);
        }
        else if (byOperation is StorageOp.AvatarToInventory or StorageOp.InventoryToAvatar)
        {
            foreach (StorageUpdate sub in update.Subs)
                OnEquipMoved(sub, equipped, unequipped);
            OnEquipMoved(update, equipped, unequipped);
        }
        else
            return StorageError.Ok;

        foreach (InventoryItem item in unequipped)
        {
            RemoveItemParamEntries(item, bQuiet: false);
            if (item.IsDevilSpirit && DetachOptLevelBonus(item) != 1)
                Diagnostics.Log(LogFlags.Fatal, "CGItemEquip::DetachAbilityByItemOptLevel() - What the hell? -_-;");
            ushort wResult;
            if (Player.SetMagicOptionOp.IsSetItem(item) && equipped.Count == 0)
            {
                wResult = ApplyItemAbility(item, 2, 0);
                if (wResult != 1)
                    return wResult;
            }
            wResult = ApplyItemAbility(item, 3, 2);
            if (wResult != 1)
                return wResult;
        }
        foreach (InventoryItem item in equipped)
            ApplyEquipToOwner(item);
        if (equipped.Count != 0 || unequipped.Count != 0)
        {
            skills?.ReapplyItemBuffs(this);
            SendCharStats();
        }
        return StorageError.Ok;
    }

    /// <summary>
    /// CGObjPC::OnEquipMoved (GObjPC.cpp:6702): an inventory move into an equipment slot tells the
    /// region 0x3038 for a visible item and lists the item put on (and, for a swap, the item taken
    /// off); a move out of an equipment slot tells 0x3039 and lists the item taken off. A job suit
    /// put on starts the job mode counter and sets the job state of the suit; one taken off sets 4.
    /// An equipment item put on raises the quest event 0x0C (after its binding options).
    /// </summary>
    /// <remarks>
    /// The drop of an equipped item (operation 7) is <see cref="OnEquipDropped"/>. The avatar
    /// operations count as a put on (0x24: the item in the avatar slot) or a take off (0x23: the
    /// item in the inventory slot, the notice naming the avatar slot), as in the original.
    /// </remarks>
    private void OnEquipMoved(StorageUpdate update, List<InventoryItem> equipped, List<InventoryItem> unequipped)
    {
        if (update.Operation == StorageOp.Drop && update.SrcSlot < EquipSlots)
        {
            OnEquipDropped(update, unequipped);
            return;
        }
        ItemStorage storage;
        byte bySrc = update.SrcSlot, byDst = update.Slot;
        bool bPutOn, bTakeOff;
        if (update.Operation == StorageOp.InventoryMove && update.Move is StorageUpdate.MoveType.Move or StorageUpdate.MoveType.Swap)
        {
            storage = Inventory;
            bPutOn = bySrc >= EquipSlots && bySrc < Commands.StorageCommands.EndInventorySlot && byDst < EquipSlots;
            bTakeOff = bySrc < EquipSlots && byDst >= EquipSlots && byDst < Commands.StorageCommands.EndInventorySlot;
        }
        else if (update.Operation == StorageOp.AvatarToInventory)
        {
            storage = Inventory;
            bPutOn = false;
            bTakeOff = true;
        }
        else if (update.Operation == StorageOp.InventoryToAvatar)
        {
            storage = AvatarInventory;
            bPutOn = true;
            bTakeOff = false;
        }
        else
            return;

        if (bPutOn)
        {
            if (storage[byDst] is not { } item)
                return;
            if (item.IsVisibleEquip)
            {
                Msg notice = new(MsgEquipNotice);
                notice.WriteUInt32(GameID).WriteByte(byDst);
                ByteStream stream = new(0x1000);
                item.Write(stream, 2);
                notice.WriteBytes(stream.Data);
                SendToBlock(notice);
            }
            if (item.IsEquip)
            {
                equipped.Add(item);
                SetOptions.PutOn(item);
                RaiseEvent2(0x0C, 0, item);
                if (item.IsJobSuit)
                    OnJobSuitPutOn(item);
            }
            if (update.Move != StorageUpdate.MoveType.Swap)
                return;
            if (storage[bySrc] is not { } from)
            {
                Diagnostics.Log(LogFlags.Fatal, $"Equip swapping, from slot is null while [Name: {Name}]");
                return;
            }
            if (from.IsEquip)
            {
                unequipped.Add(from);
                SetOptions.PutOut(from);
            }
            return;
        }

        if (!bTakeOff || storage[byDst] is not { } removed)
            return;
        if (removed.IsVisibleEquip)
        {
            Msg notice = new(MsgUnequipNotice);
            notice.WriteUInt32(GameID).WriteByte(bySrc).WriteUInt32((uint)removed.Record.RefItemID);
            SendToBlock(notice);
        }
        if (!removed.IsEquip)
            return;
        unequipped.Add(removed);
        SetOptions.PutOut(removed);
        if (removed.IsJobSuit)
            SetJobState(4);
    }

    // LogIntegrity (GStorageOP.cpp:40): the format gets the owner, the slot and the item.
    private void LogIntegrity(string text, string item, int nSlot) =>
        Diagnostics.Log(LogFlags.Fatal, string.Format(text, Name, nSlot, item));

    /// <summary>
    /// CGPCInventoryOP::CheckEquipsetIntegrity (GPCInventoryOP.cpp:71): every item of the equipment
    /// slots is equipment (bullets in slot 7), fits the gender, is no avatar item, has the reference
    /// object of its RefItemID, may be in its slot and has an OptLevel up to 0xFA. False (asserted
    /// and logged) at the first that does not, or when the inventory is not loaded.
    /// </summary>
    public bool CheckEquipsetIntegrity(ReferenceData refData, DateTime localNow)
    {
        if (!Inventory.HasOwner)
            return false;
        byte byGender = (Ref as RefObjChar)?.CharGender ?? 0;
        for (int i = 0; i < EquipSlots; ++i)
        {
            if (Inventory[i] is not { } item)
                continue;
            string codeName = item.Record.RefObj?.CodeName128 ?? string.Empty;
            if (!item.IsEquip)
            {
                if (item.IsBullet && i == 7)
                    continue;
                return IntegrityFailed("Item is neither Equip nor Bullet! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            }
            if (item.RefItem!.ReqGender != byGender && item.RefItem.ReqGender != 2)
                return IntegrityFailed("What ther hell!! Equiped wrong sexual Item (ri-soo?)!! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            if (item.IsAvatarItem)
                return IntegrityFailed("What ther hell!! Equiped Avatar Item!! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            RefObjCommon? refObj = refData.FindRefObj(item.Record.RefItemID);
            if (!ReferenceEquals(item.Record.RefObj, refObj))
                return IntegrityFailed("What the hell! RefObject Pointer is different each other!!! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            if (refObj == null)
            {
                Diagnostics.AssertFail("CGPCInventoryOP::CheckEquipsetIntegrity: no reference object");
                continue;
            }
            if (!RefTypeID.Is(refObj.TypeID, 0, 3, 1) && !RefTypeID.Is(refObj.TypeID, 0, 3, 3, 4))
                return IntegrityFailed("Neither Equip nor Bullet is set!! (we checked validity..)[Char: {0}, Slot: {1}, Item: {2}]", refObj.CodeName128, i);
            if (RefTypeID.IsItemEtcType13(refObj.TypeID))
                return IntegrityFailed("Equiped Avatar Item!! (we checked validity..)[Char: {0}, Slot: {1}, Item: {2}]", refObj.CodeName128, i);
            if (item.CheckEquipSlot(this, (byte)i, localNow) == StorageError.Denied)
                return IntegrityFailed("Equiped already but CanBeEquipedAt() failed!! ![Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            if (!CheckOptLevel(item, i, codeName))
                return false;
        }
        return true;
    }

    /// <summary>
    /// CGAvatarInventoryOP::CheckAvatarsetIntegrity (GAvatarInventoryOP.cpp:28): every item of the
    /// avatar slots is an avatar item or a devil spirit, fits the gender, has the reference object
    /// of its RefItemID, is of TypeID 3-1-13 / 3-1-14 not worn twice, may be in its slot and has an
    /// OptLevel up to 0xFA. False (asserted and logged) at the first that does not, or when the
    /// avatar inventory is not loaded.
    /// </summary>
    public bool CheckAvatarsetIntegrity(ReferenceData refData, DateTime localNow)
    {
        if (!AvatarInventory.HasOwner)
            return false;
        byte byGender = (Ref as RefObjChar)?.CharGender ?? 0;
        HashSet<ushort> typeIDs = [];
        for (int i = 0; i < AvatarSlots; ++i)
        {
            if (AvatarInventory[i] is not { } item)
                continue;
            string codeName = item.Record.RefObj?.CodeName128 ?? string.Empty;
            if (!item.IsAvatarItem && !item.IsDevilSpirit)
                return IntegrityFailed("Item is not AvatarItem but exist in AvatarInventory! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            if (item.RefItem!.ReqGender != byGender && item.RefItem.ReqGender != 2)
                return IntegrityFailed("What ther hell!! Equiped wrong sexual Item (ri-soo?)!! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            RefObjCommon? refObj = refData.FindRefObj(item.Record.RefItemID);
            if (!ReferenceEquals(item.Record.RefObj, refObj))
                return IntegrityFailed("What the hell! RefObject Pointer is different each other!!! [Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            if (refObj == null)
            {
                Diagnostics.AssertFail("CGAvatarInventoryOP::CheckAvatarsetIntegrity: no reference object");
                continue;
            }
            ushort wTypeID = refObj.TypeID;
            if (!RefTypeID.Is(wTypeID, 0, 3, 1, 13) && !RefTypeID.Is(wTypeID, 0, 3, 1, 14))
                return IntegrityFailed("Not Avatar Item is set!! (we checked validity..)[Char: {0}, Slot: {1}, Item: {2}]", refObj.CodeName128, i);
            if (!typeIDs.Add(wTypeID))
                return IntegrityFailed("Same TID Avatar Item is already exist!! (we checked validity..)[Char: {0}, Slot: {1}, Item: {2}]", refObj.CodeName128, i);
            if (item.CheckEquipSlot(this, (byte)i, localNow) == StorageError.Denied)
                return IntegrityFailed("Equiped already but CheckAvatarsetIntegrity() failed!! ![Char: {0}, Slot: {1}, Item: {2}]", codeName, i);
            if (!CheckOptLevel(item, i, codeName))
                return false;
        }
        return true;
    }

    private bool IntegrityFailed(string text, string item, int nSlot)
    {
        Diagnostics.AssertFail("storage integrity: " + text);
        LogIntegrity(text, item, nSlot);
        return false;
    }

    private bool CheckOptLevel(InventoryItem item, int nSlot, string codeName)
    {
        if (item.Record.OptLevel <= 0xFA)
            return true;
        Diagnostics.AssertFail("storage integrity: OptLevel");
        Diagnostics.Log(LogFlags.Fatal,
            $"Item OptLevel is invalid!!![Char: {Name}, Slot: {nSlot}, Item: {codeName}, OptLevel: {item.Record.OptLevel}]");
        return false;
    }
}
