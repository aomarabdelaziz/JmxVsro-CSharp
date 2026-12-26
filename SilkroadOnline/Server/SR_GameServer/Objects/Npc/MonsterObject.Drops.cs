using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Npc;

// The drops of a monster (GObjMob.cpp: CGObjMob::CreateInventory slot 349, CanDropItem slot 397,
// DropItems slot 398).
public sealed partial class MonsterObject
{
    /// <summary>The shard manager notice kind of a unique monster's death (0x7808 {0x300C, 0x0C06, RefObjID, killer name}).</summary>
    public const ushort UniqueKilledNotice = 0x0C06;

    /// <summary>
    /// CGObjMob::CreateInventory (slot 349, from CGObjChar::Initialize): no drops for MOB_AUTOMOB or
    /// an InventorySize of 0xFF; else the drops of the reference monster and the rarity
    /// (<see cref="Items.Drops.MonsterDropGenerator"/>, the drop ratio above 1.01) into an inventory
    /// of at least 60 slots (classes 3 / 5 / 8), 30 (4 / 7) or 9. False when the inventory cannot
    /// take them (the spawn fails).
    /// </summary>
    public bool CreateInventory(Game game)
    {
        if (Inventory.HasOwner)
            Diagnostics.AssertFail("CGObjMob::CreateInventory: created twice");
        if (Ref is not RefObjChar refChar)
            return true;
        if (string.Equals(refChar.CodeName128, "MOB_AUTOMOB", StringComparison.OrdinalIgnoreCase))
            return true;
        if (refChar.InventorySize == 0xFF)
            return true;

        int nMinSize = Class switch
        {
            3 or 5 or 8 => 60,
            4 or 7 => 30,
            _ => 9,
        };
        float fRatio = 1.0f;
        if (game.Config.DropItemRatio > 1.01f)
            fRatio = game.Config.DropItemRatio;

        List<InstanceItem> items = [];
        game.DropGenerator.Generate(refChar, () => game.RentItemTable, Rarity, items, fRatio);
        if (items.Count > nMinSize)
            nMinSize = items.Count;
        if (items.Count == 0)
            return true;
        return Inventory.Load(nMinSize, nMinSize, items, null, null, null, game.Services.RefData,
                              new StorageOwner(Record.GetName(), 0, false, TypeID));
    }

    /// <summary>
    /// CGObjMob::CanDropItem (slot 397): only for a player killer; 100 % less 4 % a level the
    /// killer's MaxLevel is more than 6 above the monster's, times the killer's drop rate (0: never),
    /// at most 100; dropped when rand() % 101 is at most that.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the world timer of a class 7 monster (m_bWorldTimer, x4; with the instance
    /// worlds of Phase 7) is never set, so its x4 never applies.
    /// </remarks>
    protected override bool CanDropItem(Game game, PlayerCharacter? killer, InventoryItem item)
    {
        if (killer == null)
            return false;
        int nChance = 100;
        int nLevel = killer.GetMaxLevel();
        if (nLevel - Level > 6)
        {
            int nDiff = nLevel - Level;
            nChance = (int)((1.0 - nDiff * 0.03999999910593033) * 100.0);
        }
        float fRate = killer.DropRate;
        if (fRate == 0.0f)
            return false;
        int nValue = (int)((double)fRate * nChance);
        if (nValue > 0 && nValue >= 100)
            nValue = 100;
        return game.Rand() % 101 <= nValue;
    }

    /// <summary>
    /// CGObjMob::DropItems (slot 398): nothing for a special spawn whose value 20 is 1; a unique
    /// monster killed by a player who is no GM tells the shard manager 0x7808 {0x300C, 0x0C06,
    /// RefObjID, the killer's name (its nickname with a job suit)} unless the world controls the
    /// unique messages; then the NPC's drops.
    /// </summary>
    internal override bool DropItems(Game game, PlayerCharacter? killer)
    {
        uint dwRefObjID = unchecked((uint)Record.RefCharID);
        if (game.SpecialSpawns.GetEntryValue20(dwRefObjID) == 1)
            return false;
        if (Class == MonsterClass.Unique && killer != null)
        {
            if (game.Worlds.FindWorld(WorldID) is not { IsUniqueSpawnMsgControlled: true } && !killer.IsGM)
            {
                Msg msg = new(Game.MsgShardNotice);
                msg.WriteUInt16(0x300C).WriteUInt16(UniqueKilledNotice).WriteUInt32(dwRefObjID)
                   .WriteString(killer.GetJobState() == 4 ? killer.Name : killer.NickName);
                game.ShardManagerSender(msg);
            }
        }
        return base.DropItems(game, killer);
    }
}
