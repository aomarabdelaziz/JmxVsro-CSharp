using System.Globalization;
using System.Numerics;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.ServerEvents;

/// <summary>
/// CEDA_ObjSpawner (EventDaemon_Action.cpp): the monsters (kind 0: by level or from a list; with
/// <see cref="EventDaemonSpawnData.Dw270"/> 1 the pandora box of
/// <see cref="EventDaemonSpawnData.PandoraBox"/>) and the ground items (kind 1) of an
/// <see cref="EventDaemonSpawnData"/>, once per tick of the daemon.
/// </summary>
/// <remarks>
/// The original keeps the box as a raw pointer in m_dw278; the port keeps the object in
/// <see cref="EventDaemonSpawnData.PandoraBox"/> (see there). rand() is <see cref="Game.Rand"/>.
/// </remarks>
public sealed class EventDaemonObjSpawner : EventDaemonAction
{
    /// <summary>The skill the pandora box casts after each wave (CastPandoraSkill).</summary>
    public const string PandoraSkill = "MSKILL_EVENT_PANDORA_ATTACK01";
    /// <summary>The magic option of the flag 2 of an equipment spawn (SpawnEquipItem).</summary>
    public const string NotReparableOption = "MATTR_NOT_REPARABLE";
    /// <summary>The range of GetRandomPlace for the spawn and move places (50.0f).</summary>
    public const float SpawnRange = 50.0f;
    /// <summary>The highest plus of an equipment spawn (the clamp of SpawnItems).</summary>
    public const byte MaxPlus = 8;
    /// <summary>The most objects of one spawn (the clamp of m_by19).</summary>
    public const byte MaxSpawnCount = 100;

    private const string SourceFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\EventDaemon_Action.cpp";

    /// <summary>m_nLevel: the level of a mode 0 spawn with By20 (-1 before the first).</summary>
    public int Level { get; private set; } = -1;

    /// <summary>
    /// +14 m_dwSpawnIndex: the waves of a pandora box (the index into the reference list of a mode 1
    /// spawn with By20 and Dw270 1). Not cleared by <see cref="Reset"/>, as in the original.
    /// </summary>
    public uint SpawnIndex { get; private set; }

    /// <summary>GetSpawnData: the action's data as a spawn description (m_dwParam2).</summary>
    public EventDaemonSpawnData? SpawnData => Data as EventDaemonSpawnData;

    /// <summary>CEDA_ObjSpawner::vf02: both parameters cleared, the level -1; false.</summary>
    public override bool Reset()
    {
        base.Reset();
        Level = -1;
        return false;
    }

