using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Skills;

// The equipment rolls of the skill part (GObjChar.cpp: CGObjChar::RollStorageState and
// CGObjChar::RollBeserkState): a hit or a 'pcdu' status wears an equipped item of a player.
public sealed partial class SkillEngine
{
    // The roll kind of 'pcdu' (CGCharSkillBlock::Roll's flags 0x4A000000).
    private const uint RollStorage = 0x4Au << 24;

    /// <summary>
    /// CGObjChar::RollStorageState ('pcdu', GObjChar.cpp): a player's item of slot 6
    /// (<paramref name="nKind"/> 1) or 7 (2) with durability left loses one point by a roll (kind
    /// 0x4A) on <paramref name="nChance"/>. Nothing for another character or kind.
    /// </summary>
    public static void RollStorageState(Game game, CharacterObject chr, int nKind, int nChance)
    {
        if (chr is not PlayerCharacter pc)
            return;
        byte bySlot;
        if (nKind == 1)
            bySlot = 6;
        else if (nKind == 2)
            bySlot = 7;
        else
            return;
        if (pc.Inventory[bySlot] is not { } item)
            return;
        // The durability (Data) of the item's record.
        if (item.Record.Data <= 0)
            return;
        if (pc.SkillBlock.Roll(nChance, RollStorage))
            pc.OffsetItemDurability(game, bySlot, -1);
    }

    /// <summary>
    /// CGObjChar::RollBeserkState (GObjChar.cpp): the wear of a player's equipment by the hits of a
    /// skill. The chance is twice the low byte of <paramref name="nLevel"/> (0 .. 100), each roll
    /// abs(rand()) % 100 + 1 at most the chance. Kind 0 (the caster's hits) wears slot 6; kind 1
    /// (the hits a target took) the first slot of 0 .. 7 but 6 whose roll passes; kind 2 (the
    /// blocked hits) slot 7. The item loses one point of durability.
    /// </summary>
    public void RollBeserkState(CharacterObject chr, byte byKind, int nLevel)
    {
        if (chr is not PlayerCharacter pc)
            return;
        int nChance = 2 * (byte)nLevel;
        if (nChance < 0)
            nChance = 0;
        else if (nChance >= 100)
            nChance = 100;
        byte bySlot;
        switch (byKind)
        {
            case 0:
                if (RandomPercent() > nChance)
                    return;
                bySlot = 6;
                break;
            case 1:
            {
                int i;
                for (i = 0; i <= 7; ++i)
                {
                    if (i != 6 && RandomPercent() <= nChance)
                        break;
                }
                if (i > 7)
                    return;
                bySlot = (byte)i;
                break;
            }
            case 2:
                if (RandomPercent() > nChance)
                    return;
                bySlot = 7;
                break;
            default:
                return;
        }
        pc.OffsetItemDurability(_game, bySlot, -1);
    }

    // abs(rand()) % 100 + 1 (rand() is 0 .. 0x7FFF).
    private static int RandomPercent() => Random.Shared.Next(0x8000) % 100 + 1;
}
