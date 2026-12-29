using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 6 pets: the gold and silk pets (CGObjCOS_GoldPet / CGObjCOS_SilkPet), their timed jobs
// (CTimedJobManagerForPet, the composite item keeper) and the storage operations of a pet.
internal static partial class GameServerTests
{
    public static void Pets()
    {
        using DiagScope diag = new();

        // The kinds of CGObjCOS_Pet: TypeID4 3 the gold pet, 4 the silk pet, others none.
        Check(PetObject.Create(RefTypeID.Pack(0, 1, 1, 2, 3, 3), new InstanceCOS()) is GoldPetObject, "1-2-3-3 is a gold pet");
        Check(PetObject.Create(RefTypeID.Pack(0, 1, 1, 2, 3, 4), new InstanceCOS()) is SilkPetObject, "1-2-3-4 is a silk pet");
        Check(PetObject.Create(RefTypeID.Pack(0, 1, 1, 2, 3, 2), new InstanceCOS()) is null, "a cart is no pet");
        Check(PetObject.Create(RefTypeID.Pack(0, 1, 1, 2, 3, 1), new InstanceCOS()) is null, "a vehicle is no pet");

        // The HGP percent of the gold pet (HGP * 100 / 10000).
        Check(GoldPetObject.GetHgpPercent(10000) == 100f && GoldPetObject.GetHgpPercent(2999) == 29.99f
              && GoldPetObject.GetHgpPercent(0) == 0f, "HGP percent");

        // CGStorage::SetSize: a size above the capacity grows the slots; a smaller one only the usable size.
        ItemStorage storage = new(StorageType.Inventory);
        Check(storage.SetSize(28) && storage.Size == 28 && storage.Capacity == 28, "SetSize 28 grows the storage");
        Check(storage.SetSize(20) && storage.Size == 20 && storage.Capacity == 28, "SetSize 20 keeps the capacity");
        storage.SetUsableSize(24);
        Check(storage.Size == 24 && storage.Capacity == 28, "usable size 24");

        // CTimedJobManagerForPet::CreateJob: 5 the composite item keeper, unknown categories none.
        TimedJobManagerForPet manager = new();
        Check(manager.CreateJob(null, TimedJobCategory.CompositeItem, 1) is PetCompositeItemKeeper, "category 5: composite item keeper");
        Check(manager.CreateJob(null, 9, 1) is null && diag.Logs.Contains("Oops, there is an unknown TimedJob!!! [Job Category: 9]"),
              "an unknown category is logged");
        Check(diag.Asserts.Count == 1, "the unknown category asserts: " + string.Join("; ", diag.Asserts));
        diag.Asserts.Clear();

        if (!HasLocalMapData())
        {
            Console.Write("(storage part skipped: no local data) ");
            return;
        }
        var (game, services, db, player, _, _, _) = StorageFixture(930, "PetOwner", []);

        // Operation 0x10 for a COS the player has not: 5 (StorageOp_MoveItem).
        StorageUpdate move = new() { Operation = StorageOp.PetMove, Dw30 = 4242, SrcSlot = 0, Slot = 1, Count = 1, PC = player, PC2 = player };
        Check(StorageCommands.MoveItem(game, player, move) == StorageError.InvalidOp, "pet move without the COS: 5");

        // A pet operation needs a COS as the owner (AQ_StorageUpdater::Init line 92).
        Check(StorageUpdateJob.Create(null, db, player, new StorageUpdate { Operation = StorageOp.PetPick, Slot = 3, PC = player, PC2 = player }) is null
              && diag.Logs.Contains("AQ_StorageUpdater::Init() Failed!! - Line: 92"), "pet pick with the player as the owner fails");
        diag.Asserts.Clear();

        // A pick into the silk pet's inventory: the statement uses the COS ID, the new item gets its ID64.
        SilkPetObject pet = (SilkPetObject)PetObject.Create(RefTypeID.Pack(0, 1, 1, 2, 3, 4), new InstanceCOS { ID = 55 })!;
        Check(pet.Inventory.SetSize(SilkPetObject.InventorySlots), "pet inventory");
        InventoryItem potion = InventoryItem.Create(new InstanceItem { RefItemID = StoragePotionRef, Data = 30 }, services.RefData)!;
        Check(pet.Inventory.SetItem(3, potion), "new stack in the pet's slot 3");
        StorageUpdate pick = new() { Operation = StorageOp.PetPick, Slot = 3, PC = player, PC2 = pet };
        StorageUpdateJob? job = StorageUpdateJob.Create(null, db, player, pick);
        Check(job != null && job.CharID == 55 && job.OwnerID == pet.GameID && job.JID == player.JID
              && job.Queries.SequenceEqual([$"{{CALL _STRG_ADD_EXPENDABLE (?, ?, 17,55, 3,{StoragePotionRef},30)}}"]),
              "pet pick: statement " + string.Join(" | ", job?.Queries ?? []));
        db.ParamsResult = (_, parameters) =>
        {
            parameters[0].Value = 7701;
            parameters[1].Value = 77;
            return 0;
        };
        Check(job!.HasItemResult && job.Execute() && job.Result == 7701, "pet pick: the ID64 returned");
        Check(job.ItemResultStorage(pet) is { } petStorage && job.SetItemDBID(petStorage, pet) && potion.ID64 == 7701,
              "pet pick: the item in the pet's inventory gets its ID64");

        // The merge of a pick into a pet's stack: the slot updater with the pet as the owner.
        StorageUpdate merge = new() { Operation = StorageOp.PetPick, Slot = 3, PC = player, PC2 = pet };
        merge.Params[0] = 1;
        StorageSlotJob? slot = StorageSlotJob.Create(null, db, player, merge);
        Check(slot != null && slot.OwnerID == pet.GameID && slot.Queries.Count == 0, "pet merge: no statement for a stack not full");

        // A part of the pet's stack sold to an NPC (operation 0x14, Params[0] 1): the slot updater
        // updates the stack of the source slot (AQ_SlotUpdater::Init cases 9 / 20).
        StorageUpdate sell = new() { Operation = StorageOp.PetSell, SrcSlot = 3, PC = player, PC2 = pet };
        sell.Params[0] = 1;
        StorageSlotJob? sold = StorageSlotJob.Create(null, db, player, sell);
        Check(sold != null && sold.OwnerID == pet.GameID && sold.Queries.Count == 1, "pet sell of a part: the stack's update");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join("; ", diag.Asserts));
    }
}
