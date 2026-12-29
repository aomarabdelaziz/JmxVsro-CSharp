using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The end of the player's world entry (GObjPC.cpp: CGObjPC::OnEnteredWorld 2668).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::OnEnteredWorld (GObjPC.cpp:2668; the end of CGame::EnterWorld): a shield worn with a
    /// bow, a crossbow or a two-handed weapon (TypeID4 4 or 5) goes to the first empty inventory
    /// slot (a storage move 0, 7 to the slot, count 1; logged when there is none); the loaded COS
    /// are spawned (CGObjPC_COSManager::SpawnLoaded); the enter event 23 of kind 1 {player}, the
    /// quest event 30 (RaiseEvent2) and the relations hear of it (1).
    /// </summary>
    public void OnEnteredWorld(Game game)
    {
        if (Inventory[WeaponSlot] is { } weapon && Inventory[ShieldSlot] is { } shield)
        {
            bool bTwoHanded = weapon.IsWeapon && (weapon.TypeID & 0xF800) is 0x2000 or 0x2800;
            if ((weapon.IsBow || weapon.IsCrossBow || bTwoHanded) && shield.IsShield)
            {
                byte bySlot = Inventory.FindFirstEmptySlot(StorageCommands.FirstInventorySlot);
                if (bySlot == 0xFF)
                    Diagnostics.Log(LogFlags.FatalToFile, $"Char[{Name}] disarmed 2-hands weapon, but there are no empty slot!");
                else
                {
                    StorageUpdate update = new() { Operation = 0, SrcSlot = ShieldSlot, Slot = bySlot, Count = 1 };
                    Msg msg = new();
                    update.Write(msg, false);
                    StorageCommands.OnStorageRequest(game, this, msg);
                }
            }
        }
        CosMgr.SpawnLoaded(game);
        FireObjectEvent(Events.GameEvents.KindNotify, Events.GameEvents.EnterGame);
        RaiseEvent2(30, 0, null);
        NotifyRelations(1);
    }
}