    /// <summary>CEDA_ObjSpawner::vf03 (0x60EDD0): by the kind of the spawn data (another kind asserts).</summary>
    public override void OnTick(Game game, uint dwTick, uint dwTickCount)
    {
        switch (SpawnData?.Kind)
        {
            case 0:
                SpawnMonsters(game, unchecked((int)dwTick), unchecked((int)dwTickCount));
                break;
            case 1:
                SpawnItems(game);
                break;
            default:
                Diagnostics.AssertFail("CEDA_ObjSpawner::OnTick: kind");
                break;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // The monsters

    /// <summary>
    /// CEDA_ObjSpawner::DecideMonsterToSpawn: mode 1 a reference of the list (with By20: the
    /// pandora box's wave <see cref="SpawnIndex"/>, past the list the box finishes and nothing; else
    /// the entry (tick - 1) % count; without By20 a random one); another mode a monster of a level
    /// between Count and By25 (with By20 the lowest level first, then one more per tick; else a random
    /// one) from <see cref="PickMonsterByLevel"/> (none logs "CEDA_ObjSpawner::DecideMonsterToSpawn()
    /// - can't find monster [Level: %d]"). Null for nothing to spawn.
    /// </summary>
    /// <remarks>Deviation: a mode 1 list without entries and without By20 gives null after the assert (the original divides by 0).</remarks>
    public RefObjCommon? DecideMonsterToSpawn(Game game, int nTick)
    {
        EventDaemonSpawnData spawn = SpawnData!;
        if (spawn.Mode == 1)
        {
            int nCount = spawn.Count;
            if (nCount == 0)
                Diagnostics.AssertFail("CEDA_ObjSpawner::DecideMonsterToSpawn: no reference");
            uint dwRefObjID;
            if (spawn.By20 != 0)
            {
                if (SpawnIndex >= (uint)nCount)
                {
                    FinishPandora(game);
                    return null;
                }
                dwRefObjID = spawn.Dw270 == 1 ? RefObjAt(spawn, (int)SpawnIndex) : RefObjAt(spawn, (nTick - 1) % nCount);
            }
            else
            {
                if (nCount == 0)
                    return null;
                dwRefObjID = RefObjAt(spawn, game.Rand() % nCount);
            }
            if (dwRefObjID == 0)
                return null;
            return game.RefData.FindRefObj(unchecked((int)dwRefObjID));
        }

        int nMin = spawn.Count;
        int nMax = spawn.By25;
        if (nMax < nMin)
            Diagnostics.AssertFail("CEDA_ObjSpawner::DecideMonsterToSpawn: levels");
        int nLevel;
        if (spawn.By20 != 0)
        {
            if (Level == -1)
            {
                Level = nMin;
            }
            else
            {
                if (Level < nMax)
                    nMax = Level + 1;
                Level = nMax;
            }
            nLevel = Level;
        }
        else
        {
            int nRange = nMax - nMin;
            nLevel = nRange <= 0 ? nMin : nMin + game.Rand() % nRange;
        }
        if (nLevel == -1)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::DecideMonsterToSpawn: level -1");
            return null;
        }
        RefObjCommon? refObj = PickMonsterByLevel(game, nLevel);
        if (refObj == null)
        {
            Diagnostics.Log(LogFlags.Fatal, $"CEDA_ObjSpawner::DecideMonsterToSpawn() - can't find monster [Level: {nLevel}]");
            return null;
        }
        return refObj;
    }

    // m_adwRefObj[nIndex]: the original's array of 140 IDs; an index past the list reads 0.
    private static uint RefObjAt(EventDaemonSpawnData spawn, int nIndex) =>
        nIndex >= 0 && nIndex < spawn.RefObjIDs.Count ? spawn.RefObjIDs[nIndex] : 0;

    /// <summary>
    /// CReferenceData::PickMonsterByLevel (sub_6BBDE0, RefInstanceGenerator.cpp): a random monster
    /// of the level (1 .. 140) from m_vecMonsterByLevel; null for another level or none of it.
    /// </summary>
    public static RefObjCommon? PickMonsterByLevel(Game game, int nLevel)
    {
        IReadOnlyList<IReadOnlyList<RefObjCommon>> byLevel = game.RefData.MonstersByLevel;
        if (nLevel <= 0 || nLevel > 140 || nLevel > byLevel.Count)
            return null;
        IReadOnlyList<RefObjCommon> monsters = byLevel[nLevel - 1];
        if (monsters.Count == 0)
            return null;
        return monsters[game.Rand() % monsters.Count];
    }

    /// <summary>
    /// sub_60EF40 (CEDA_ObjSpawner::GetRandomPlace): <paramref name="from"/> moved in a random
    /// direction by a distance in the outer third of <paramref name="fRange"/> (50 %), the middle
    /// third (30 %) or the inner third (20 %); true when the move from <paramref name="from"/> is
    /// free (ResolveMove 0), else the place is <paramref name="from"/> (false). The float steps of
    /// the original are kept.
    /// </summary>
    public static bool GetRandomPlace(Game game, NavPlace from, out NavPlace place, float fRange)
    {
        place = from;
        float fThird = (float)(fRange / 3.0);
        float fBase;
        int nRoll = game.Rand() % 101;
        if (nRoll < 50)
            fBase = fThird + fThird;
        else if (nRoll < 80)
            fBase = fThird;
        else
            fBase = 0.0f;
        float fRand = (float)(game.Rand() / 32767.0);
        fRand *= fThird;
        float fDist = fRand + fBase;
        float fAngle = (float)(game.Rand() / 32767.0);
        fAngle = (float)(fAngle * (2.0 * Math.PI) + 0.0);
        Game.OffsetXZ(ref place.Position, fAngle, fDist);
        NavPlace start = from;
        if (game.Map.Navigation.ResolveMove(0, 1, ref start, ref place) == NavMoveResult.None)
            return true;
        place = from;
        return false;
    }

    /// <summary>
    /// sub_60F450 (CEDA_ObjSpawner::RegisterPandora): the box takes the daemon's job name
    /// (<see cref="MonsterObject.DaemonName"/>, only a name that is there) and its dead handler
    /// (<see cref="MonsterObject.RegisterPandoraDeadHandler"/>). No box or no daemon asserts.
    /// </summary>
    public void RegisterPandora(Game game)
    {
        MonsterObject? box = SpawnData?.PandoraBox;
        if (box == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::RegisterPandora: no box");
            return;
        }
        EventDaemon? daemon = Daemon;
        if (daemon == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::RegisterPandora: no daemon");
            return;
        }
        if (daemon.JobName is { } name)
            box.DaemonName = name;
        box.RegisterPandoraDeadHandler(game);
    }

    /// <summary>
    /// sub_60F4A0 (CEDA_ObjSpawner::FinishPandora): with Dw270 1 the box takes its max HP as damage
    /// without an attacker (TakeDamage, hit kind 1) and is forgotten. No spawn data asserts.
    /// </summary>
    public void FinishPandora(Game game)
    {
        EventDaemonSpawnData? spawn = SpawnData;
        if (spawn == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::FinishPandora: no spawn data");
            return;
        }
        if (spawn.Dw270 != 1)
            return;
        MonsterObject? box = spawn.PandoraBox;
        if (box == null)
            return;
        box.TakeDamage(game, null, box.MaxHP, 0, 1);
        spawn.PandoraBox = null;
    }

    /// <summary>
    /// sub_60F4F0 (CEDA_ObjSpawner::UpdatePandoraHP): with Dw270 1 the box's HP per mille may not
    /// exceed 1000 - 1000 * tick / count (integer divisions): the excess is consumed (ConsumeHpMp,
    /// flags 4) after the HP regeneration is switched off. A box that left the game logs "Invalid
    /// Pandora (%d, %d) World(%d, %d)" (tick, count, the daemon's world and layer) and is forgotten.
    /// </summary>
    /// <remarks>
    /// The original tests the box's record (a pooled object that was released has none); here a
    /// released object has no game ID. Deviation: a box without max HP asserts and is skipped (the
    /// original divides by 0).
    /// </remarks>
    public void UpdatePandoraHP(Game game, int nTickCount, int nTick)
    {
        EventDaemonSpawnData? spawn = SpawnData;
        if (spawn == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::UpdatePandoraHP: no spawn data");
            return;
        }
        if (spawn.Dw270 != 1)
            return;
        MonsterObject? box = spawn.PandoraBox;
        if (box == null)
            return;
        if (box.GameID == 0)
        {
            EventDaemon? daemon = Daemon;
            Diagnostics.Log(LogFlags.FatalToFile,
                            $"Invalid Pandora ({nTick}, {nTickCount}) World({daemon?.WorldID ?? 0}, {daemon?.LayerID ?? 0})");
            spawn.PandoraBox = null;
            return;
        }
        int nMaxHP = box.MaxHP;
        if (nMaxHP <= 0 || nTickCount == 0)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::UpdatePandoraHP: no HP");
            return;
        }
        int nLimit = 1000 - 1000 * nTick / nTickCount;
        int nCurrent = 1000 * box.CurHP / nMaxHP;
        if (nCurrent <= nLimit)
            return;
        int nDamage = (nCurrent - nLimit) * nMaxHP / 1000;
        if (box.RegenHP)
            box.RegenHP = false;
        box.ConsumeHpMp(nDamage, 0, 4);
    }

