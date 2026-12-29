using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai;

/// <summary>
/// AI::CNest (AINest.cpp): one _RefNest row of a hive in a game world: its place, its reference
/// tactics and the monster or NPC it spawns.
/// </summary>
/// <remarks>
/// The original's slots 2 and 3 (ReturnConst_1) and the cell's slot 2 call in Init (its result
/// unused) do nothing and are not ported.
/// </remarks>
public sealed class Nest
{
    // The float π / 180 widened to double (EngineAngle::RadiansPerDegree) and 2π (EngineAngle::TwoPi).
    private const double RadiansPerDegree = (double)(float)(Math.PI / 180.0);
    private const double TwoPi = 2.0 * Math.PI;

    private readonly GameAI _ai;
    private NavPlace _place;

    internal Nest(GameAI ai, Hive hive, RefNest refNest, int nIndex)
    {
        _ai = ai;
        Hive = hive;
        Ref = refNest;
        Index = nIndex;
    }

    /// <summary>m_pHive.</summary>
    public Hive Hive { get; }
    /// <summary>m_pRef.</summary>
    public RefNest Ref { get; }
    /// <summary>m_pTacticsRef: the reference tactics of the row.</summary>
    public RefTactics? TacticsRef { get; private set; }
    /// <summary>m_pRefObj: the monster or NPC of the tactics.</summary>
    public RefObjChar? RefObj { get; private set; }
    /// <summary>m_Place: the place of the row (its cell resolved).</summary>
    public NavPlace Place => _place;
    /// <summary>m_dwIndex: the slot of the hive's nest slots.</summary>
    public int Index { get; }
    /// <summary>
    /// m_dw30: 1 after a monster of it died (AIState.cpp, with the AI states): the next spawn may be a
    /// party monster (kind 0x10).
    /// </summary>
    public uint UniqueChance;

    /// <summary>
    /// vf01 (0x5604B0): the rows of the tactics and of its monster (<see cref="LoadRefs"/>), the place
    /// of the row, valid on the navigation data. False when a row is missing or the place is not valid.
    /// </summary>
    internal bool Init()
    {
        if (!LoadRefs())
            return false;
        _place = new NavPlace
        {
            Region = new RegionId(Ref.RegionDBID),
            Position = new System.Numerics.Vector3(Ref.LocalPosX, Ref.LocalPosY, Ref.LocalPosZ),
        };
        if (!_ai.Game.Map.Navigation.ResolveCell(ref _place))
            return false;
        UniqueChance = 0;
        return true;
    }

    /// <summary>
    /// sub_560570: the reference tactics of the row and its monster. False (logged) for a missing
    /// tactics or one without a monster, false (asserted) for a missing monster (a reference that is
    /// not a character counts as missing).
    /// </summary>
    private bool LoadRefs()
    {
        ReferenceData refData = _ai.Game.RefData;
        uint dwTacticsID = Ref.TacticsID;
        RefTactics? tactics = refData.Tactics.GetValueOrDefault(dwTacticsID);
        if (tactics == null || tactics.Dw04 == 0)
        {
            Diagnostics.Log(0x1000000, $"Invalid Object Hatching Nest checked!! NESTID[{(int)Ref.NestID}] Hatching TacticsID[{(int)dwTacticsID}]");
            return false;
        }
        TacticsRef = tactics;
        RefObj = refData.FindRefObj(unchecked((int)tactics.Dw04)) as RefObjChar;
        if (RefObj == null)
        {
            Diagnostics.AssertFail("CNest::LoadRefs: no monster " + tactics.Dw04);
            return false;
        }
        return true;
    }

    /// <summary>
    /// sub_5606C0 (CAIHive::Start): an NPC nest (TID 1 / 2 / 2) spawns its NPC in layer 0 of the
    /// world at once (false when that failed); other nests answer 0xFF (true). A missing world asserts.
    /// </summary>
    internal bool Start(ushort wWorldID)
    {
        if (RefObj == null || !RefTypeID.Is(RefObj.TypeID, 1, 1, 2, 2))
            return true;
        GameWorld? world = _ai.Game.Worlds.FindWorld(wWorldID);
        if (world == null)
        {
            Diagnostics.AssertFail("CNest::Start: no world " + wWorldID);
            return true;
        }
        GameWorldLayer? layer = world.GetLayer(0);
        if (layer == null)
        {
            Diagnostics.AssertFail("CNest::Start: no layer 0");
            return false;
        }
        NestSlot slot = layer.HiveSlots[Hive.Index].Nests[Index];
        return Spawn(wWorldID, 0, slot) != 0;
    }

