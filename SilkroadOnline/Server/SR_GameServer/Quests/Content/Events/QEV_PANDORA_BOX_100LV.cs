using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.GameServer.ServerEvents;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_PANDORA_BOX_100LV (QEV_PANDORA_BOX_100LV.h, C133; vftable 0xB2AB64, code in
/// QEV_WINTER_EVENT_2009.cpp; object g_QEV_PANDORA_BOX_100LV 0xD239E0, dynamic initializer
/// sub_872D50): the summon event 10100. The box ITEM_ETC_E060517_MON_GENERATION_BOX used
/// (CSummonScrollEvent::CheckRaise, slot 24) spawns MOB_EVENT_PANDORA next to the player and an event
/// daemon job around it that spawns ten MOB_EVE_STRONG_* monsters of the player's level band.
/// </summary>
public sealed class QEV_PANDORA_BOX_100LV() : SummonScrollEvent("QEV_PANDORA_BOX_100LV")
{
    private const string PandoraBoxItem = "ITEM_ETC_E060517_MON_GENERATION_BOX";

    // vf22's (level, monster) pairs in the binary's order.
    private static readonly (int Level, string Mob)[] s_levelMobs =
    [
        (21, "MOB_EVE_STRONG_AM_CRAB_CLON"), (22, "MOB_EVE_STRONG_WC_DEVILBUG"), (23, "MOB_EVE_STRONG_AM_CRAB"), (24, 
        "MOB_EVE_STRONG_AM_WOLF_CLON"), (25, "MOB_EVE_STRONG_WC_DEMONHORSE"), (26, "MOB_EVE_STRONG_AM_ARCHER_CLON"), 
        (27, "MOB_EVE_STRONG_WC_EARTHGHOST"), (28, "MOB_EVE_STRONG_WC_EARTHGHOST_CLON"), (28, 
        "MOB_EVE_STRONG_AM_SOLDIER"), (29, "MOB_EVE_STRONG_AM_PUNISHER_CLON"), (30, "MOB_EVE_STRONG_WC_HYEONGCHEON"), 
        (31, "MOB_EVE_STRONG_CA_PERYTON_CLON"), (32, "MOB_EVE_STRONG_OA_SCORPION"), (33, 
        "MOB_EVE_STRONG_CA_ONG_CLON"), (34, "MOB_EVE_STRONG_CA_ONG"), (35, "MOB_EVE_STRONG_OA_YEOWA_CLON"), (36, 
        "MOB_EVE_STRONG_OA_BLACKROBBERARCHER"), (37, "MOB_EVE_STRONG_CA_MONKEY_CLON"), (38, 
        "MOB_EVE_STRONG_OA_BLACKROBBER"), (39, "MOB_EVE_STRONG_CA_GOLEM_CLON"), (40, 
        "MOB_EVE_STRONG_OA_REDSCORPION"), (41, "MOB_EVE_STRONG_OA_REDEYEGHOST"), (42, 
        "MOB_EVE_STRONG_OA_REDEYEGHOST_CLON"), (43, "MOB_EVE_STRONG_KT_ONG_CLON2"), (44, 
        "MOB_EVE_STRONG_KT_BUNWANG_CLON"), (45, "MOB_EVE_STRONG_KT_BUNWANG"), (46, 
        "MOB_EVE_STRONG_KT_DESERTTRUNKZ_CLON"), (47, "MOB_EVE_STRONG_KT_WHITESPIDER_CLON"), (48, 
        "MOB_EVE_STRONG_KT_WHITESPIDER"), (49, "MOB_EVE_STRONG_KT_MUJIGI"), (50, "MOB_EVE_STRONG_KT_MUJIGI_CLON"), 
        (51, "MOB_EVE_STRONG_KK_ISHADE"), (52, "MOB_EVE_STRONG_KK_SPIDER_CLON"), (53, "MOB_EVE_STRONG_KK_SPIDER"), 
        (54, "MOB_EVE_STRONG_KK_PENON_F"), (55, "MOB_EVE_STRONG_KK_PENON_W"), (56, "MOB_EVE_STRONG_KK_PLANAR"), (57, 
        "MOB_EVE_STRONG_KK_PLANAR_CLON"), (58, "MOB_EVE_STRONG_KK_GWHITESPIDER"), (59, "MOB_EVE_STRONG_KK_YETI"), 
        (60, "MOB_EVE_STRONG_KK_YETI_CLON"), (61, "MOB_EVE_STRONG_DH_BUGGHOST_CLON"), (62, 
        "MOB_EVE_STRONG_DH_WORKEARTHGHOST_CLON"), (63, "MOB_EVE_STRONG_DH_BUGGHOST"), (64, 
        "MOB_EVE_STRONG_DH_WORKEARTHGHOST"), (65, "MOB_EVE_STRONG_DH_SOLDIEREARTHGHOST_CLON"), (66, 
        "MOB_EVE_STRONG_DH_SOLDIEREARTHGHOST"), (67, "MOB_EVE_STRONG_DH_BLINDMON_CLON"), (68, 
        "MOB_EVE_STRONG_DH_BLINDMON"), (69, "MOB_EVE_STRONG_DH_YACHA_CLON"), (70, 
        "MOB_EVE_STRONG_RM_FEATHERMASK_CLON"), (71, "MOB_EVE_STRONG_TK_BONESOLDIER_CLON"), (72, 
        "MOB_EVE_STRONG_RM_ROCKY_CLON"), (73, "MOB_EVE_STRONG_RM_FEATHERMASK"), (74, 
        "MOB_EVE_STRONG_TK_BONEHUNTER_CLON"), (75, "MOB_EVE_STRONG_RM_GOAT_CLON"), (76, 
        "MOB_EVE_STRONG_TK_BONEHUNTER"), (77, "MOB_EVE_STRONG_TK_BONEMAGE_CLON"), (78, 
        "MOB_EVE_STRONG_RM_WINGTRIBE_CLON"), (79, "MOB_EVE_STRONG_TK_BONEGENERAL_CLON"), (80, 
        "MOB_EVE_STRONG_RM_WINGTRIBE"), (81, "MOB_EVE_STRONG_TQ_TOMBSOLDIER_CLON2"), (82, 
        "MOB_EVE_STRONG_RM_ANTELOPE_CLON"), (83, "MOB_EVE_STRONG_TQ_QINSHITOMBSTONE_CLON"), (84, 
        "MOB_EVE_STRONG_TQ_TOMBARCHER_CLON2"), (85, "MOB_EVE_STRONG_RM_WINGTRIBESPEAR_CLON"), (86, 
        "MOB_EVE_STRONG_TQ_TOMBSTONEGHOST_CLON2"), (87, "MOB_EVE_STRONG_RM_WINGTRIBESPEAR"), (88, 
        "MOB_EVE_STRONG_TQ_ROYALSOLDIER_CLON2"), (89, "MOB_EVE_STRONG_TQ_ROYALSOLDIER_CLON"), (90, 
        "MOB_EVE_STRONG_TQ_TOMBBUGGHOST_CLON2"), (91, "MOB_EVE_STRONG_TQ_SNAKESLAVE_CLON2"), (92, 
        "MOB_EVE_STRONG_TQ_SNAKEWOMAN_CLON2"), (93, "MOB_EVE_STRONG_TQ_SNAKESLAVE_CLON"), (94, 
        "MOB_EVE_STRONG_TQ_SNAKEDEMON_CLON2"), (95, "MOB_EVE_STRONG_TQ_SNAKESLAVE"), (96, 
        "MOB_EVE_STRONG_TQ_SNAKEDEMON_CLON"), (97, "MOB_EVE_STRONG_TQ_SNAKEMAN_CLON2"), (98, 
        "MOB_EVE_STRONG_TQ_SNAKEMAN_CLON"), (99, "MOB_EVE_STRONG_TQ_SNAKEMAN"), (100, "MOB_EVE_STRONG_TQ_MANGNYANG"), 
        (101, "MOB_EVE_STRONG_SD_WENEG"), (102, "MOB_EVE_STRONG_SD_KEISAS"), (103, "MOB_EVE_STRONG_SD_SAND_HYENA"), 
        (104, "MOB_EVE_STRONG_SD_RERET"), (105, "MOB_EVE_STRONG_SD_MUMMY_RAGE"), (106, "MOB_EVE_STRONG_SD_TELBASTA"), 
        (107, "MOB_EVE_STRONG_SD_EVILBUG"), (108, "MOB_EVE_STRONG_SD_BLOODKHEPRI"), (109, "MOB_EVE_STRONG_SD_AKERU"), 
        (110, "MOB_EVE_STRONG_SD_SOPEDU"),
    ];

    /// <summary>+2C0 m_nDaemonSerial: the tick count of slot 21, +1 per daemon.</summary>
    public int DaemonSerial;

    /// <summary>+2C4 m_mapLevelMob: level -> reference object IDs (a multimap; the IDs of a level in the insertion order).</summary>
    public SortedDictionary<int, List<uint>> LevelMobs { get; } = [];

    /// <summary>
    /// vf21 (0x872DD0): the ID 10100, one drop item (the box) registered (slot 25); the daemon serial
    /// starts at the tick count; then the level table (slot 22). 1, or 0 (asserted) when the box is
    /// not registered.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        ID = EventPandoraBox;
        DropItemCount = 1;
        DropItems[0] = PandoraBoxItem;
        if (RegisterAtItem(game, PandoraBoxItem) == 0)
        {
            Diagnostics.AssertFail("CQEV_PANDORA_BOX_100LV::SetupConfig: " + PandoraBoxItem);
            return 0;
        }
        DaemonSerial = unchecked((int)(uint)Environment.TickCount);
        SetupLevelMonsters(game);
        return 1;
    }

    /// <summary>vf22 (0x872E20): the (level, MOB_EVE_STRONG_*) table into <see cref="LevelMobs"/> (the reference IDs; 91 pairs, levels 21 .. 110; unknown monsters are skipped).</summary>
    public override void SetupLevelMonsters(Game game)
    {
        LevelMobs.Clear();
        foreach ((int nLevel, string mob) in s_levelMobs)
        {
            if (game.RefData.FindRefObjByCodeName(mob) is not { } refObj)
                continue;
            if (!LevelMobs.TryGetValue(nLevel, out List<uint>? ids))
                LevelMobs[nLevel] = ids = [];
            ids.Add(unchecked((uint)refObj.ID));
        }
    }

    /// <summary>
    /// vf23 (0x8758F0): the first entry of a level not below <paramref name="nLevel"/> (110 at most;
    /// none: asserted, 0) and up to nine after it (any level); with fewer than ten the list starts
    /// with copies of the last one, then the found ones from the last to the first.
    /// <paramref name="byCount"/> and the result: the number written (10).
    /// </summary>
    public override int GetLevelMonsters(Game game, int nLevel, List<uint> refObjIDs, ref byte byCount)
    {
        byCount = 0;
        if (nLevel >= 110)
            nLevel = 110;
        Span<uint> found = stackalloc uint[10];
        int nFound = 0;
        foreach (KeyValuePair<int, List<uint>> pair in LevelMobs)
        {
            if (pair.Key < nLevel)
                continue;
            foreach (uint id in pair.Value)
            {
                if (nFound >= 10)
                    break;
                found[nFound++] = id;
            }
            if (nFound >= 10)
                break;
        }
        if (nFound == 0)
        {
            Diagnostics.AssertFail("CQEV_PANDORA_BOX_100LV::GetLevelMonsters: no monster of the level");
            return 0;
        }
        refObjIDs.Clear();
        for (int i = 0; i < 10 - nFound; ++i)
            refObjIDs.Add(found[nFound - 1]);
        for (int i = nFound - 1; i >= 0; --i)
            refObjIDs.Add(found[i]);
        byCount = unchecked((byte)refObjIDs.Count);
        return refObjIDs.Count;
    }

    /// <summary>
    /// sub_875A20: MOB_EVENT_PANDORA spawned in the player's world at the place with a random angle,
    /// within 20 (CGameWorldMgr::SpawnMonster, notified), body mode 2. The new object or null.
    /// </summary>
    public static NpcObject? SpawnPandoraBox(Game game, NavPlace pos, PlayerCharacter pc)
    {
        float fUnit = (float)(game.Quests.Server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * (2.0 * Math.PI) + 0.0);
        NavPlace place = new(pos.Region, pos.Position);
        if (game.RefData.FindRefObjByCodeName("MOB_EVENT_PANDORA") is not RefObjChar refObj)
            return null;
        NpcObject? box = game.SpawnMonster(place, pc.WorldID, pc.LayerID, refObj, null, null, fAngle, 20.0f, 0, out _, true);
        box?.SetBodyMode(2);
        return box;
    }

    /// <summary>
    /// vf24 (0x875BB0): the box spawned at <paramref name="place"/> (sub_875A20; none: 0); a job
    /// "E060517_PANDORA_BOX_LV100_&lt;serial&gt;" (By20 1, the local packed time, a tick every 5 s, 240
    /// ticks) with one EDA_SpawnGObj (the region of <paramref name="place"/> with the box's position;
    /// kind 0, 4 a wave, mode 1, PosMode 1, kind 7, 100, Dw270 1, the box) and the ten monsters of
    /// the player's level (slot 23) goes to CEventDaemonMgr::GenerateEventDaemon in the player's world
    /// (<see cref="ServerEvents.EventDaemonManager.GenerateEventDaemon"/>); a refused job is dropped
    /// and the box removed (life state 3): 0, else 1.
    /// </summary>
    /// <remarks>
    /// The body mode is the NPC's (SetBodyMode(2, 255, 0, 0) of the original: the mode only). The
    /// original's unused CDateTime::GetCurrent is left out. A box that is no monster (CGObjMob in the
    /// original's cast) gives the job no box: its spawner then spawns nothing.
    /// </remarks>
    public override int OnUseBox(Game game, PlayerCharacter pc, NavPlace place)
    {
        uint dwPackedTime = PackedDateTime.Pack(game.LocalNow());
        NpcObject? box = SpawnPandoraBox(game, place, pc);
        if (box == null)
            return 0;
        EventDaemonJob job = new()
        {
            Name = $"E060517_PANDORA_BOX_LV100_{DaemonSerial++}",
            By20 = 1,
            Dw24 = dwPackedTime,
            Dw28 = 5,
            Dw2C = 240,
        };
        EventDaemonSpawnData spawn = new()
        {
            Pos = new EventDaemonPos
            {
                Region = place.Region.Value,
                X = box.Place.Position.X,
                Y = box.Place.Position.Y,
                Z = box.Place.Position.Z,
            },
            PandoraBox = box as MonsterObject,
            Kind = 0,
            By19 = 4,
            Mode = 1,
            By20 = 1,
            PosMode = 1,
            By26C = 7,
            W26E = 100,
            Dw270 = 1,
        };
        byte byCount = 0;
        GetLevelMonsters(game, pc.Level, spawn.RefObjIDs, ref byCount);
        spawn.Count = byCount;
        job.Actions.Add(spawn);
        // 0x875DC7: the world of the player (the box gives only the position).
        if (game.EventDaemons.GenerateEventDaemon(job, pc.WorldID, pc.LayerID) == null)
        {
            box.SetLifeState(3);
            return 0;
        }
        return 1;
    }
}
