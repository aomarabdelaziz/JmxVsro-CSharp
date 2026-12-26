using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The ammunition of the player (GObjPC.cpp: GetAmmo sub_4EC220, GetAmmoCount sub_4EC250,
// ReloadAmmo sub_4EC340, AutoReloadMagazine 0x4EC290).
public sealed partial class PlayerCharacter
{
    /// <summary>CGObjPC::GetAmmo (sub_4EC220): the item of the ammunition slot (7) when it is a bullet.</summary>
    public InventoryItem? GetAmmo() => Inventory[ShieldSlot] is { IsBullet: true } item ? item : null;

    /// <summary>
    /// CGObjPC::GetAmmoCount (sub_4EC250): the count of the ammunition, -1 without one (asserted
    /// for an item that is no bullet).
    /// </summary>
    public int GetAmmoCount()
    {
        if (Inventory[ShieldSlot] is not { } item)
            return -1;
        if (!item.IsBullet)
        {
            Diagnostics.AssertFail("CGObjPC::GetAmmoCount: not a bullet");
            return -1;
        }
        return item.Record.Data;
    }

    /// <summary>
    /// CGObjPC::AutoReloadMagazine (0x4EC290): the ammunition loses <paramref name="nUsed"/> (the
    /// count stays at least 0); an empty one is reloaded, the player disconnected when that fails.
    /// False without ammunition (asserted) or on that failure.
    /// </summary>
    public bool AutoReloadMagazine(Game game, int nUsed)
    {
        if (Inventory[ShieldSlot] is not { IsBullet: true } ammo)
        {
            Diagnostics.AssertFail("CGObjPC::AutoReloadMagazine: no ammunition");
            return false;
        }
        if (ammo.Record.Data <= 0)
            Diagnostics.AssertFail("CGObjPC::AutoReloadMagazine: empty ammunition");
        int nCount = ammo.Record.Data - nUsed;
        if (nCount < 0)
            nCount = 0;
        ammo.Record.Data = nCount;
        if (nCount > 0 || ReloadAmmo(game, ammo))
            return true;
        Diagnostics.Log(0x1000000, "AutoReloadMagazine() failed!! on ::ConsumeAmmo() UserLogOut!");
        game.DisconnectPlayer(this, 4);
        return false;
    }

    /// <summary>
    /// CGObjPC::ReloadAmmo (sub_4EC340): the next stack of the same TypeID from slot 13 on moves
    /// to the ammunition slot (operation 0, handled as a storage request of the player); without
    /// one the empty ammunition is deleted (DelItem_EXT), the player disconnected when that fails.
    /// </summary>
    private bool ReloadAmmo(Game game, InventoryItem ammo)
    {
        if (!ammo.IsBullet)
            Diagnostics.AssertFail("CGObjPC::ReloadAmmo: not a bullet");
        InventoryItem? next = Inventory.FindItemHasSameTID(true, StorageCommands.FirstInventorySlot, Inventory.Capacity,
                                                           ammo.TypeID, out byte bySlot);
        if (next != null && bySlot != 0xFF)
        {
            StorageUpdate update = new()
            {
                SrcSlot = bySlot,
                Operation = 0,
                Slot = ShieldSlot,
                Count = next.StockCount,
            };
            Msg msg = new();
            update.Write(msg, false);
            StorageCommands.OnStorageRequest(game, this, msg);
            return true;
        }
        if (InventoryOps.DelItemExt(game, this, InventoryOps.KindInventory, ShieldSlot, -1, out _, 2, 0))
            return true;
        Diagnostics.Log(0x1000000, "::AutoReloadMagazine() call DelItem_EXT() returned fail!!.");
        game.DisconnectPlayer(this, 4);
        return false;
    }
}
