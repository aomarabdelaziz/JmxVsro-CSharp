using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

// Operations 0x1A / 0x1B: an item between the inventory and the inventory of a summoned silk pet
// (GObjPC_StorageManipulator.cpp CGObjPC::StorageOp_MoveAlliedStorage and CheckAlliedStorageMove).
public static partial class StorageCommands
{
    private static void RegisterAlliedPetHandlers(StorageOpHandler?[] handlers)
    {
        handlers[StorageOp.FromAlliedPet] = MoveAlliedStorage;
        handlers[StorageOp.ToAlliedPet] = MoveAlliedStorage;
    }

    /// <summary>
    /// CGObjPC::StorageOp_MoveAlliedStorage (operations 0x1A from the silk pet of the update's
    /// Dw0C, 0x1B to it): not a silk pet of the player 3; the checks of
    /// <see cref="CheckAlliedStorageMove"/>; then the item moves in memory and an item exchange job
    /// (context 4 for 0x1A, 3 for 0x1B: the pet and the player as the two sides) writes it; its
    /// completion answers 0xB034. 0x1811 (logged) when the job cannot be posted.
    /// </summary>
    public static ushort MoveAlliedStorage(Game game, PlayerCharacter player, StorageUpdate update)
    {
        byte byOperation = update.Operation;
        if (byOperation is not (StorageOp.ToAlliedPet or StorageOp.FromAlliedPet or 0x31 or 0x32))
            Diagnostics.AssertFail("CGObjPC::StorageOp_MoveAlliedStorage: operation");
        if (player.CosMgr.FindCos(update.Dw0C) is not { IsSilkPet: true } pet)
            return 3;

        ItemStorage to, from;
        switch (byOperation)
        {
            case StorageOp.FromAlliedPet:
                to = player.Inventory;
                from = pet.Inventory;
                break;
            case StorageOp.ToAlliedPet:
                to = pet.Inventory;
                from = player.Inventory;
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::StorageOp_MoveAlliedStorage: operation");
                return 5;
        }

        ushort wResult = CheckAlliedStorageMove(update, player.Inventory, pet.Inventory, out InventoryItem? item);
        if (wResult != StorageError.Ok || item == null)
            return wResult;

        TradeInfo trade = new()
        {
            ContextID = player.GameID,
            Step = 5,
            SlotIndex = 0xFFFFFFFF,
            Context = (byOperation == StorageOp.FromAlliedPet ? 1 : 0) + TradeContext.Pc3,
        };
        TradeSide petSide, playerSide;
        if (byOperation == StorageOp.FromAlliedPet)
        {
            petSide = trade.Sides[0];
            playerSide = trade.Sides[1];
        }
        else
        {
            playerSide = trade.Sides[0];
            petSide = trade.Sides[1];
        }
        petSide.ID = update.Dw0C;
        petSide.Name = (pet as PetObject)?.CharName ?? string.Empty;
        petSide.CharID = unchecked((uint)pet.ID64);
        petSide.Gold = 0;
        playerSide.ID = player.GameID;
        playerSide.Name = player.Name;
        playerSide.CharID = player.CharID;
        playerSide.Gold = 0;

        // The item goes to the side of its holder (TRADE_INFO::AddItem by the owner's game ID).
        TradeSide giver = byOperation == StorageOp.FromAlliedPet ? petSide : playerSide;
        giver.Items.Add(new TradeItem { Slot = update.SrcSlot, DBID = item.ID64, DestSlot = update.Slot });
        to.SetItem(update.Slot, from.PopItem(update.SrcSlot));

        bool bPosted = false;
        ItemExchangeJob job = new(game);
        if (job.Init(trade, update))
        {
            if (game.PostExchangeJob(job))
                bPosted = true;
        }
        else
        {
            job.ReturnToPool();
        }
        trade.Reset();
        if (bPosted)
            return StorageError.Ok;
        Diagnostics.Log(0x2000001,
            $"MoveAlliedStorageOperation Failed!! CharName[{player.Name}] SP operation[{byOperation}] from[{update.SrcSlot}]to[{update.Slot}]");
        return StorageError.PostFailed;
    }

    /// <summary>
    /// CGObjPC::CheckAlliedStorageMove (sub_523960): 0x1A a destination slot inside the inventory
    /// (2; a taken one becomes the first empty slot from 13, none 0x1807), an item in the pet's
    /// source slot (0x1811) that is not a quest or event item (0x1843); 0x1B the same into the pet
    /// (the first empty slot from 0), and the item may not be a summon item, a quest or event item,
    /// one that cannot be traded or a devil spirit (0x18B1). Another operation asserts (5).
    /// </summary>
    private static ushort CheckAlliedStorageMove(StorageUpdate update, ItemStorage inventory, ItemStorage petInventory, out InventoryItem? item)
    {
        item = null;
        if (update.Operation == StorageOp.FromAlliedPet)
        {
            if (update.Slot >= inventory.Size)
                return 2;
            if (inventory[update.Slot] != null)
            {
                update.Slot = inventory.FindFirstEmptySlot(FirstInventorySlot);
                if (update.Slot == 0xFF)
                    return StorageError.Full;
            }
            item = petInventory[update.SrcSlot];
            if (item == null)
                return StorageError.PostFailed;
            return item.IsQuestOrEventItem ? (ushort)0x1843 : StorageError.Ok;
        }
        if (update.Operation != StorageOp.ToAlliedPet)
        {
            Diagnostics.AssertFail("CGObjPC::CheckAlliedStorageMove: operation");
            return 5;
        }
        if (update.Slot >= petInventory.Size)
            return 2;
        if (petInventory[update.Slot] != null)
        {
            update.Slot = petInventory.FindFirstEmptySlot(0);
            if (update.Slot == 0xFF)
                return StorageError.Full;
        }
        item = inventory[update.SrcSlot];
        if (item == null)
            return StorageError.PostFailed;
        if (item.IsContainerSummoner || item.IsQuestOrEventItem || !item.CanTrade || item.IsDevilSpirit)
            return 0x18B1;
        return StorageError.Ok;
    }
}