    /// <summary>
    /// sub_60F620 (CEDA_ObjSpawner::CastPandoraSkill): the box uses
    /// <see cref="PandoraSkill"/> (CGCharSkillBlock::UseSkill); nothing without the skill or the box.
    /// </summary>
    public void CastPandoraSkill(Game game)
    {
        RefSkill? skill = game.RefData.FindSkillByCodeName(PandoraSkill);
        if (skill == null)
            return;
        EventDaemonSpawnData? spawn = SpawnData;
        if (spawn == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::CastPandoraSkill: no spawn data");
            return;
        }
        if (spawn.PandoraBox is { } box)
            game.SkillEngine.UseSkill(box, unchecked((uint)skill.ID));
    }

    /// <summary>
    /// sub_60F070 (CEDA_ObjSpawner::SpawnMonsters): a pandora box (Dw270 1; nothing without the box)
    /// registers at tick 1 and spawns nothing then; at the last tick it finishes; its HP follow the
    /// ticks (<see cref="UpdatePandoraHP"/>) and no wave comes while monsters of the last one live
    /// (By274). Then the monster of <see cref="DecideMonsterToSpawn"/> (a monster 1-1-2-1 only), By19
    /// times (clamped to 1 .. 100 and stored back) within 50 of the place (each with a random angle,
    /// CGameWorldMgr::SpawnMonster in the daemon's world, kind By26C, notified); a place that has no
    /// cell logs "invalid monster gen position is designated! [%d, %f, %f, %f]" (the move place of
    /// PosMode 0: "invalid monster move position ...") and nothing spawns. A monster of a box takes
    /// the job name and the summoned dead handler and counts in By274; with PosMode 0 each monster is
    /// sent to a random place within 50 of the move place (event 22 of its tactics). A box's wave
    /// ends with <see cref="SpawnIndex"/> + 1 and <see cref="CastPandoraSkill"/>.
    /// </summary>
    /// <remarks>
    /// Deviation: without the daemon (never after <see cref="EventDaemonAction.Init"/>) it asserts and
    /// spawns nothing (the original reads the world of a null daemon).
    /// </remarks>
    public void SpawnMonsters(Game game, int nTick, int nTickCount)
    {
        EventDaemonSpawnData spawn = SpawnData!;
        if (spawn.Kind != 0)
            Diagnostics.AssertFail("CEDA_ObjSpawner::SpawnMonsters: kind");
        if (spawn.Dw270 == 1)
        {
            if (spawn.PandoraBox == null)
                return;
            if (nTick == 1)
            {
                RegisterPandora(game);
                return;
            }
            if (nTick == nTickCount)
                FinishPandora(game);
            UpdatePandoraHP(game, nTickCount, nTick);
            if (spawn.By274 > 0)
                return;
        }

        RefObjCommon? refObj = DecideMonsterToSpawn(game, nTick);
        if (refObj == null || !RefTypeID.Is(refObj.TypeID, 1, 1, 2, 1) || refObj is not RefObjChar refChar)
            return;
        EventDaemon? daemon = Daemon;
        if (daemon == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner::SpawnMonsters: no daemon");
            return;
        }

        byte byCount = spawn.By19;
        if (byCount < 1)
            byCount = 1;
        else if (byCount >= MaxSpawnCount)
            byCount = MaxSpawnCount;
        spawn.By19 = byCount;

        NavPlace genPlace = ToPlace(spawn.Pos);
        if (!game.Map.Navigation.ResolveCell(ref genPlace))
        {
            Diagnostics.Log(LogFlags.Fatal, string.Create(CultureInfo.InvariantCulture,
                $"invalid monster gen position is designated! [{genPlace.Region.Value}, {genPlace.Position.X:F6}, {genPlace.Position.Y:F6}, {genPlace.Position.Z:F6}]"));
            return;
        }
        NavPlace movePlace = default;
        if (spawn.PosMode == 0)
        {
            movePlace = ToPlace(spawn.Pos2);
            if (!game.Map.Navigation.ResolveCell(ref movePlace))
            {
                Diagnostics.Log(LogFlags.Fatal, string.Create(CultureInfo.InvariantCulture,
                    $"invalid monster move position is designated! [{movePlace.Region.Value}, {movePlace.Position.X:F6}, {movePlace.Position.Y:F6}, {movePlace.Position.Z:F6}]"));
                return;
            }
        }

        for (int i = 0; i < spawn.By19; ++i)
        {
            float fAngle = (float)(game.Rand() / 32767.0);
            fAngle = (float)(fAngle * (2.0 * Math.PI) + 0.0);
            GetRandomPlace(game, genPlace, out NavPlace spawnPlace, SpawnRange);
            NpcObject? npc = game.SpawnMonster(spawnPlace, daemon.WorldID, daemon.LayerID, refChar, null, null, fAngle,
                                               0.0f, spawn.By26C, out _, true);
            if (spawn.Dw270 == 1)
            {
                // The original casts the object to CGObjMob (a monster 1-1-2-1 is one).
                if (npc is not MonsterObject mob)
                    continue;
                if (daemon.JobName is { } name)
                    mob.DaemonName = name;
                mob.RegisterSummonedMobDeadHandler(game);
                ++spawn.By274;
            }
            if (npc != null && spawn.PosMode == 0)
            {
                GetRandomPlace(game, movePlace, out NavPlace moveTarget, SpawnRange);
                if (npc.Tactics is { } tactics)
                    tactics.OnEvent(22, 0, 0, moveTarget);
                else
                    Diagnostics.AssertFail("CEDA_ObjSpawner::SpawnMonsters: no command source");
            }
        }
        if (spawn.Dw270 == 1)
        {
            ++SpawnIndex;
            CastPandoraSkill(game);
        }
    }