    /// <summary>
    /// sub_5607B0: spawns a monster of the nest. Its kind: a monster's Rarity 1 / 3 / 4 / 5 / 6 / 7 / 8
    /// is kept; else a party monster (0x10) by chance after a death of one of the nest, a champion or
    /// giant of the tactics' +8C by ChampionGenPercentage (giant at GiantMonster_SpawnRatio). A
    /// unique monster faces InitialDir, other monsters a random direction, an NPC InitialDir. In a
    /// world players can return to, an entry of the special spawn table may replace it by weight.
    /// The game ID of the spawn, 0 when it failed (a collision halves the slot's delay).
    /// </summary>
    public uint Spawn(ushort wWorldID, ushort wLayerID, NestSlot? slot)
    {
        Game game = _ai.Game;
        if (RefObj == null || TacticsRef == null)
        {
            Diagnostics.AssertFail("CNest::Spawn: no reference");
            return 0;
        }
        if (game.Worlds.FindWorld(wWorldID) is { IsNoSpawnOverMaxLevel: true } && RefObj.Lvl > 110)
            return 0;
        if (_place.Region.Value == 0)
            Diagnostics.AssertFail("CNest::Spawn: no region");

        RefObjChar refObj = RefObj;
        ushort wTypeID = refObj.TypeID;
        RefTactics? tactics = TacticsRef;
        byte byKind = 0;
        bool bMob = RefTypeID.Is(wTypeID, 1, 1, 2, 1);
        if (bMob)
        {
            byte byRarity = refObj.Rarity;
            switch (byRarity)
            {
                case 1:
                case 3:
                case 4:
                case 5:
                case 6:
                case 7:
                case 8:
                    byKind = byRarity;
                    break;
                default:
                    if (UniqueChance == 1 && Rand() % 101 < 50 && !RefTypeID.Is(wTypeID, 1, 1, 2, 1, 4))
                        byKind = 0x10;
                    if (TacticsRef.Dw8C != 0 && Rand() % 101 < unchecked((int)Ref.ChampionGenPercentage))
                    {
                        if (Rand() % 101 > game.Config.GiantMonsterSpawnRatio)
                            byKind = (byte)((byKind & 0xF1) | 1);
                        else
                            byKind = (byte)((byKind & 0xF4) | 4);
                        tactics = game.RefData.Tactics.GetValueOrDefault(TacticsRef.Dw8C);
                        if (tactics == null)
                        {
                            Diagnostics.AssertFail("CNest::Spawn: no champion tactics " + TacticsRef.Dw8C);
                            byKind &= 0xF0;
                            tactics = TacticsRef;
                        }
                    }
                    break;
            }
        }

        float fAngle;
        if (bMob && refObj.Rarity != 3)
        {
            float fRandom = (float)(Rand() / 32767.0);
            fAngle = (float)(fRandom * TwoPi + 0.0);
        }
        else
        {
            fAngle = (float)(Ref.InitialDir / 65535.0 * 360.0 * RadiansPerDegree);
        }

        // A special monster of the spawn table by weight (the random number is drawn either way).
        SpecialSpawnTable table = game.SpecialSpawns;
        float fRandomPick = (float)(Rand() / 32767.0);
        float fTarget = (float)(table.GetTotalWeight() * (double)fRandomPick + 0.0);
        float fSum = 0f;
        if (game.Worlds.CanReturnTo(wWorldID))
        {
            foreach (SpecialSpawnEntry entry in table.Entries)
            {
                if (entry.Enabled != 1 || entry.Dw08 != 1 || (uint)(byKind & 0x0F) != entry.Kind)
                    continue;
                fSum += entry.Weight;
                if (fSum < fTarget)
                    continue;
                byKind = (byte)((byKind & 0xF0) | (entry.NewKind & 0x0F));
                RefObjChar? special = game.RefData.FindRefObj(unchecked((int)entry.RefObjID)) as RefObjChar;
                if (special == null)
                {
                    Diagnostics.Log(0x2000001, $"pRefSpawnChar == REFDATA_MGR.GetRefObj({(int)entry.RefObjID})");
                    Diagnostics.AssertFail("CNest::Spawn: special spawn");
                    special = RefObj;
                }
                refObj = special;
                tactics = null;
                break;
            }
        }

        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CNest::Spawn: world 0xFFFF");
        bool bNotify = game.Worlds.FindWorld(wWorldID) is not { IsUniqueSpawnMsgControlled: true };
        NpcObject? spawned = game.SpawnMonster(_place, wWorldID, wLayerID, refObj, new NestKey(Ref.NestID, Ref.HiveID), tactics,
                                               fAngle, unchecked((int)Ref.GenerateRadius), byKind, out bool bCollided, bNotify);
        if (spawned == null)
        {
            if (bCollided && slot != null)
                slot.OnSpawnFailed(_ai.Tick);
            return 0;
        }
        if (slot == null)
        {
            Diagnostics.AssertFail("CNest::Spawn: no slot");
            return spawned.GameID;
        }
        slot.IncCount();
        slot.LastTime = _ai.Tick;
        BindSlot(slot);
        if ((byKind & 0xF0) == 0x10)
            UniqueChance = 0;
        return spawned.GameID;
    }

