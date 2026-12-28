using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The drops and pick ups of a player (GParamKeeper.cpp: FindSlotForItem, PickItemIntoInventory,
// DropInventoryItem; GObjChar.cpp CanPickItem; GObjPC_StorageManipulator.cpp SelectPickReceiver,
// CheckPickItem; GObjPC.cpp AddGold, the drop parts of SendStorageUpdate / OnQueryFailed /
// DeathPenalty; GPCInventoryOP.cpp RandomSelectNonEmptySlotForDeathPenalty; GStorage.cpp
// IsMovableItem).
public sealed partial class PlayerCharacter
{
    /// <summary>The range a player picks up in (CheckPickItem / StorageOp_PickItem).</summary>
    public const float PickRange = 10.0f;

    /// <summary>
    /// CGObjPC::AddGold: the gold (an amount of 0: nothing) goes to the player (OffsetGold reason
    /// 0x19, with 0x304E), or is shared by a party that shares the items
    /// (<see cref="Social.Parties.Party.ShareGold"/> around the player; a share without takers
    /// gives it to the player); above 1000 the gold part is saved (BackupData 0x80).
    /// </summary>
    public void AddGold(Game game, int nAmount)
    {
        uint dwAmount = unchecked((uint)nAmount);
        if (dwAmount == 0)
            return;
        if (Party is not { } party || (party.Type & Social.Parties.Party.TypeShareItems) == 0 || !party.ShareGold(this, dwAmount, Place))
            OffsetGold(game.Services.Log, dwAmount, 0x19, 1, 0);
        if (dwAmount > 1000)
            game.BackupPlayer(this, 0x80);
    }

    /// <summary>
    /// CGObjChar::CanPickItem for a player: the result (3 before the checks) and the object of the
    /// ID. Not an item: 3; may not be picked: 0x1839; out of range: 4; not on the ground: 3; owned:
    /// 0x1813; nobody's yet: 3; anybody's or this player's: 1 (true); a pick owner who is not on
    /// this server: 1 (false); another player's: 0x1812.
    /// </summary>
    /// <remarks>
    /// A quest or event item raises event 15 (CGObjChar::CanPickItem, GObjChar.cpp): without a quest
    /// that wants it (the event result 0) 0x1874. The pet's branch of CGObjChar::CanPickItem is the pet's own (PetObject.CanPickItem). Another player's item goes to a member of the pick owner's
    /// party when the party shares the items (1, true).
    /// </remarks>
    public bool CanPickItem(Game game, uint dwItemID, out ushort wResult, float fRange, out GameObject? obj)
    {
        wResult = 3;
        obj = game.FindObject(dwItemID);
        if (obj is not GroundItem item)
            return false;
        if (!item.CanPick)
        {
            wResult = 0x1839;
            return false;
        }
        if (RefTypeID.Is(item.TypeID, 0, 3, 3, 9))
        {
            RaiseEvent2(15, 0, item);
            if (EventResult == 0)
            {
                wResult = 0x1874;
                return false;
            }
        }
        System.Numerics.Vector3 offset = RegionId.Offset(Place.Position, Place.Region, item.Place.Position, item.Place.Region);
        if (fRange < offset.Length())
        {
            wResult = 4;
            return false;
        }
        if (item.LifeState != 2)
        {
            wResult = 3;
            return false;
        }
        if (item.Owner != null)
        {
            wResult = 0x1813;
            return false;
        }
        uint dwPickOwner = item.PickOwnerJID;
        if (dwPickOwner == GroundItem.PickOwnerNobody)
        {
            wResult = 3;
            return false;
        }
        if (dwPickOwner == 0 || dwPickOwner == JID)
        {
            wResult = 1;
            return true;
        }
        PlayerCharacter? pickOwner = game.FindPlayerByJID(dwPickOwner);
        if (pickOwner == null)
        {
            wResult = 1;
            return false;
        }
        if (RefTypeID.Is(item.TypeID, 0, 3, 3, 9) && !IsArchemyQuestItem(item))
        {
            wResult = 0x1812;
            return false;
        }
        if (Party == null || pickOwner.Party == null || PartyID != pickOwner.PartyID
            || (Party.Type & Social.Parties.Party.TypeShareItems) == 0)
        {
            wResult = 0x1812;
            return false;
        }
        wResult = 1;
        return true;
    }

    // CompareStringA(0x400, 0, code, 19, "ITEM_QNO_RM_ARCHEMY", 19) == CSTR_EQUAL: the first 19 characters.
    private static bool IsArchemyQuestItem(GroundItem item)
    {
        string code = item.Ref?.CodeName128 ?? string.Empty;
        return code.Length >= 19 && string.CompareOrdinal(code, 0, "ITEM_QNO_RM_ARCHEMY", 0, 19) == 0;
    }

    /// <summary>CGObjPC::CheckPickItem: the result of <see cref="CanPickItem"/> in the pick range (3 before the checks).</summary>
    public ushort CheckPickItem(Game game, uint dwItemID)
    {
        CanPickItem(game, dwItemID, out ushort wResult, PickRange, out _);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::SelectPickReceiver (sub_525DC0): a specialty good goes to the trade job's cart (its
    /// job checks: 0x1863 / 0x186F / 0x1864, no cart 0x1861, a cart 1000 or farther away 4) by
    /// operation 0x11 (the cart the holder, this player the taker); any other item (operation 6) to this player or,
    /// in a party that shares the items, to the next member in turn
    /// (<see cref="Social.Parties.Party.RotateMembers"/>, one round at most) who is alive, in this
    /// player's world and within 1000 of it. A 3-3-9 item other than ITEM_QNO_RM_ARCHEMY is never
    /// shared.
    /// </summary>
    public ushort SelectPickReceiver(Game game, GroundItem item, StorageUpdate update)
    {
        if (item.Item.IsSpecialty)
        {
            switch (JobState)
            {
                case 1:
                    if (!IsCreatedBy(item.Item))
                        return 0x1863;
                    break;
                case 2:
                    if (IsCreatedBy(item.Item))
                        return 0x186F;
                    break;
                case 3:
                    return 0x1863;
                default:
                    return 0x1864;
            }
            if (!CosMgr.HasCart || CosMgr.Cart is not { } cart)
                return 0x1861;
            System.Numerics.Vector3 cartOffset = RegionId.Offset(cart.Place.Position, cart.Place.Region, Place.Position, Place.Region);
            if (!(cartOffset.Length() < 1000.0))
                return 4;
            update.Operation = StorageOp.PetPick;
            update.PC2 = cart;
            update.Dw30 = cart.GameID;
            update.PC = this;
            return 1;
        }
        PlayerCharacter receiver = this;
        if (!(RefTypeID.Is(item.TypeID, 0, 3, 3, 9) && !IsArchemyQuestItem(item))
            && Party is { } party && (party.Type & Social.Parties.Party.TypeShareItems) != 0)
        {
            receiver = SelectPartyPickReceiver(game, party) ?? this;
        }
        update.PC2 = receiver;
        update.Operation = StorageOp.Pick;
        update.PC = receiver;
        update.Dw30 = receiver.GameID;
        return 1;
    }

    // The rotation of SelectPickReceiver: GetOffset(out, to = the member, from = this player).
    private PlayerCharacter? SelectPartyPickReceiver(Game game, Social.Parties.Party party)
    {
        int nCount = party.MemberCount;
        for (int i = 0; i < nCount; ++i)
        {
            uint dwJID = party.RotateMembers();
            if (dwJID == 0)
                break;
            if (game.FindPlayerByJID(dwJID) is not { LifeState: 1 } candidate)
                continue;
            if (Social.Parties.PlayerParty.WorldKey(candidate) != Social.Parties.PlayerParty.WorldKey(this))
                continue;
            System.Numerics.Vector3 offset = RegionId.Offset(Place.Position, Place.Region, candidate.Place.Position, candidate.Place.Region);
            if (offset.Length() <= 1000.0)
                return candidate;
        }
        return null;
    }

    // CGItem::IsCreatedBy: the maker of the item is this player (the nickname for specialty goods).
    internal bool IsCreatedBy(InventoryItem item)
    {
        string creater = item.Record.CreaterName;
        if (creater.Length == 0)
            return false;
        string name = item.IsSpecialty ? NickName : Name;
        return string.Compare(creater, name, StringComparison.CurrentCulture) == 0;
    }

    /// <summary>
    /// CGObjPC::FindSlotForItem: an item that is not an expendable takes the first empty bag slot;
    /// an expendable a stack in the database it fits on whole (searched from the first bag slot
    /// on), else the first empty slot; 0xFF for none.
    /// </summary>
    public byte FindSlotForItem(InventoryItem item)
    {
        ItemStorage inventory = Inventory;
        if (!item.IsExpendable)
            return inventory.FindFirstEmptySlot(FirstBagSlot);
        int nFirst = FirstBagSlot;
        int nLast = inventory.Size;
        int nStart = nFirst;
        if (nLast <= 0)
            return 0xFF;
        for (int n = 0; ;)
        {
            InventoryItem? same = FindSameItem(inventory, item, nStart, out byte bySlot);
            if (same == null)
                return inventory.FindFirstEmptySlot(nFirst);
            if (same.HasID64 && same.GetMergeCount(item) is { } nMerge && item.StockCount <= nMerge)
                return bySlot;
            if (nStart >= nLast)
                return inventory.FindFirstEmptySlot(nFirst);
            nStart = bySlot + 1;
            if (++n >= nLast)
                return 0xFF;
        }
    }

    // CGStorageOP::FindSameItem with bInDB 1: the first item in the database of the same reference object from nFirst.
    internal static InventoryItem? FindSameItem(ItemStorage storage, InventoryItem item, int nFirst, out byte bySlot)
    {
        bySlot = 0xFF;
        int nCount = storage.Size;
        if (nFirst < 0 || nFirst >= nCount)
            return null;
        for (int i = nFirst; i < nCount; ++i)
        {
            InventoryItem? slotItem = storage[i];
            if (slotItem == null || slotItem.ID64 == 0)
                continue;
            if (item.Record.RefItemID == slotItem.Record.RefItemID)
            {
                bySlot = (byte)i;
                return slotItem;
            }
        }
        return null;
    }

    /// <summary>
    /// CGObjPC::PickItemIntoInventory: gold goes to slot 0xFE (its amount the update's gold),
    /// another item to <see cref="FindSlotForItem"/> (none: 0x1807). An item used up by the pick up
    /// (gold, a merged stack) is gone (Params[0] 1); another goes into its slot (Params[0] 0).
    /// </summary>
    public ushort PickItemIntoInventory(Game game, GroundItem item, StorageUpdate update)
    {
        byte bySlot;
        if (item.Item.IsGold)
        {
            long nGold = unchecked((uint)item.Record.Data);
            bySlot = GroundItem.GoldSlot;
            update.SetCost(0, nGold);
        }
        else
        {
            bySlot = FindSlotForItem(item.Item);
            if (bySlot == 0xFF)
                return 0x1807;
        }
        update.Slot = bySlot;
        if (item.PickUp(game, bySlot, this) == 1)
        {
            if (item.Owner != null)
                Diagnostics.AssertFail("CGObjPC::PickItemIntoInventory: owned");
            update.Params[0] = 1;
            game.RemoveObject(item);
            return 1;
        }
        if (Inventory[bySlot] != null)
            Diagnostics.AssertFail("CGObjPC::PickItemIntoInventory: slot taken");
        update.Params[0] = 0;
        Inventory.SetItem(update.Slot, item.Item);
        // The ground object goes; the storage item keeps no game ID (GroundItem's remarks).
        item.SetOwner(null);
        game.RemoveObject(item);
        return 1;
    }

    /// <summary>
    /// CGObjPC::DropInventoryItem: the item of the source slot (out of range 0x1806, none 0x1809,
    /// not in the database 3, a container item other than 2-2 or one that may not be dropped
    /// 0x1838) leaves the inventory with no pick owner yet and drops around the player (reason 6);
    /// a failed drop removes it (the update's item null). Params[1] / [2] / [3]: the item, its game
    /// ID, its RefObjID.
    /// </summary>
    public ushort DropInventoryItem(Game game, StorageUpdate update) => DropInventoryItem(game, this, Inventory, update);

    /// <summary>
    /// CGObjPC::DropInventoryItem for any character with an inventory: the original also runs it
    /// on the cart of a player (StorageOp_DropItem operation 0x12 casts the cart to a player), whose
    /// inventory, world, layer and place it uses.
    /// </summary>
    public static ushort DropInventoryItem(Game game, CharacterObject dropper, ItemStorage inventory, StorageUpdate update)
    {
        int nSlot = update.SrcSlot;
        if (nSlot < 0 || nSlot >= inventory.Size)
            return 0x1806;
        InventoryItem? item = inventory[nSlot];
        if (item == null)
            return 0x1809;
        if (!item.HasID64)
            return 3;
        if (RefTypeID.Is(item.TypeID, 0, 3, 2) && !RefTypeID.Is(item.TypeID, 0, 3, 2, 2))
            return 0x1838;
        if (item.RefItem is not { } refItem || (refItem.Flags & RefObjFlags.CanDrop) == 0)
            return 0x1838;

        GroundItem? ground = game.CreateGroundItem(item, dropper.WorldID, dropper.LayerID, dropper);
        if (ground == null)
            return 2;
        update.ParamItem = item;
        update.ParamObject = ground;
        update.Params[2] = ground.GameID;
        update.Params[3] = unchecked((uint)item.Record.RefItemID);
        inventory.PopItem(update.SrcSlot);
        ground.SetPickOwner(GroundItem.PickOwnerNobody);
        if (ground.DropToGround(game, dropper.WorldID, dropper.LayerID, dropper.Place, PlaceReason.ItemDropByMonster) != 1)
        {
            game.RemoveObject(ground);
            update.ParamItem = null;
            update.ParamObject = null;
            update.Params[1] = 0;
        }
        return 1;
    }

    /// <summary>
    /// The pick up and drop parts of CGObjPC::SendStorageUpdate after the update's 0xB034 head:
    /// operation 6 adds the picked gold (DWORD) or the item of the slot (mode 1; none: DWORD 0
    /// when the pick up used the item up); operations 7 / 0x0A / 0x12 give the dropped item its pick
    /// owner (Dw118) or release it (an owned one disconnects the player).
    /// </summary>
    /// <remarks>
    /// A picked quest or event item raises event 9 (CGObjPC::SendStorageUpdate). The pet pick ups
    /// 0x11 / 0x1C are written by <see cref="WritePetPickAnswer"/>.
    /// </remarks>
    internal void WriteDropAnswer(Game game, Msg msg, StorageUpdate update)
    {
        switch (update.Operation)
        {
            case StorageOp.Pick:
            {
                if (update.Slot == GroundItem.GoldSlot)
                {
                    msg.WriteUInt32(unchecked((uint)update.Costs[0]));
                    break;
                }
                InventoryItem? item = Inventory[update.Slot];
                if (item == null)
                {
                    if (update.Params[0] != 0)
                        msg.WriteUInt32(0);
                    break;
                }
                if (RefTypeID.Is(item.TypeID, 0, 3, 3, 9))
                    RaiseEvent2(9, 0, item);
                if (update.OwnerID != 0 && update.OwnerID != GameID
                    && (CosMgr.FindSilkPet() is not { } silkPet || update.OwnerID != silkPet.GameID)
                    && game.FindObject(update.OwnerID) is Cos.CosObject pet)
                    NotifyPetOwner(pet, update);
                ServerCommon.Util.ByteStream stream = new(0x1000);
                item.Write(stream, 1);
                msg.WriteBytes(stream.Data);
                break;
            }
            case StorageOp.Drop:
            case StorageOp.DropGold:
            case StorageOp.PetDrop:
            {
                if (game.FindObject(update.Params[2]) is not GroundItem ground)
                    break;
                if (!ReferenceEquals(ground, update.ParamObject))
                    Diagnostics.AssertFail("CGObjPC::SendStorageUpdate: dropped item");
                if (ground.PickOwnerJID != GroundItem.PickOwnerNobody)
                    Diagnostics.AssertFail("CGObjPC::SendStorageUpdate: pick owner");
                if (ground.Owner != null)
                    game.DisconnectPlayer(this, 4);
                else if (update.Dw118 != 0)
                    ground.SetPickOwner(update.Dw118);
                else
                    ground.ReleasePickOwner();
                break;
            }
        }
    }

    /// <summary>
    /// CGObjPC::OnQueryFailed type 1: the dropped item of operations 7 / 0x0A / 0x12 whose database
    /// job failed leaves the world (an owned one is asserted).
    /// </summary>
    internal static void RemoveFailedDrop(Game game, StorageUpdate update)
    {
        if (update.Operation is not (StorageOp.Drop or StorageOp.DropGold or StorageOp.PetDrop))
            return;
        if (game.FindObject(update.Params[2]) is not GroundItem ground)
            return;
        if (!ReferenceEquals(ground, update.ParamObject))
            Diagnostics.AssertFail("CGObjPC::OnQueryFailed: dropped item");
        if (ground.PickOwnerJID != GroundItem.PickOwnerNobody)
            Diagnostics.AssertFail("CGObjPC::OnQueryFailed: pick owner");
        if (ground.Owner == null)
            game.RemoveObject(ground);
        else
            Diagnostics.AssertFail("CGObjPC::OnQueryFailed: owned");
    }

    /// <summary>
    /// CGObjPC::OnEquipMoved for operation 7 from an equipment slot (the death drop): the region
    /// gets 0x3039 {game ID, slot, RefObjID} of the dropped item (none: nothing); a job item stays
    /// out of the items taken off.
    /// </summary>
    /// <remarks>A job suit sets the job state 4 (SetJobState): never reached, as in the original (a job item returns first).</remarks>
    private void OnEquipDropped(StorageUpdate update, List<InventoryItem> unequipped)
    {
        if (update.ParamItem is not InventoryItem item)
            return;
        Msg msg = new(MsgUnequipNotice);
        msg.WriteUInt32(GameID).WriteByte(update.SrcSlot).WriteUInt32(unchecked((uint)item.Record.RefItemID));
        SendToBlock(msg);
        if (item.IsJobEquip)
            return;
        unequipped.Add(item);
        if (item.IsJobSuit)
            SetJobState(4);
    }

    /// <summary>
    /// CGStorage::IsMovableItem: an item in the database, not locked, no quest / event item, no
    /// cash item, with the second drop flag, no container item, no equipment of rarity 2 or 6.
    /// </summary>
    public static bool IsMovableItem(InventoryItem? item)
    {
        if (item == null || !item.HasID64)
            return false;
        if (item.ItemLock == 1)
            return false;
        if (RefTypeID.Is(item.TypeID, 0, 3, 3, 9) || item.IsCashItem)
            return false;
        if (item.RefItem is not { } refItem || (refItem.Flags & RefObjFlags.CanDrop2) == 0)
            return false;
        if (RefTypeID.Is(item.TypeID, 0, 3, 2))
            return false;
        return !refItem.IsEquipOfCountry(2) && !refItem.IsEquipOfCountry(6);
    }

    /// <summary>
    /// CGPCInventoryOP::RandomSelectNonEmptySlotForDeathPenalty: with penalty points an
    /// equipment slot (rand() % 13; the weapon, the job slot and a bullet slot draw rand() % 6
    /// instead) when its item may be moved; otherwise the n-th occupied bag slot (n = rand() % the
    /// count + 1), 0xFF when it may not be moved or there is none.
    /// </summary>
    public byte RandomSelectNonEmptySlotForDeathPenalty(Game game, int nPoint)
    {
        ItemStorage inventory = Inventory;
        int nSlot;
        if (nPoint > 0)
        {
            nSlot = game.Rand() % 13;
            if (nSlot == 6 || nSlot == 8 || (nSlot == 7 && inventory[7] is { IsBullet: true }))
                nSlot = game.Rand() % 6;
            if (IsMovableItem(inventory[nSlot]))
                return (byte)nSlot;
        }
        int nCount = inventory.Size;
        int nItems = inventory.CountItem(FirstBagSlot, -1, true);
        if (nItems == 0)
            return 0xFF;
        int nPick = game.Rand() % nItems + 1;
        int nFound = 0;
        for (nSlot = FirstBagSlot; nSlot < nCount; ++nSlot)
        {
            if (inventory[nSlot] != null)
                ++nFound;
            if (nFound == nPick)
                return IsMovableItem(inventory[nSlot]) ? (byte)nSlot : (byte)0xFF;
        }
        Diagnostics.AssertFail("RandomSelectNonEmptySlotForDeathPenalty: no item");
        return 0xFF;
    }

    /// <summary>
    /// The item drop of CGObjPC::DeathPenalty: with rand() % 101 at most
    /// <see cref="GetDeathDropChance"/>, a slot of <see cref="RandomSelectNonEmptySlotForDeathPenalty"/>
    /// (with the penalty points outside a guild war) drops through the storage operation 0x17,
    /// written as a request the server makes itself (no session).
    /// </summary>
    private void DeathDrop(Game game, bool bNotGuildWar)
    {
        int nChance = GetDeathDropChance();
        if (game.Rand() % 101 > nChance)
            return;
        int nPoint = bNotGuildWar ? Record.PKPenaltyPoint : 0;
        byte bySlot = RandomSelectNonEmptySlotForDeathPenalty(game, nPoint);
        if (bySlot == 0xFF)
            return;
        StorageUpdate update = new() { Operation = StorageOp.ServerDrop, SrcSlot = bySlot };
        Msg msg = new(Commands.StorageCommands.MsgStorageReq);
        update.Write(msg, false);
        msg.ReadPos = Msg.HeaderSize;
        msg.SessionId = 0;
        Commands.StorageCommands.OnStorageRequest(game, this, msg);
    }
}
