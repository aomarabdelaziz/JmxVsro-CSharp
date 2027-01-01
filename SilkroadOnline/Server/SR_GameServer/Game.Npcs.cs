using System.Numerics;
using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

/// <summary>The nest of a spawn (the first two DWORDs of the _RefNest row CGameWorld::SpawnObject gets).</summary>
public readonly record struct NestKey(uint NestID, uint HiveID);

/// <summary>
/// The NPCs and monsters of the game (the characters of CGame's link +0x14C other than the
/// players): their spawn (CGameWorldMgr::SpawnMonster, CGameWorld::SpawnObject), their update and
/// their removal when they leave (life state 3).
/// </summary>
public sealed partial class Game
{
    // The characters other than the players, in the order they were made (CClassLink<CGObjChar>).
    private readonly List<NpcObject> _npcs = [];
    private readonly List<NpcObject> _leavingNpcs = [];
    // +2224 m_vecPC: every town NPC added (CGame::AddObject, sub_4117E0; never removed).
    private readonly List<NpcNpcObject> _townNpcs = [];

    // The code names whose spawns are logged (SPAWN_TRACE_NAME1 / 2).
    private const string SpawnTraceName1 = "MOB_RM_WINGTRIBEKNIGHT";
    private const string SpawnTraceName2 = "MOB_RM_TAHOMET_ROC";

    /// <summary>The unique spawn notice to the shard manager: 0x7808 {0x300C, 0x0C05, RefObjID, region, x, y, z}.</summary>
    public const ushort MsgShardNotice = 0x7808;

    private GameAI? _ai;
    private bool _aiInitialized;

    /// <summary>The NPCs and monsters in the world.</summary>
    public IReadOnlyList<NpcObject> Npcs => _npcs;

    /// <summary>
    /// CGame +0x114 m_pTownGuard: the guard that hurts a player with PK penalty points outside a
    /// battle field (CGObjPC::RegenerateHPMP) and whose hits do not put a player in combat
    /// (CGObjPC::OnAttacked). Null when it could not be made.
    /// </summary>
    public CharacterObject? TownGuard { get; private set; }

    /// <summary>The code name of the town guard's reference (Game.cpp:3527).</summary>
    public const string TownGuardCodeName = "NPC_CH_SOLDIER_EM1";

    /// <summary>
    /// The town guard of CGame's start-up (Game.cpp:3525): a record of NPC_CH_SOLDIER_EM1 with the
    /// reference's HP / MP, made by CGObjFactory::CreateNPC in world 1, layer 0, never entering a
    /// world. A guard that cannot be made is logged ("Can't instantiate town guard
    /// [NPC_CH_SOLDIER_MOVE_EM1]", the original's text) and not used.
    /// </summary>
    /// <remarks>
    /// The original links the guard into the character update (OnTownGuardCreated, m_Link); outside
    /// a world its update does nothing, so the port keeps it out of <see cref="Npcs"/>. A reference
    /// the data lack (the original reads through NULL) is the logged failure.
    /// </remarks>
    private void CreateTownGuard()
    {
        if (_services.RefData.FindRefObjByCodeName(TownGuardCodeName) is RefObjChar refChar
            && (RefTypeID.Is(refChar.TypeID, 1, 1, 2, 2) || RefTypeID.Is(refChar.TypeID, 1, 1, 2, 1)))
        {
            InstanceCOS record = new() { RefCharID = refChar.ID, HP = refChar.MaxHP, MP = refChar.MaxMP };
            record.ResolveRefObj(_services.RefData);
            uint dwGameID = ObjectIds.Allocate();
            NpcObject guard;
            bool bOK;
            if (RefTypeID.Is(refChar.TypeID, 1, 1, 2, 1))
            {
                MonsterObject monster = new(record, 0);
                guard = monster;
                bOK = monster.Initialize(Map, dwGameID, 1, 0, Skills.AutoMobRefObjID);
            }
            else
            {
                NpcNpcObject npc = new(record);
                guard = npc;
                bOK = npc.Initialize(this, Map, dwGameID, 1, 0);
            }
            if (bOK)
            {
                TownGuard = guard;
                return;
            }
            guard.Release(ObjectIds);
        }
        Diagnostics.Log(LogFlags.Fatal, "Can't instantiate town guard [NPC_CH_SOLDIER_MOVE_EM1]");
    }
    /// <summary>CGameAI (g_pGameAI): the hives, their spawns and the tactics groups.</summary>
    public GameAI AI => _ai ??= new GameAI(this);
    /// <summary>CManager_D6A9B4: the special spawn table of the nests.</summary>
    public SpecialSpawnTable SpecialSpawns { get; } = new();
    /// <summary>The reference data of the game.</summary>
    public ReferenceData RefData => _services.RefData;
    /// <summary>The game configuration (server.cfg).</summary>
    public GameConfig Config => _services.Config;

