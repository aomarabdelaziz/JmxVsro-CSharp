using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The summon scrolls (TypeID4 2 of CGItemExpendable::UseSummonOrScroll, GItemExpendable.cpp:1240).
public static partial class ItemUse
{
    /// <summary>The code name of the scroll that may summon in a dungeon region.</summary>
    public const string AutoMobScrollCodeName = "ITEM_ETC_AUTOMOB";

    /// <summary>
    /// The summon scrolls (TypeID4 2 of CGItemExpendable::UseSummonOrScroll, vf307 0x49B9F0): the
    /// quest block 0x10000 (0x185F), a teleport (0x1869), motion 4 or a motion state change to 4
    /// waiting (5), the state byte 0x13 (2: 0x18AD, else 0x189D). The object is the code name of
    /// Params[0], with "_level step" (the largest of the item's slot levels not above the player's
    /// level; none: asserted, 5) when the item has slot levels; none, "xxx" or unknown: 5. Body
    /// mode 6 / 7 answers 0x187A; a COS of TypeID 1-2-3-1 / -2 in a world without scrolls 0x1879,
    /// a 1-2-3-2 one in job state 2 outside a battle field 0x1895; in a dungeon region (region ID
    /// bit 15) only ITEM_ETC_AUTOMOB (else 0x1879); a world without COS riding 0x1879; motion 0x11
    /// / 0x0F, casting or the protection wall 5. Then a transformation that is not of kind 4 ends,
    /// the hide buff stops, and: a COS (TypeID 1-2-3) is checked (CanSummonCOS; TypeID4 1 also needs
    /// PK state not 2, 0x1876; TypeID4 1 / 2 the state byte 0x0D 0, 0x1878) and added by a COS job
    /// (kind 0, no item; 1, or 0x1811 when it is not posted); TypeID4 3 / 4 assert and log "Invalid
    /// Summon Scroll Item!!" (0x1811); another object is a monster spawned within 70 of the
    /// player's first target (none, the player or not a character: 0x1873; the summon delay of 60 s
    /// running: 0x185B), 1.
    /// </summary>
    /// <remarks>
    /// The original reads the object +0x98 of the player (the game world, m_WorldContext +0x24) and
    /// calls its slot 48 (CGameWorld::IsCosRidingAllowed), and stops the hide buff (skill block
    /// +0x1EC, CGObjPC +0xC1C) by clearing its +0x10 (sSkillActor::dwActive); the port reads
    /// <see cref="GameObject.World"/> and <see cref="Skills.SkillAction.Active"/>. A monster object
    /// that is not a character reference is refused (5, asserted); the original would hand it to
    /// SpawnMonster.
    /// </remarks>
    private static ushort UseSummonScroll(Game game, PlayerCharacter player, InventoryItem item)
    {
        if (player.IsQuestBlocked(QuestBlockSummon))
            return 0x185F;
        if (player.TeleportState == 1)
            return 0x1869;
        if (player.MotionState == 4)
            return 5;
        if (player.FindMotionStateChangeValue() == 4)
            return 5;
        byte byState = player.State13;
        if (byState != 0)
            return byState == 2 ? (ushort)0x18AD : (ushort)0x189D;

        RefObjItem refItem = item.RefItem!;
        string codeName = refItem.Params[0].Desc;
        if (refItem.Slots.Count != 0)
        {
            // The level step of the owner: the largest entry not above the level.
            byte byLevel = player.Level;
            int nStep = -1;
            bool bAbove = false;
            foreach (byte bySlot in refItem.Slots)
            {
                if (bySlot > byLevel)
                {
                    bAbove = true;
                    break;
                }
                nStep = bySlot;
            }
            if (nStep < 0 || !bAbove)
            {
                Diagnostics.AssertFail("CGItemExpendable::UseSummonOrScroll: level step");
                return 5;
            }
            codeName += "_" + nStep.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        if (codeName.Length == 0)
            return 5;
        if (string.Equals(codeName, NoCosCodeName, StringComparison.OrdinalIgnoreCase))
            return 5;
        if (game.Services.RefData.FindRefObjByCodeName(codeName) is not { } obj)
            return 5;
        if (player.BodyMode is 7 or 6)
            return 0x187A;
        ushort wObjTypeID = obj.TypeID;
        if (game.IsNoScrollWorld(player.WorldID))
        {
            if (RefTypeID.Is(wObjTypeID, 1, 1, 2, 3, 2) || RefTypeID.Is(wObjTypeID, 1, 1, 2, 3, 1))
                return 0x1879;
        }
        if (player.JobState == 2 && player.Region is { } region && region.Ref?.IsBattleField == 0)
        {
            if (RefTypeID.Is(wObjTypeID, 1, 1, 2, 3, 2))
                return 0x1895;
        }
        if (player.Region != null && (player.Place.Region.Value & 0x8000) != 0)
        {
            // In a dungeon only the automatic monster scroll.
            if (!string.Equals(refItem.CodeName128, AutoMobScrollCodeName, StringComparison.OrdinalIgnoreCase))
                return 0x1879;
        }
        if (player.World is { } world && !world.IsCosRidingAllowed)
            return 0x1879;
        if (player.MotionState is 0x11 or 0x0F)
            return 5;
        if (player.IsCasting || player.SkillBlock.ShieldBuff != null)
            return 5;
        if (player.SkillBlock.TransformBuff is { } transform && player.SkillBlock.TransformKind != 4)
            game.SkillEngine.EndBuff(player, transform);
        if (player.SkillBlock.HideBuff is { } hide)
            hide.Active = 0;

        if (RefTypeID.Is(wObjTypeID, 1, 1, 2, 3))
        {
            // A COS (horse, pet, ...).
            if (obj is not RefObjChar refCos)
                return 5;
            ushort wResult = player.CanSummonCos(game, refCos);
            if (wResult != 1)
                return wResult;
            switch (wObjTypeID >> 11)
            {
                case 1:
                case 2:
                {
                    if ((wObjTypeID >> 11) == 1 && player.PKState == 2)
                        return 0x1876;
                    if (player.State0D != 0)
                        return 0x1878;
                    CosJob job = new(game);
                    if (!job.InitAddNew(player, refCos, null))
                        return 0x1811;
                    return game.PostTimedJob(job) ? (ushort)1 : (ushort)0x1811;
                }
                case 3:
                case 4:
                    Diagnostics.AssertFail("CGItemExpendable::UseSummonOrScroll: summon scroll COS");
                    Diagnostics.Log(LogFlags.FatalToFile, $"Invalid Summon Scroll Item!! RefObjCodeName[{refItem.CodeName128}]");
                    return 0x1811;
                default:
                    return wResult;
            }
        }

        // A monster next to the first target of the owner.
        CharacterObject? target = player.Relations.FirstTarget;
        if (target == null || target == player)
            return 0x1873;
        if (!player.StartSummonDelay())
            return 0x185B;
        if (obj is not RefObjChar refMonster)
        {
            Diagnostics.AssertFail("CGItemExpendable::UseSummonOrScroll: not a character");
            return 5;
        }
        game.SpawnMonster(target.Place, player.WorldID, player.LayerID, refMonster, null, null, 0.0f, 70.0f, 0, out _, true);
        return 1;
    }
}
