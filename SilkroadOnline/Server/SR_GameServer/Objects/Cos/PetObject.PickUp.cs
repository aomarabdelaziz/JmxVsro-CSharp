using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Cos;

// The pick up of a pet (GObjCOS_Pet.cpp: CheckPickItem, SelectPickReceiver, StorageOperation;
// GObjChar.cpp CGObjChar::CanPickItem of a pet; GParamKeeper.cpp CGObjPC::PickItemIntoInventory /
// FindSlotForItem as the pet runs them).
public abstract partial class PetObject
{
    /// <summary>The range a pet picks up in (CGObjCOS_Pet::CheckPickItem).</summary>
    public const float PetPickRange = 2000.0f;

    /// <summary>The storage operation of an item a pet picks for a player (0x1C).</summary>
    public const byte OpPickToOwner = 0x1C;

    private static int s_nQuestPickNoted;

    /// <summary>
    /// The pick up answer 0xB0C5 {2, 8, error, pet, item} to <paramref name="to"/> (SendPickError,
    /// GObjCOS_Pet.cpp).
    /// </summary>
    public static void SendPickError(PlayerCharacter to, ushort wError, uint dwPetID, uint dwItemID)
    {
        if (to.AllocClientMsg(MsgCommandAck) is not { } msg)
            return;
        msg.WriteByte(2).WriteByte(8).WriteUInt16(wError).WriteUInt32(dwPetID).WriteUInt32(dwItemID);
        to.SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjCOS_Pet::CheckPickItem (slot 403): 2 without an owner; the result of
    /// <see cref="CanPickItem"/> in 2000; a result of 1 or 4 is 1, or 0x18B1 for a specialty good.
    /// </summary>
    public ushort CheckPickItem(Game game, uint dwItemID)
    {
        if (Owner == null)
            return 2;
        CanPickItem(game, dwItemID, out ushort wResult, PetPickRange, out GameObject? obj);
        if (wResult is 1 or 4)
            return obj is GroundItem { Item.IsSpecialty: true } ? (ushort)0x18B1 : (ushort)1;
        return wResult;
    }

    /// <summary>
    /// CGObjChar::CanPickItem (GObjChar.cpp:2021) of a pet: the result (3 before the checks) and
    /// the object of the ID. Not an item: 3; may not be picked: 0x1839; out of range: 4; not on the
    /// ground: 3; owned: 0x1813; nobody's yet: 3. The item must be reachable (ResolveMove of a COS,
    /// collided: 0x1899) and the owner picks: no owner false; anybody's or the owner's: 1 (true);
    /// a pick owner who is not on this server: 1 (false); another player's item 0x1812 unless both
    /// are in the same party that shares the items (1, true; a 3-3-9 item other than
    /// ITEM_QNO_RM_ARCHEMY never).
    /// </summary>
    /// <remarks>
    /// Not ported yet: the quest item event 15 of the owner (0x1874, the quests of Phase 8: a quest
    /// item passes), as for the player.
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
        if (item.Item.IsQuestOrEventItem)
        {
            if (Owner == null)
                return false;
            NoteOnce(ref s_nQuestPickNoted, "the quest item event 15 of a pet's pick up (0x1874, Phase 8)");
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

        // A pet: the item must be reachable; the owner of the pet picks.
        NavPlace placeTo = item.Place;
        NavPlace current = Place;
        if (Map != null && (Map.Navigation.ResolveMove(1, 1, ref current, ref placeTo) & NavMoveResult.Collided) != 0)
        {
            wResult = 0x1899;
            return false;
        }
        if (Owner is not { } picker)
            return false;
        if (dwPickOwner == 0 || dwPickOwner == picker.JID)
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
        if (picker.Party == null || pickOwner.Party == null || picker.PartyID != pickOwner.PartyID
            || (picker.Party.Type & Social.Parties.Party.TypeShareItems) == 0)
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

    /// <summary>
    /// CGObjCOS_Pet::SelectPickReceiver (slot 404): a specialty good asserts and gives 3. Gold, a
    /// 3-3-9 item other than ITEM_QNO_RM_ARCHEMY and an item that may not be traded or dropped go
    /// to the owner (operation 0x1C, the owner as the second character). Otherwise, in a party of
    /// the owner that shares the items, the members in turn (one round at most): the first one
    /// alive in the owner's world and within 1000 of the pet gets it (0x1C); a member without room
    /// (no empty slot from 13) gets it through its silk pet (0x11, the pet's owner as the player),
    /// or 0x1807 without one. 1 otherwise.
    /// </summary>
    public ushort SelectPickReceiver(Game game, GroundItem? item, StorageUpdate update)
    {
        if (item == null)
        {
            Diagnostics.AssertFail("CGObjCOS_Pet::SelectPickReceiver: no item");
            return 3;
        }
        if (item.Item.IsSpecialty)
        {
            Diagnostics.AssertFail("CGObjCOS_Pet::SelectPickReceiver: specialty");
            return 3;
        }
        if (Owner is not { } owner)
            return 3;

        bool bToOwner;
        if (item.Item.IsGold)
            bToOwner = true;
        else if (RefTypeID.Is(item.TypeID, 0, 3, 3, 9) && !IsArchemyQuestItem(item))
            bToOwner = true;
        else
            bToOwner = !item.Item.CanTrade || (item.Ref?.Flags & RefObjFlags.CanDrop) == 0;
        if (bToOwner)
        {
            update.Operation = OpPickToOwner;
            update.PC2 = owner;
            update.Dw30 = owner.GameID;
            update.OwnerID = GameID;
            return 1;
        }

        if (owner.Party is not { } party || (party.Type & Social.Parties.Party.TypeShareItems) == 0)
            return 1;
        PlayerCharacter? receiver = null;
        int nCount = party.MemberCount;
        for (int nIndex = 0; nIndex < nCount; ++nIndex)
        {
            uint dwJID = party.RotateMembers();
            if (dwJID == 0)
                break;
            if (game.FindPlayerByJID(dwJID) is not { LifeState: 1 } candidate)
                continue;
            if (Social.Parties.PlayerParty.WorldKey(candidate) != Social.Parties.PlayerParty.WorldKey(owner))
                continue;
            System.Numerics.Vector3 offset = RegionId.Offset(Place.Position, Place.Region, candidate.Place.Position, candidate.Place.Region);
            if (offset.Length() <= 1000.0)
            {
                receiver = candidate;
                break;
            }
        }

        if (receiver != null && receiver != owner)
        {
            update.OwnerID = GameID;
            update.PC = receiver;
            update.Operation = OpPickToOwner;
            update.PC2 = receiver;
            update.Dw30 = receiver.GameID;
            if (receiver.Inventory.FindFirstEmptySlot(PlayerCharacter.FirstBagSlot) == 0xFF)
            {
                if (receiver.CosMgr.FindSilkPet() is not { } silkPet)
                    return 0x1807;
                update.PC = silkPet.Owner;
                update.Operation = StorageOp.PetPick;
                update.PC2 = silkPet;
                update.Dw30 = silkPet.GameID;
            }
        }
        return 1;
    }

    /// <summary>
    /// CGObjCOS_Pet::StorageOperation (slot 405; the tactics' 0x7034 {0x11, pet, item}): the
    /// update is read with the owner as the player and the pet as the second character; only
    /// operation 0x11 runs. No owner or item 2, an owned item 3, an owner that is no player 2;
    /// Params[1..3] the RefObjID, TypeID and Data; an item on the ground with a database ID is
    /// logged and loses it; then <see cref="SelectPickReceiver"/>, a receiver in state byte 4 1
    /// 0x189C, the pick into the receiver's inventory, the party's notice (not for gold), the pet
    /// turns to the item (0x3036 {game ID, angle} to the region) and the update is posted. An
    /// error goes to the owners (<see cref="SendPickError"/>; 0x1807 of a COS receiver other than
    /// by 0x1C becomes 0x18B4; a player receiver's error is 0x189C, 0x18B5 for the owner without a
    /// party that shares the items).
    /// </summary>
    public void StorageOperation(Game game, Msg msg)
    {
        StorageUpdate update = new();
        update.Read(msg);
        PlayerCharacter? owner = Owner;
        update.PC = owner;
        update.PC2 = this;
        update.Dw30 = GameID;
        update.OwnerID = GameID;
        if (update.Operation != StorageOp.PetPick)
            return;

        GroundItem? item = game.FindObject(update.Dw0C) as GroundItem;
        ushort wResult;
        if (owner == null || item == null)
            wResult = 2;
        else if (item.Owner != null)
            wResult = 3;
        else
            wResult = PickItem(game, owner, item, update);
        if (wResult == 1)
            return;

        if (update.PC2 is not CharacterObject target)
        {
            Diagnostics.AssertFail("CGObjCOS_Pet::StorageOperation: no target");
            return;
        }
        if (target is CosObject targetCos)
        {
            if (update.Operation != OpPickToOwner && wResult == 0x1807)
                wResult = 0x18B4;
            if (target != this)
            {
                if (targetCos.Owner is { } targetOwner)
                    SendPickError(targetOwner, wResult, target.GameID, update.Dw0C);
                if (Owner != null)
                    SendPickError(Owner, 0x189C, GameID, update.Dw0C);
            }
            else if (targetCos.Owner is { } petOwner)
            {
                SendPickError(petOwner, wResult, target.GameID, update.Dw0C);
            }
        }
        else if (target is PlayerCharacter targetPC)
        {
            // The error of the pick is not passed on to a player.
            ushort wError = 0x189C;
            if (targetPC == Owner && wResult == 0x1807
                && (targetPC.Party is not { } party || (party.Type & Social.Parties.Party.TypeShareItems) == 0))
                wError = 0x18B5;
            if (Owner != null)
                SendPickError(Owner, wError, GameID, update.Dw0C);
        }
    }

    // The pick of StorageOperation once the owner and the item are there: the result (1 posted).
    private ushort PickItem(Game game, PlayerCharacter owner, GroundItem item, StorageUpdate update)
    {
        NavPlace placeItem = item.Place;
        update.Params[1] = unchecked((uint)item.Record.RefItemID);
        update.Params[2] = item.TypeID;
        update.Params[3] = unchecked((uint)item.Record.Data);
        // The item log reads the RefObjID in the item's place (picked gold) and the ground object.
        update.ParamItem = update.Params[1];
        update.ParamObject = item;
        bool bGold = item.Item.IsGold;
        if (item.Record.ID64 != 0)
        {
            Diagnostics.AssertFail("CGObjCOS_Pet::StorageOperation: an item on the ground in the database");
            Diagnostics.Log(LogFlags.Fatal,
                $"ItemName: {item.Ref?.CodeName128}, stock_count: {item.Item.StockCount}, CreaterName: {item.Record.CreaterName}");
            item.SetID64(0);
        }

        ushort wResult = SelectPickReceiver(game, item, update);
        if (wResult != 1)
            return wResult;
        if (update.PC is not { } pc)
        {
            Diagnostics.AssertFail("CGObjCOS_Pet::StorageOperation: the player");
            return 2;
        }
        if (pc.AsyncQueryPending)
            return 0x189C;
        wResult = update.PC2 switch
        {
            PlayerCharacter receiver => receiver.PickItemIntoInventory(game, item, update),
            PetObject pet => pet.PickItemIntoInventory(game, item, update),
            _ => (ushort)2,
        };
        if (wResult != 1)
            return wResult;

        if (!bGold)
            owner.Party?.NotifyPickedItem(update);
        // The pet turns to the item: the angle from the picker to the item.
        if (update.PC2 is CharacterObject picker)
        {
            System.Numerics.Vector3 offset = RegionId.Offset(picker.Place.Position, picker.Place.Region, placeItem.Position, placeItem.Region);
            float fDegree = (float)(Math.Atan2(offset.Z, offset.X) * (180.0 / Math.PI));
            byte byAngle = unchecked((byte)(int)(fDegree / 360.0 * 255.0));
            Msg turn = new(Commands.StorageCommands.MsgPickTurn);
            turn.WriteUInt32(GameID).WriteByte(byAngle);
            SendToBlock(turn);
        }
        return game.PostStorageUpdate(pc, update);
    }

    /// <summary>
    /// CGObjPC::PickItemIntoInventory run by a pet (its inventory from slot 0): gold goes to slot
    /// 0xFE (its amount the update's gold), another item to <see cref="FindSlotForItem"/> (none:
    /// 0x1807). An item used up by the pick up (a merged stack) is gone (Params[0] 1); another goes
    /// into its slot (Params[0] 0).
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
        if (item.PickUp(game, bySlot, this, Inventory) == 1)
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
        // The ground object goes; the storage item keeps no game ID (as the player's pick up).
        item.SetOwner(null);
        game.RemoveObject(item);
        return 1;
    }

    /// <summary>
    /// CGObjPC::FindSlotForItem run by a pet: the first item slot of a COS inventory is 0
    /// (CGStorage::GetFirstItemSlot); otherwise as the player's.
    /// </summary>
    public byte FindSlotForItem(InventoryItem item)
    {
        ItemStorage inventory = Inventory;
        if (!item.IsExpendable)
            return inventory.FindFirstEmptySlot(0);
        int nFirst = 0;
        int nLast = inventory.Size;
        int nStart = nFirst;
        if (nLast <= 0)
            return 0xFF;
        for (int n = 0; ;)
        {
            InventoryItem? same = PlayerCharacter.FindSameItem(inventory, item, nStart, out byte bySlot);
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
}