    /// <summary>
    /// GameAI_Initialize (CGame::LoadInitialResources): the AI (<see cref="GameAI.Initialize"/>; the
    /// NPC nests spawn), then every new layer gets the hive slots. False when a hive fails to start.
    /// </summary>
    internal bool InitializeAI()
    {
        Worlds.SetLayerInitializer(AI.CreateInstanceHiveSlots);
        if (!AI.Initialize())
            return false;
        _aiInitialized = true;
        return true;
    }

    /// <summary>
    /// CGameWorldMgr::SpawnMonster (sub_5F6EB0) for a nest or an event: the place moved by a random
    /// offset within <paramref name="fRadius"/> (kept on an online region of the world), both
    /// places resolved (without a nest), the move from the place to the new one (a refused move
    /// keeps the place for a monster with a class, else nothing spawns; a collision sets
    /// <paramref name="bCollided"/> and nothing spawns), then the world makes the object
    /// (<see cref="SpawnObject"/>). A unique monster's spawn goes to the shard manager when
    /// <paramref name="bNotify"/> is set. A COS (with its owner and data) skips the cell check.
    /// </summary>
    public NpcObject? SpawnMonster(NavPlace place, ushort wWorldID, ushort wLayerID, RefObjChar refChar, NestKey? nest,
                                   RefTactics? tactics, float fAngle, float fRadius, byte byKind, out bool bCollided, bool bNotify,
                                   PlayerCharacter? owner = null, CosData? data = null,
                                   InstanceChar? siegeRecord = null, float fTacticsRange = 0f)
    {
        bCollided = false;
        GameMap map = Map;
        NavPlace target = place;
        RandomOffset(ref target.Position, fRadius, ref target.Region, 0f);
        FitPlace(ref target, wWorldID, false, place);
        if (target.Region.Value == 0)
            Diagnostics.AssertFail("CGameWorldMgr::SpawnMonster: no region");
        if (owner == null && nest == null && (!map.Navigation.ResolveCell(ref place) || !map.Navigation.ResolveCell(ref target)))
            return null;
        bool bTraced = IsSpawnTraced(refChar.CodeName128);
        if (bTraced)
            Diagnostics.Log(0x3000000, $"SpawnNPC Skill Engaged [{refChar.CodeName128}]");
        NavPlace from = place;
        NavMoveResult move = map.Navigation.ResolveMove(0, 1, ref from, ref target);
        if ((move & NavMoveResult.Refused) != 0)
        {
            if ((byKind & 0x0F) == 0 && !InstanceRecordUtil.IsCOSTypeID4_3or4(refChar.TypeID))
            {
                if (bTraced)
                    Diagnostics.Log(0x3000000, $"Invalid Region at SpanwatNPC [{refChar.CodeName128}]");
                return null;
            }
            target = place;
        }
        if ((move & NavMoveResult.Collided) != 0)
        {
            bCollided = true;
            return null;
        }
        GameWorld? world = Worlds.FindWorld(wWorldID);
        if (world == null)
        {
            Diagnostics.AssertFail("CGameWorldMgr::SpawnMonster: no world " + wWorldID);
            return null;
        }
        NpcObject? obj = SpawnObject(wWorldID, wLayerID, refChar, nest, tactics, target, fAngle, byKind, owner, data,
                                     siegeRecord, fTacticsRange);
        if (obj is MonsterObject { Class: MonsterClass.Unique } && bNotify)
        {
            Msg msg = new(MsgShardNotice);
            msg.WriteUInt16(0x300C).WriteUInt16(0x0C05).WriteUInt32(unchecked((uint)refChar.ID))
               .WriteUInt16(obj.Place.Region.Value)
               .WriteSingle(obj.Place.Position.X).WriteSingle(obj.Place.Position.Y).WriteSingle(obj.Place.Position.Z);
            ShardManagerSender(msg);
        }
        if (bTraced)
            Diagnostics.Log(0x3000000, $"SpawnNPC Skill Done [{refChar.CodeName128}]");
        return obj;
    }

