using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>The pet parts of the storage answers (CGObjPC::SendStorageUpdate, GObjPC.cpp:6448).</summary>
public sealed partial class PlayerCharacter
{
    private static int s_nPetPickEventNoted, s_nCaravanNoted;

    /// <summary>
    /// NotifyPetOwner (GObjPC.cpp:798): 0xB0C5 {1, 8, the update's m_dwOwnerID (the pet), its
    /// m_dw0C (the item)} to the owner of the COS <paramref name="pet"/> (none: nothing).
    /// </summary>
    public static void NotifyPetOwner(CosObject pet, StorageUpdate update)
    {
        if (pet.Owner is not { } owner || owner.AllocClientMsg(CosObject.MsgCommandAck) is not { } msg)
            return;
        msg.WriteByte(1).WriteByte(8).WriteUInt32(update.OwnerID).WriteUInt32(update.Dw0C);
        owner.SendClientMsg(msg);
    }

    /// <summary>
    /// The head of CGObjPC::SendStorageUpdate for the owner <paramref name="dwOwnerID"/>: this
    /// player, or a COS whose inventory the answer reads (another object: no answer). The gold slot
    /// 0xFE of a player in a party that shares the items is not answered; a COS that picked it
    /// tells its owner (<see cref="NotifyPetOwner"/>). False: no answer.
    /// </summary>
    private bool ResolveStorageOwner(uint dwOwnerID, StorageUpdate update, Game? game, out CosObject? cosOwner)
    {
        cosOwner = null;
        if (dwOwnerID != GameID)
        {
            if (game?.FindObject(dwOwnerID) is not CosObject cos)
                return false;
            cosOwner = cos;
        }
        if (update.Slot == GroundItem.GoldSlot && Party is { } party && (party.Type & Social.Parties.Party.TypeShareItems) != 0)
        {
            if (game?.FindObject(update.OwnerID) is CosObject pet)
                NotifyPetOwner(pet, update);
            return false;
        }
        return true;
    }

    /// <summary>
    /// The pick part of CGObjPC::SendStorageUpdate (operations 6 / 0x0E / 0x11 / 0x15 / 0x1C) for
    /// the pet operations 0x11 / 0x1C and the storage of a COS: the gold (DWORD) of slot 0xFE, or
    /// the item of the slot in <paramref name="storage"/> (mode 1); no item: DWORD 0 for operation
    /// 0x11 into a dead cart, or for a pick up that used the item up (Params[0], operations 6 /
    /// 0x11). A pick up of operation 6 / 0x11 / 0x1C by another pet than this player's silk pet also
    /// tells that pet's owner (<see cref="NotifyPetOwner"/>).
    /// </summary>
    /// <remarks>
    /// Not ported yet: the quest item event 9 (RaiseEvent2, Phase 8) and CGame::AddCaravan of a
    /// player with a cart (the trade jobs).
    /// </remarks>
    private void WritePetPickAnswer(Game game, Msg msg, StorageUpdate update, CharacterObject owner, ItemStorage storage)
    {
        if (update.Operation is not (StorageOp.Pick or 0x0E or StorageOp.PetPick or 0x15 or 0x1C))
            return;
        if (update.Slot == GroundItem.GoldSlot)
        {
            msg.WriteUInt32(unchecked((uint)update.Costs[0]));
            return;
        }
        InventoryItem? item = storage[update.Slot];
        if (item == null)
        {
            if (update.Operation == StorageOp.PetPick && owner is CartObject && owner.LifeState == 2)
                msg.WriteUInt32(0);
            else if (update.Params[0] != 0 && update.Operation is StorageOp.Pick or StorageOp.PetPick)
                msg.WriteUInt32(0);
            return;
        }
        bool bPetNotice = false;
        if (update.Operation is StorageOp.Pick or 0x1C)
        {
            if (item.IsQuestOrEventItem)
                NoteOnce(ref s_nPetPickEventNoted, "the quest item event 9 of a picked item (Phase 8)");
            bPetNotice = true;
        }
        else if (update.Operation == StorageOp.PetPick)
        {
            if (CosMgr.HasCart)
                CosObject.NoteNotPortedOnce(ref s_nCaravanNoted, "CGame::AddCaravan of a pet's pick up for a player with a cart (the trade jobs)");
            bPetNotice = true;
        }
        else if (update.Operation == 0x0E && item.IsQuestOrEventItem)
        {
            NoteOnce(ref s_nPetPickEventNoted, "the quest item event 9 of a picked item (Phase 8)");
        }
        uint dwPetID = update.OwnerID;
        if (bPetNotice && dwPetID != 0 && dwPetID != GameID
            && (CosMgr.FindSilkPet() is not { } silkPet || dwPetID != silkPet.GameID))
        {
            GameObject? pet = game.FindObject(dwPetID);
            if (pet != null && pet is not CosObject)
                Diagnostics.AssertFail("CGObjPC::SendStorageUpdate: not a COS");
            if (pet is CosObject cos)
                NotifyPetOwner(cos, update);
        }
        ServerCommon.Util.ByteStream stream = new(0x1000);
        item.Write(stream, 1);
        msg.WriteBytes(stream.Data);
    }
}
