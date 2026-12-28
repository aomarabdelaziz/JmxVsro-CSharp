namespace JmxVsro.GameServer.Objects;

// The 60 s tick of a player (GObjPC.cpp: CGObjPC::OnTick60s, slot 366).
public sealed partial class PlayerCharacter
{
    private static int s_nRentTickNoted, s_nTick60EventNoted;

    /// <summary>
    /// CGObjPC::OnTick60s (slot 366, 0x4EB7C0; the 60 s schedule of CGObjChar::Init): the training
    /// camp buffs (<see cref="NotifyTrainingCampExpBuff"/> and <see cref="NotifyTrainingCampBuffs"/>,
    /// not forced), the rent items of both inventories, the open market goods of the ended services
    /// (COpenMarketMgr::UpdateOpenMarketGoods (0, JID); the original's time(0) is unused), then the
    /// world context controller's slot 12.
    /// </summary>
    /// <remarks>
    /// Not ported yet (each logs once): the rent items of the equipment / avatar slots
    /// (CGStorage::UpdateRentItemInEquipSlot: it compares the rent state each equipment kept when
    /// it was made, CGItemEquip +0x1E0, which the port's items do not keep) and the controller's
    /// slot 12 (every controller's: slot 417, RaiseEvent2 (14), the event handlers of the quest
    /// system).
    /// </remarks>
    public void OnTick60s(Game game)
    {
        NotifyTrainingCampExpBuff(game, false);
        NotifyTrainingCampBuffs(game, false);
        NoteOnce(ref s_nRentTickNoted, "the rent items of the equipment slots in the 60 s tick (CGStorage::UpdateRentItemInEquipSlot, the rent state CGItemEquip +0x1E0)");
        game.OpenMarket.UpdateOpenMarketGoods(0, JID);
        NoteOnce(ref s_nTick60EventNoted, "the event 14 of the 60 s tick (CWorldContextController slot 12, CGObjPC::vf417 RaiseEvent2; the quest event handlers)");
    }
}
