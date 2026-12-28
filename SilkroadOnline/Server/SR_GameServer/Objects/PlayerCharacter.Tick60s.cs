using JmxVsro.GameServer.Items;

namespace JmxVsro.GameServer.Objects;

// The 60 s tick of a player (GObjPC.cpp: CGObjPC::OnTick60s, slot 366).
public sealed partial class PlayerCharacter
{
    private static int s_nTick60EventNoted;

    /// <summary>
    /// CGObjPC::OnTick60s (slot 366, 0x4EB7C0; the 60 s schedule of CGObjChar::Init): the training
    /// camp buffs (<see cref="NotifyTrainingCampExpBuff"/> and <see cref="NotifyTrainingCampBuffs"/>,
    /// not forced), the rent items of both inventories, the open market goods of the ended services
    /// (COpenMarketMgr::UpdateOpenMarketGoods (0, JID); the original's time(0) is unused), then the
    /// world context controller's slot 12.
    /// </summary>
    /// <remarks>
    /// Not ported yet (logs once): the controller's slot 12 (every controller's: slot 417,
    /// RaiseEvent2 (14), the event handlers of the quest system).
    /// </remarks>
    public void OnTick60s(Game game)
    {
        NotifyTrainingCampExpBuff(game, false);
        NotifyTrainingCampBuffs(game, false);
        DateTime now = game.LocalNow();
        UpdateRentItems(Inventory, EquipSlots, now);
        UpdateRentItems(AvatarInventory, AvatarSlots, now);
        game.OpenMarket.UpdateOpenMarketGoods(0, JID);
        NoteOnce(ref s_nTick60EventNoted, "the event 14 of the 60 s tick (CWorldContextController slot 12, CGObjPC::vf417 RaiseEvent2; the quest event handlers)");
    }

    /// <summary>
    /// CGStorage::UpdateRentItems (GStorage.cpp:720; CGPCInventoryOP / CGAvatarInventoryOP vf43
    /// UpdateRentItemInEquipSlot with 13 / 5 slots): every worn equipment item whose rent was in
    /// force when it was made (<see cref="EquipStats.RentState"/> 1) and no longer is loses its
    /// modifiers quietly (RemoveItemParamEntries, 1) and keeps the new state; after a change the
    /// speeds are updated and the stats sent.
    /// </summary>
    public void UpdateRentItems(ItemStorage storage, int nSlots, DateTime localNow)
    {
        bool bChanged = false;
        for (int i = 0; i < nSlots && i < storage.Size; ++i)
        {
            if (storage[i] is not { IsEquip: true, Stats: { } stats } item)
                continue;
            int nState = item.GetRentState(localNow);
            if (stats.RentState == 1 && nState != 1)
            {
                bChanged = true;
                RemoveItemParamEntries(item, bQuiet: true);
                stats.RentState = nState;
            }
        }
        if (bChanged)
        {
            UpdateSpeed();
            SendCharStats();
        }
    }
}