    /// <summary>
    /// vf04 (0x560D00; CTactics::ReleaseNest): a monster of the nest left it. An NPC (TID 1 / 2 / 2)
    /// changes nothing; else the slot of the owner's layer counts one less (a full slot restarts its
    /// time first) and the hive is told. False (asserted) when the owner has no layer.
    /// </summary>
    public bool OnLeave(NpcObject owner)
    {
        if (owner is NpcNpcObject)
            return true;
        GameWorldLayer? layer = owner.Layer;
        if (layer == null)
        {
            Diagnostics.AssertFail("CNest::OnLeave: no layer");
            return false;
        }
        HiveSlot hiveSlot = layer.HiveSlots[Hive.Index];
        NestSlot slot = hiveSlot.Nests[Index];
        if (slot.Count == Ref.MaxTotalCount)
            slot.LastTime = _ai.Tick;
        Hive.OnNestLeave(hiveSlot);
        slot.DecCount();
        return true;
    }

    /// <summary>sub_560E40: a new random delay of the slot (DelayTimeMin .. DelayTimeMax).</summary>
    public uint BindSlot(NestSlot slot) => slot.SetDelay(Ref.DelayTimeMin, Ref.DelayTimeMax);

    /// <summary>sub_560E50: the slot restarts now with a new delay.</summary>
    public uint RestartSlot(NestSlot slot)
    {
        slot.LastTime = _ai.Tick;
        return BindSlot(slot);
    }

    /// <summary>sub_560E70: the slot's rate and a new delay.</summary>
    public uint SetSlotRate(NestSlot slot, float fRate)
    {
        slot.Rate = fRate;
        return BindSlot(slot);
    }

    /// <summary>
    /// sub_560E90: the players at the nest's place in the layer; 0 without a region of the world
    /// ("Nest Region is invalid!!!", asserted and logged once).
    /// </summary>
    public int GetPCCount(ushort wWorldID, ushort wLayerID)
    {
        Region? region = _ai.Game.Map.FindRegion(wWorldID, Ref.RegionDBID);
        if (region == null)
        {
            if (!_ai.NestRegionLogged)
            {
                Diagnostics.AssertFail("CNest::GetPCCount: no region");
                Diagnostics.Log(0x2000001, $"Nest Region is invalid!!! NestID[{(int)Ref.NestID}] NestRegionID[{Ref.RegionDBID}]");
                _ai.NestRegionLogged = true;
            }
            return 0;
        }
        NavPlace place = new()
        {
            Region = new RegionId(Ref.RegionDBID),
            Position = new System.Numerics.Vector3(Ref.LocalPosX, Ref.LocalPosY, Ref.LocalPosZ),
        };
        return region.GetPlayerCountAt(wLayerID, place);
    }

    // rand() of the MSVC runtime: 0 .. 32767.
    private static int Rand() => Random.Shared.Next(0x8000);
}