    // The original compares the first name with IsSameName and both with Util_StrCmpNoCase: both no case.
    private static bool IsSpawnTraced(string code) =>
        string.Equals(code, SpawnTraceName1, StringComparison.OrdinalIgnoreCase)
        || string.Equals(code, SpawnTraceName2, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// CGameWorld::SpawnObject (vf06): the kind narrowed by the reference's level
    /// (<see cref="SpawnKind.Narrow"/>); without a tactics the reference's one
    /// (<see cref="GameAI.FindForRef"/>, "::SpwanNPCAt() can't find tactics!!" without one); a record
    /// made for the object (HP / MP of the reference, a monster's scaled by
    /// <see cref="SpawnKind.GetFactor"/>); the object of the TypeID made, initialised and indexed; the
    /// nest of the key (<see cref="GameAI.FindNest"/>, asserted without one); a monster of a nest
    /// keeps its hive; the object enters the world at the place (reason 1), keeps its tactics and
    /// nest, and joins the update. Null when anything fails (the object is removed).
    /// </summary>
    /// <remarks>
    /// The tactics is made per object (the pool and CanAllocTactics of the original are not kept,
    /// see <see cref="AttachTactics"/>). A siege object or structure (TypeID 1-2-4 / 1-2-5,
    /// CreateSpawnObject2 / CreateSpawnObject) is made from its <paramref name="siegeRecord"/>
    /// (<see cref="SpawnSiegeObject"/>; asserted without one), its tactics with
    /// <paramref name="fTacticsRange"/>. A COS (TypeID 1-2-3) is made from the
    /// <paramref name="data"/> of its <paramref name="owner"/> (<see cref="SpawnCos"/>).
    /// </remarks>
    public NpcObject? SpawnObject(ushort wWorldID, ushort wLayerID, RefObjChar refChar, NestKey? nest, RefTactics? tactics,
                                  NavPlace place, float fAngle, byte byKind, PlayerCharacter? owner = null, CosData? data = null,
                                  InstanceChar? siegeRecord = null, float fTacticsRange = 0f)
    {
        if (place.Cell == null)
        {
            Diagnostics.AssertFail("CGameWorld::SpawnObject: no cell");
            return null;
        }
        byKind = SpawnKind.Narrow(byKind, refChar.Lvl);
        if (tactics == null)
        {
            tactics = AI.FindForRef(refChar, (byKind & 0x0F) != 0);
            if (tactics == null)
            {
                Diagnostics.Log(0x1000000, $"::SpwanNPCAt() can't find tactics!! [CodeName: {refChar.CodeName128}]");
                return null;
            }
        }

        ushort wTypeID = refChar.TypeID;
        if (RefTypeID.Is(wTypeID, 1, 1, 2, 3))
            return SpawnCos(wWorldID, wLayerID, refChar, tactics, place, fAngle, owner, data);
        if (RefTypeID.Is(wTypeID, 1, 1, 2, 5) || RefTypeID.Is(wTypeID, 1, 1, 2, 4))
            return SpawnSiegeObject(wWorldID, wLayerID, refChar, tactics, place, fAngle, siegeRecord, fTacticsRange);
        bool bMonster = RefTypeID.Is(wTypeID, 1, 1, 2, 1);
        if (!bMonster && !RefTypeID.Is(wTypeID, 1, 1, 2, 2))
        {
            Diagnostics.AssertFail("CGameWorld::SpawnObject: not a monster, NPC, COS or siege object: " + refChar.CodeName128);
            return null;
        }
        float fFactor = bMonster ? (float)SpawnKind.GetFactor(byKind) : 1f;
        InstanceCOS record = new()
        {
            RefCharID = refChar.ID,
            HP = (int)(long)(unchecked((uint)refChar.MaxHP) * (double)fFactor),
            MP = (int)(long)(unchecked((uint)refChar.MaxMP) * (double)fFactor),
        };
        record.ResolveRefObj(_services.RefData);

        // CGObjFactory::CreateItem: the object of the TypeID, a game ID, the initialisation, the index.
        NpcObject obj = bMonster ? new MonsterObject(record, byKind) : new NpcNpcObject(record);
        uint dwGameID = ObjectIds.Allocate();
        // CGObjChar::Initialize's CreateInventory: a monster's drops.
        bool bOK = obj is MonsterObject monster
            ? monster.Initialize(Map, dwGameID, wWorldID, wLayerID, Skills.AutoMobRefObjID) && monster.InitWorldTimer(this) && monster.CreateInventory(this)
            : ((NpcNpcObject)obj).Initialize(this, Map, dwGameID, wWorldID, wLayerID);
        if (!bOK)
        {
            obj.Release(ObjectIds);
            return null;
        }
        if (obj is NpcNpcObject townNpc)
            _townNpcs.Add(townNpc);
        _objects.TryAdd(dwGameID, obj);

        Nest? pNest = null;
        if (nest is { } key)
        {
            pNest = AI.FindNest(wWorldID, key.HiveID, key.NestID);
            if (pNest == null)
            {
                Diagnostics.AssertFail("CGameWorld::SpawnObject: no nest " + key.NestID);
                RemoveObject(obj);
                return null;
            }
            if (obj is MonsterObject mob)
                mob.HiveID = key.HiveID;
        }
        if (!obj.EnterWorld(wWorldID, wLayerID, place, place, fAngle, 1))
        {
            RemoveObject(obj);
            return null;
        }
        // AllocTactics, CTactics::Init and SetCmdSource (Start): the tactics of the object.
        obj.TacticsRef = tactics;
        if (!AttachTactics(obj, pNest, tactics, place))
        {
            RemoveObject(obj);
            return null;
        }
        // CGObjChar::OnTownGuardCreated: the character joins the update.
        _npcs.Add(obj);
        return obj;
    }

    /// <summary>
    /// The COS path of CGameWorld::SpawnObject: the record of the data (without data a new one with
    /// the reference's HP / MP), the owner's game ID in the data, CGObjFactory::CreateNPC by the
    /// TypeID (a pet by <see cref="PetObject.Create"/>; else by the TypeID4: 2 <see cref="CartObject"/>,
    /// 5 <see cref="MercenaryObject"/>, 6 <see cref="CapturedCosObject"/>, 7 <see cref="FollowerCosObject"/>,
    /// 8 <see cref="AssaulterCosObject"/>, any other a <see cref="CosObject"/>;
    /// <see cref="CosObject.Initialize"/>), the world entry, the tactics and the update. The record
    /// of a failed COS stays with its data.
    /// </summary>
    private CosObject? SpawnCos(ushort wWorldID, ushort wLayerID, RefObjChar refChar, RefTactics tactics, NavPlace place,
                                float fAngle, PlayerCharacter? owner, CosData? data)
    {
        if (data == null)
        {
            InstanceCOS local = new()
            {
                RefCharID = refChar.ID,
                HP = (int)(long)unchecked((uint)refChar.MaxHP),
                MP = (int)(long)unchecked((uint)refChar.MaxMP),
            };
            local.ResolveRefObj(_services.RefData);
            data = new CosData(local);
        }
        if (owner != null)
            data.OwnerGameID = owner.GameID;
        CosObject cos = PetObject.Create(refChar.TypeID, data.Record) ?? ((refChar.TypeID >> 11) & 0x1F) switch
        {
            2 => new CartObject(data.Record),
            5 => new MercenaryObject(data.Record),
            6 => new CapturedCosObject(data.Record),
            7 => new FollowerCosObject(data.Record),
            8 => new AssaulterCosObject(data.Record),
            _ => new CosObject(data.Record),
        };
        uint dwGameID = ObjectIds.Allocate();
        if (!cos.Initialize(this, Map, dwGameID, wWorldID, wLayerID, data))
        {
            cos.Release(ObjectIds);
            return null;
        }
        _objects.TryAdd(dwGameID, cos);
        if (!cos.EnterWorld(wWorldID, wLayerID, place, place, fAngle, 1))
        {
            RemoveObject(cos);
            return null;
        }
        cos.TacticsRef = tactics;
        if (!AttachTactics(cos, null, tactics, place))
        {
            RemoveObject(cos);
            return null;
        }
        // CGObjCOS::OnTownGuardCreated: the COS joins the update and takes the owner's body mode 3 / 4 (a hidden GM's pets hide too).
        _npcs.Add(cos);
        cos.OnCreated();
        return cos;
    }

    /// <summary>
    /// The NPC part of sub_413B30 (CGame::UpdateObjects): the commands of every NPC's tactics are
    /// pumped (<see cref="PumpNpcCommands"/>), then every NPC updates; one that leaves (life state 3)
    /// is unlinked (CGObjChar::OnRemoveRequested), its tactics destroyed, and removed.
    /// </summary>
    /// <remarks>
    /// The original pumps every character (the players' too) before it updates any; here the NPCs
    /// are pumped after the players' update.
    /// </remarks>
    internal void UpdateNpcs(float fElapsed)
    {
        // The queues are only looked at when a tactics queued something since the last pass. One queued
        // during the pass for an NPC already pumped is taken in the next one.
        if (AI.CommandsPending)
        {
            AI.CommandsPending = false;
            foreach (NpcObject npc in _npcs)
                PumpNpcCommands(npc);
        }
        foreach (NpcObject npc in _npcs)
        {
            npc.Update(fElapsed, this);
            if (npc.LifeState == 3)
                _leavingNpcs.Add(npc);
        }
        if (_leavingNpcs.Count == 0)
            return;
        foreach (NpcObject npc in _leavingNpcs)
        {
            _npcs.Remove(npc);
            // CGObjChar::OnRemoveRequested: a monster with a partner is unlinked.
            if (npc is MonsterObject { HasLinkedMob: true } mob)
                mob.UnlinkMob();
            if (npc.Tactics is { } source)
            {
                // CTactics::Destroy: Reset (the nest released), then the AI deletes it.
                npc.Tactics = null;
                source.Destroy();
            }
            ReleaseNest(npc);
            RemoveObject(npc);
        }
        _leavingNpcs.Clear();
    }

    /// <summary>
    /// CTactics::ReleaseNest (with the tactics' release when the object goes): the nest is told the
    /// object left it (<see cref="Nest.OnLeave"/>) and the object keeps no nest.
    /// </summary>
    internal static bool ReleaseNest(NpcObject npc)
    {
        bool bResult = npc.Nest?.OnLeave(npc) ?? false;
        npc.Nest = null;
        return bResult;
    }

    /// <summary>
    /// CMap::RandomOffset: a place at a random distance (70 % in the outer third, 20 % in the middle
    /// third, 10 % in the inner third of the radius, at least <paramref name="fMin"/>) in a random
    /// direction; a radius of 1 at least, none below 0.000001.
    /// </summary>
    public static void RandomOffset(ref Vector3 position, float fRadius, ref RegionId region, float fMin)
    {
        if (!(fRadius > 0.000001f))
            return;
        if (fRadius <= 1f)
            fRadius = 1f;
        float fThird = (float)(fRadius / 3.0);
        int nRoll = Random.Shared.Next(0x8000) % 101;
        float fBase = nRoll < 70 ? fThird + fThird : nRoll >= 90 ? 0f : fThird;
        float fRand = (float)(Random.Shared.Next(0x8000) / 32767.0) * fThird;
        float fDist = fRand + fBase;
        if (fMin > fDist)
            fDist = fMin;
        float fAngle = (float)(Random.Shared.Next(0x8000) / 32767.0);
        fAngle = (float)(fAngle * (2.0 * Math.PI) + 0.0);
        OffsetXZ(ref position, fAngle, fDist);
        RegionId.Normalize(ref position, ref region);
    }

    /// <summary>GameMath_OffsetXZ: the position moved by the distance in the direction (cos / sin rounded to float first).</summary>
    public static void OffsetXZ(ref Vector3 position, float fAngle, float fDistance)
    {
        float fCos = (float)Math.Cos(fAngle);
        float fSin = (float)Math.Sin(fAngle);
        position.X = (float)(fCos * (double)fDistance + position.X);
        position.Z = (float)(fSin * (double)fDistance + position.Z);
    }

    /// <summary>
    /// CMap::FitPlace: <paramref name="place2"/> is kept on an online region of the world (its
    /// server is up): across the dungeon bit, or offline with <paramref name="bKeep"/>, it becomes
    /// <paramref name="place"/>; else the eight directions at the distance between the two places
    /// are tried from it, and <paramref name="place"/> (asserted) when none is online.
    /// </summary>
    public void FitPlace(ref NavPlace place2, ushort wWorldID, bool bKeep, NavPlace place)
    {
        if (Worlds.FindWorld(wWorldID) == null)
        {
            Diagnostics.AssertFail("CMap::FitPlace: no world " + wWorldID);
            return;
        }
        if (!IsRegionOnline(wWorldID, place.Region))
            Diagnostics.AssertFail("CMap::FitPlace: the place's region is not online");
        if (((place2.Region.Value ^ place.Region.Value) & 0x8000) != 0)
        {
            place2 = place;
            return;
        }
        if (IsRegionOnline(wWorldID, place2.Region))
            return;
        if (bKeep)
        {
            place2 = place;
            return;
        }
        float fDist = RegionId.OffsetXZ(place.Position, place.Region, place2.Position, place2.Region).Length();
        for (int i = 0; i < 8; ++i)
        {
            float fAngle = (float)(i * (Math.PI / 4));
            NavPlace test = place2;
            OffsetXZ(ref test.Position, fAngle, fDist);
            RegionId.Normalize(ref test.Position, ref test.Region);
            if (IsRegionOnline(wWorldID, test.Region))
            {
                place2 = test;
                return;
            }
        }
        place2 = place;
        Diagnostics.AssertFail("CMap::FitPlace: no online region around");
    }

    // RegionData_IsOnline: the region of the world exists and its server is up (+0x0C).
    private bool IsRegionOnline(ushort wWorldID, RegionId region) => Map.FindRegion(wWorldID, region.Value)?.CanEnterFlag == true;
}
