using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Objects.Npc;

// The drops of an NPC (GObjNPC.cpp: CGObjNPC::DropItems slot 398, CanDropItem slot 397).
public abstract partial class NpcObject
{
    /// <summary>The parameter of a player's extra gold of the drops, in percent (GetParam(0xB6)).</summary>
    public const ushort ParamDropGoldBonus = 0xB6;

    /// <summary>
    /// m_Inventory: the items the NPC drops when it dies (a monster's from
    /// <see cref="MonsterObject.CreateInventory"/>); not loaded for an NPC without drops.
    /// </summary>
    public ItemStorage Inventory { get; protected init; } = new(StorageType.Inventory);

    /// <summary>CGObjChar::CanDropItem (slot 397): an NPC drops nothing; a monster decides by the killer (<see cref="MonsterObject"/>).</summary>
    protected virtual bool CanDropItem(Game game, PlayerCharacter? killer, InventoryItem item) => false;

    /// <summary>
    /// CGObjNPC::DropItems (slot 398): nothing for a quest NPC ("_QT_" in its name) or without an
    /// inventory. Every item of the inventory leaves it: one the NPC may not drop
    /// (<see cref="CanDropItem"/>) is gone; gold grows by the configured coefficient above 1 and the
    /// killer's parameter 0xB6; a player killer becomes the pick owner (not of specialty goods nor
    /// of MOB_RM_ROC's drops); the rent meter of a packed rental starts; the item drops around the
    /// NPC (reason 5) or is gone when it cannot. True when an item was dropped.
    /// </summary>
    /// <remarks>
    /// The original's killer is any character, but <see cref="DistributeExp"/> only ever names a
    /// player (a COS attacker counts for its owner), so the killer is typed as one. The emptied inventories (Clear2) need nothing:
    /// every slot was taken.
    /// </remarks>
    internal virtual bool DropItems(Game game, PlayerCharacter? killer)
    {
        string name = Record.GetName();
        if (name.Contains("_QT_", StringComparison.Ordinal))
            return false;
        if (!Inventory.HasOwner)
            return false;

        bool bRoc = string.Equals(name, "MOB_RM_ROC", StringComparison.OrdinalIgnoreCase);
        int nCount = Inventory.Size;
        // The extra gold: the configured coefficient above 1 plus parameter 0xB6 of the killer.
        float fGoldBonus = 0.0f;
        float fCoef = game.Config.DropGoldAmountCoef;
        if (fCoef > 1.001f)
            fGoldBonus = (float)(fCoef - 1.0);
        if (killer != null)
        {
            float fParam = (float)(killer.GetParam(ParamDropGoldBonus) / 100.0);
            if (fParam >= 0.000001f)
                fGoldBonus = fParam + fGoldBonus;
        }

        bool bResult = false;
        for (int i = 0; i < nCount; ++i)
        {
            InventoryItem? item = Inventory.PopItem(i);
            if (item == null)
                continue;
            if (!CanDropItem(game, killer, item))
                continue;
            if (item.IsGold && fGoldBonus > 0.000001f)
                item.Record.Data = (int)((fGoldBonus + 1.0) * unchecked((uint)item.Record.Data));
            bResult = true;
            GroundItem? ground = game.CreateGroundItem(item, WorldID, LayerID, this);
            if (ground == null)
                continue;
            if (killer != null && !item.IsSpecialty && !bRoc)
                ground.SetPickOwner(killer.JID);
            item.Record.StartPackedRentMeter();
            if (ground.DropToGround(game, WorldID, LayerID, Place, Objects.PlaceReason.ItemDrop) == 0)
                game.RemoveObject(ground);
        }
        return bResult;
    }
}
