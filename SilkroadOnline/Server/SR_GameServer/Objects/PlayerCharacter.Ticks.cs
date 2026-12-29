using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The 10 s, 60 s and 600 s ticks of a player (GObjPC.cpp: CGObjPC::OnTick10s slot 365,
// OnTick60s slot 366, OnTick600s slot 367).
public sealed partial class PlayerCharacter
{
    /// <summary>The packed local time the 600 s tick sends: {DWORD packed time}.</summary>
    public const ushort MsgLocalTime = 0x34BE;

    /// <summary>The kind of 0x3078 an avatar item whose period is over gets: {BYTE 3, BYTE slot}.</summary>
    public const byte AvatarPeriodOver = 3;

    /// <summary>
    /// CGObjPC::OnTick10s (slot 365, 0x4EB7A0): CheckAvatarRentalItems (sub_4F1550), the avatar
    /// inventory's CGAvatarInventoryOP::CheckRentalItemValidity (vf37, 0x4BBD60): every avatar item
    /// whose period is over (<see cref="InventoryItem.IsAvatarPeriodValid"/>) leaves the parameters
    /// (RemoveItemParamEntries, not quiet) and its plus skills (DetachOptLevelBonus; another result
    /// than 1 is logged) and its owner gets 0x3078 {3, slot}. The item stays in its slot.
    /// </summary>
    /// <remarks>
    /// As in the original, an expired item is handled again on every tick until it leaves the slot.
    /// The original only asserts the world context controller here.
    /// </remarks>
    public void OnTick10s(Game game)
    {
        long nNow = game.UnixNow();
        int nCount = AvatarInventory.Size;
        for (int i = 0; i < nCount; ++i)
        {
            if (AvatarInventory[i] is not { } item || item.IsAvatarPeriodValid(nNow))
                continue;
            RemoveItemParamEntries(item, bQuiet: false);
            if (DetachOptLevelBonus(item) != 1)
                Diagnostics.Log(LogFlags.FatalToFile, "CGItemEquip::DetachAbilityByItemOptLevel() - What the hell? -_-;");
            if (AllocClientMsg(Items.Consumables.ItemUse.MsgAvatarPeriod) is { } msg)
            {
                msg.WriteByte(AvatarPeriodOver);
                msg.WriteByte((byte)i);
                SendClientMsg(msg);
            }
        }
    }

    /// <summary>CGObjPC::OnTick600s (slot 367, 0x4EB850): SendLocalTime (sub_4F1560), 0x34BE with the packed local time.</summary>
    public void OnTick600s(Game game)
    {
        if (AllocClientMsg(MsgLocalTime) is { } msg)
        {
            msg.WriteUInt32(PackedDateTime.Pack(game.LocalNow()));
            SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CGObjPC::OnTick60s (slot 366, 0x4EB7C0; the 60 s schedule of CGObjChar::Init): the training
    /// camp buffs (<see cref="NotifyTrainingCampExpBuff"/> and <see cref="NotifyTrainingCampBuffs"/>,
    /// not forced), the rent items of both inventories, the open market goods of the ended services
    /// (COpenMarketMgr::UpdateOpenMarketGoods (0, JID); the original's time(0) is unused), then the
    /// world context controller's slot 12.
    /// </summary>
    /// <remarks>
    /// Every controller's slot 12 (CWorldContextController::ForwardSlot12 0x605400, the siege's
    /// through vf418) is CGObjPC::vf417 (0x52B030): the quest event 14 (RaiseEvent2 with the player).
    /// </remarks>
    public void OnTick60s(Game game)
    {
        NotifyTrainingCampExpBuff(game, false);
        NotifyTrainingCampBuffs(game, false);
        DateTime now = game.LocalNow();
        UpdateRentItems(Inventory, EquipSlots, now);
        UpdateRentItems(AvatarInventory, AvatarSlots, now);
        game.OpenMarket.UpdateOpenMarketGoods(0, JID);
        RaiseEvent2(14, 0, this);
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