    // The GOBJ_PLACE of an ED_POS (no cell; w0A 0).
    private static NavPlace ToPlace(EventDaemonPos pos) => new(new RegionId(pos.Region), new Vector3(pos.X, pos.Y, pos.Z));

    // ---------------------------------------------------------------------------------------------
    // The items

    /// <summary>
    /// sub_60F710 (CEDA_ObjSpawner::SpawnItems): the item of Dw27C (nothing for a missing reference,
    /// a Bionic object or one that is no item); By19 clamped to 1 .. 100 and stored back. An
    /// equipment (TID2 1) gets By280 as its plus (clamped to 1 .. 8, stored back) and the flags By284
    /// (<see cref="SpawnEquipItem"/>); another item the stack W282 (clamped to 1 .. MaxStack, stored
    /// back; a MaxStack of 0 logs the CLAMP line 536 and takes 1) (<see cref="SpawnItem"/>). By19
    /// items at the place.
    /// </summary>
    public void SpawnItems(Game game)
    {
        EventDaemonSpawnData spawn = SpawnData!;
        if (spawn.Kind != 1)
            Diagnostics.AssertFail("CEDA_ObjSpawner::SpawnItems: kind");
        RefObjCommon? refObj = game.RefData.FindRefObj(unchecked((int)spawn.Dw27C));
        if (refObj == null)
            return;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0x0C)
            return;
        // The original reads the reference as a RefObjItem (an item TypeID has one).
        if (refObj is not RefObjItem refItem)
            return;
        byte byCount = spawn.By19;
        if (byCount < 1)
            byCount = 1;
        else if (byCount >= MaxSpawnCount)
            byCount = MaxSpawnCount;
        spawn.By19 = byCount;
        if ((wTypeID & 0x60) == 0x20)
        {
            byte byPlus = spawn.By280;
            if (byPlus < 1)
                byPlus = 1;
            else if (byPlus >= MaxPlus)
                byPlus = MaxPlus;
            spawn.By280 = byPlus;
            for (int i = 0; i < spawn.By19; ++i)
                SpawnEquipItem(game, spawn.Pos, refItem, spawn.By280, spawn.By284);
            return;
        }
        ushort wMaxStack = unchecked((ushort)refItem.MaxStack);
        if (wMaxStack < 1)
        {
            NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)(int)wMaxStack:F3}) value), File: {SourceFile}, Line: 536"));
            spawn.W282 = 1;
        }
        ushort wStack = spawn.W282;
        if (wStack < 1)
            wStack = 1;
        else if (wStack >= wMaxStack)
            wStack = wMaxStack;
        spawn.W282 = wStack;
        for (int i = 0; i < spawn.By19; ++i)
            SpawnItem(game, spawn.Pos, refItem, spawn.W282);
    }

    /// <summary>
    /// sub_60FC60 (CEDA_ObjSpawner::SpawnItem): a new item record of the reference (no plus,
    /// variance and magic parameters; Data the count) dropped at the place in the daemon's world
    /// (<see cref="DropAt"/>). 1, or 0 when it is not made or does not drop.
    /// </summary>
    public int SpawnItem(Game game, EventDaemonPos pos, RefObjCommon refObj, ushort wCount)
    {
        InstanceItem record = game.NewItemRecord();
        record.RefItemID = refObj.ID;
        record.OptLevel = 0;
        record.Variance = 0;
        record.MagParamNum = 0;
        record.Data = wCount;
        return DropAt(game, record, pos);
    }

    /// <summary>
    /// sub_60F8A0 (CEDA_ObjSpawner::SpawnEquipItem): an equipment record of the reference (the plus,
    /// no variance and magic parameters, the durability the reference's lower bound truncated); flag
    /// 1 rolls the variance (CInstanceItem::InitVariance), flag 2 gives MATTR_NOT_REPARABLE (level 1,
    /// its random value) as the only magic parameter (0 without the option or its level 1). Dropped at
    /// the place in the daemon's world (<see cref="DropAt"/>): 1, or 0.
    /// </summary>
    public int SpawnEquipItem(Game game, EventDaemonPos pos, RefObjItem refItem, byte byPlus, byte byFlags)
    {
        InstanceItem record = game.NewItemRecord();
        record.RefItemID = refItem.ID;
        record.OptLevel = byPlus;
        record.Variance = 0;
        record.MagParamNum = 0;
        record.Data = (int)refItem.Dur.L;
        if ((byFlags & 1) != 0)
        {
            record.ResolveRefObj(game.RefData);
            game.DropGenerator.InitVariance(record);
        }
        if ((byFlags & 2) != 0)
        {
            RefMagicOptGroupByName? group = game.RefData.MagicOpt.FindMagicOptByCodeName(NotReparableOption);
            if (group == null)
                return 0;
            RefMagicOptLevel? level = group.FindByMLevel(1);
            if (level == null)
                return 0;
            uint dwValue = level.Desc?.Random() ?? 0;
            record.SetMagParam(0, unchecked((long)(((ulong)dwValue << 32) | level.ID)));
            record.MagParamNum = 1;
        }
        return DropAt(game, record, pos);
    }

    /// <summary>
    /// The common end of SpawnItem / SpawnEquipItem: CGObjFactory::CreateItem in the daemon's world
    /// (no owner) and CGItem::DropToGround at the place (reason 6); a drop that fails removes the
    /// item from the game (0).
    /// </summary>
    /// <remarks>
    /// The record of an item that is not made is dropped (the port has no record pool to give it
    /// back to). Without the daemon (never after Init) it asserts: 0.
    /// </remarks>
    private int DropAt(Game game, InstanceItem record, EventDaemonPos pos)
    {
        EventDaemon? daemon = Daemon;
        if (daemon == null)
        {
            Diagnostics.AssertFail("CEDA_ObjSpawner: no daemon");
            return 0;
        }
        GroundItem? ground = game.CreateGroundItem(record, daemon.WorldID, daemon.LayerID, null);
        if (ground == null)
            return 0;
        if (ground.DropToGround(game, daemon.WorldID, daemon.LayerID, ToPlace(pos), PlaceReason.ItemDropByMonster) == 0)
        {
            game.RemoveObject(ground);
            return 0;
        }
        return 1;
    }
}
