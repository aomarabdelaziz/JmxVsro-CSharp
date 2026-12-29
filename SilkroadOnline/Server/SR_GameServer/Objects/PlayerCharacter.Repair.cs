using JmxVsro.GameServer.Items;

namespace JmxVsro.GameServer.Objects;

// The durability of the inventory items of the player (GObjPC.cpp:6043 OffsetItemDurability,
// 6142 ApplyRepair).
public sealed partial class PlayerCharacter
{
    /// <summary>The durability change of an item: {slot, the new durability}.</summary>
    public const ushort MsgItemDurability = 0x3052;
    /// <summary>The gold reason of a repair (OffsetGold 0x18).</summary>
    public const int GoldReasonRepair = 0x18;

    /// <summary>
    /// CGObjPC::OffsetItemDurability (slot 312, GObjPC.cpp:6043): nothing (0) for a delta of 0, no
    /// equipment in the slot, or a broken item that would lose more. The durability changes
    /// (<see cref="InventoryItem.ChangeDurability"/>); an equipped item (slot below 13) that comes
    /// back from 0 has its parameters applied again, one that falls to 0 loses them (each time the
    /// item buffs are applied again and the stats go to the client); 0x3052 {slot, durability}; 1.
    /// </summary>
    public int OffsetItemDurability(Game game, byte bySlot, int nDelta)
    {
        if (nDelta == 0)
            return 0;
        InventoryItem? item = Inventory[bySlot];
        if (item == null || !item.IsEquip)
            return 0;
        int nOld = item.Record.Data;
        if (nOld == 0 && nDelta <= 0)
            return 0;
        int nNew = item.ChangeDurability(nDelta);
        if (bySlot < FirstBagSlot)
        {
            if (nOld == 0)
            {
                if (nNew != 0)
                {
                    RemoveItemParamEntries(item, false);
                    ApplyEquipToOwner(item);
                    game.SkillEngine.ReapplyItemBuffs(this);
                    SendCharStats();
                }
            }
            else if (nNew == 0)
            {
                RemoveItemParamEntries(item, false);
                game.SkillEngine.ReapplyItemBuffs(this);
                SendCharStats();
            }
        }
        if (AllocClientMsg(MsgItemDurability) is { } msg)
        {
            msg.WriteByte(bySlot).WriteInt32(nNew);
            SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// CGObjPC::ApplyRepair (sub_4E7210): the durability of the slot grows by
    /// <paramref name="nRepair"/>; when it changed the gold is paid (reason 0x18, 0x304E kind 1).
    /// </summary>
    public void ApplyRepair(Game game, byte bySlot, int nRepair, long nGold)
    {
        int nResult = OffsetItemDurability(game, bySlot, nRepair);
        if (nResult == 1)
            OffsetGold(game.Services.Log, -nGold, GoldReasonRepair, nResult, 0);
    }
}
