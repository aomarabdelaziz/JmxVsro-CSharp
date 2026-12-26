using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai;

/// <summary>
/// AI::CAIHive (AIHive.cpp): the nests of a _RefHive row in a game world and their spawn passes.
/// Its state per layer is the <see cref="HiveSlot"/> of its <see cref="Index"/>.
/// </summary>
/// <remarks>
/// The original binds the spawn step through a member pointer table (+08 / +0C); the port picks it
/// with <see cref="OverwriteMax"/>. Within 1 s of the last step the original calls slot 2 of every
/// nest (ReturnConst_1): nothing to port.
/// </remarks>
public sealed class Hive
{
    private readonly GameAI _ai;
    private readonly SortedDictionary<uint, Nest> _nestMap = [];
    private readonly List<Nest> _nests = [];

    internal Hive(GameAI ai, RefHive refHive)
    {
        _ai = ai;
        Ref = refHive;
    }

    /// <summary>m_pRef.</summary>
    public RefHive Ref { get; }
    /// <summary>m_mapNest: by NestID.</summary>
    public IReadOnlyDictionary<uint, Nest> NestMap => _nestMap;
    /// <summary>m_vecNest: the nests of the map, in its order.</summary>
    public IReadOnlyList<Nest> Nests => _nests;
    /// <summary>m_dwMaxCount: the MaxTotalCount of the nests (per player for KeepMonsterCountType 1).</summary>
    public uint MaxCount { get; private set; }
    /// <summary>m_bOverwriteMax: the reference's OverwriteMaxTotalCount is set.</summary>
    public bool OverwriteMax { get; private set; }
    /// <summary>m_dwIndex: the hive's slot in the layers.</summary>
    public int Index { get; private set; }

    /// <summary>
    /// sub_55E5B0: the nests of the reference in the world; the hive is slot <paramref name="nIndex"/>
    /// of the layers. False for a reference <see cref="SetRef"/> refuses or without a nest.
    /// </summary>
    internal bool Init(ushort wWorldID, int nIndex)
    {
        if (!SetRef())
            return false;
        Index = nIndex;
        MaxCount = 0;
        int nNestIndex = 0;
        foreach (uint dwNestID in Ref.NestIDs)
        {
            RefNest? refNest = _ai.Game.RefData.Nests.GetValueOrDefault(dwNestID);
            if (refNest == null || refNest.HiveID != Ref.HiveID)
                Diagnostics.AssertFail("CAIHive::Init nest " + dwNestID);
            if (CreateNest(refNest, wWorldID, nNestIndex) == 0)
            {
                MaxCount = unchecked(MaxCount + refNest!.MaxTotalCount);
                ++nNestIndex;
            }
        }
        if (Ref.KeepMonsterCountType == 1)
            MaxCount = unchecked((uint)(long)(MaxCount / (double)Ref.MonsterCountPerPC));
        if (_nestMap.Count == 0)
            return false;
        _nests.AddRange(_nestMap.Values);
        OverwriteMax = Ref.OverwriteMaxTotalCount != 0;
        return true;
    }

    /// <summary>
    /// sub_55E770: false for KeepMonsterCountType 1 with MonsterCountPerPC 0 or a type from 2 on
    /// (asserted). The shared row's SpawnSpeed is clamped to its MaxIncrease (asserted), as in the original.
    /// </summary>
    private bool SetRef()
    {
        byte byType = Ref.KeepMonsterCountType;
        if (byType == 1 && Ref.MonsterCountPerPC == 0.0)
            return false;
        if (byType >= 2)
        {
            Diagnostics.AssertFail("CAIHive::SetRef KeepMonsterCountType " + byType);
            return false;
        }
        if (Ref.SpawnSpeed > Ref.MaxIncrease)
        {
            Diagnostics.AssertFail("CAIHive::SetRef SpawnSpeed");
            Ref.ClampSpawnSpeed();
        }
        return true;
    }

    /// <summary>
    /// sub_55E7C0: a nest of the row in the region of the world goes to the map. 0; 1 without a row
    /// (asserted); 2 when the region does not exist or its server is down; 3 when the nest refused.
    /// </summary>
    private int CreateNest(RefNest? refNest, ushort wWorldID, int nIndex)
    {
        if (refNest == null)
        {
            Diagnostics.AssertFail("CAIHive::CreateNest");
            return 1;
        }
        if (_ai.Game.Map.FindRegion(wWorldID, refNest.RegionDBID) is not { CanEnterFlag: true })
            return 2;
        Nest nest = new(_ai, this, refNest, nIndex);
        if (!nest.Init())
            return 3;
        _nestMap.TryAdd(refNest.NestID, nest);
        return 0;
    }

    /// <summary>
    /// sub_55E910: the spawn pass of the hive in one layer: nothing within 1 s of the last step, else
    /// the step (<see cref="SpawnNests"/>, or <see cref="SpawnNestsOverwrite"/> with OverwriteMaxTotalCount).
    /// </summary>
    public void Update(HiveSlot slot, ushort wWorldID, ushort wLayerID)
    {
        if (unchecked(_ai.Tick - slot.LastStep) < 1000)
            return;
        if (OverwriteMax)
            SpawnNestsOverwrite(wWorldID, wLayerID, slot);
        else
            SpawnNests(wWorldID, wLayerID, slot);
    }

    /// <summary>sub_55E9B0: the MaxTotalCount of the nests of the map.</summary>
    public uint GetNestMaxTotalCount()
    {
        uint dwTotal = 0;
        foreach (Nest nest in _nestMap.Values)
            dwTotal = unchecked(dwTotal + nest.Ref.MaxTotalCount);
        return dwTotal;
    }

    /// <summary>sub_55EA20: Start of every nest; false when one fails.</summary>
    internal bool Start(ushort wWorldID)
    {
        foreach (Nest nest in _nests)
        {
            if (!nest.Start(wWorldID))
                return false;
        }
        return true;
    }

    /// <summary>
    /// sub_55EA90: every nest whose slot is of Type 0, has respawns (or a count left), is due and is
    /// below its MaxTotalCount spawns once. A nest without respawn uses up one of its count per
    /// monster that is not of the special spawn table.
    /// </summary>
    private void SpawnNests(ushort wWorldID, ushort wLayerID, HiveSlot slot)
    {
        uint dwTick = _ai.Tick;
        slot.LastStep = dwTick;
        foreach (Nest nest in _nests)
        {
            NestSlot nestSlot = slot.Nests[nest.Index];
            if (!nestSlot.NoRespawnType)
                continue;
            if (nestSlot.Respawn == 0 && unchecked((int)nestSlot.MaxTotalCount) <= 0)
                continue;
            if (dwTick < unchecked(nestSlot.LastTime + nestSlot.Delay))
                continue;
            if (nestSlot.Count >= nest.Ref.MaxTotalCount)
                continue;
            uint dwGameID = nest.Spawn(wWorldID, wLayerID, nestSlot);
            if (dwGameID == 0)
                continue;
            slot.IncSpawned();
            if (nestSlot.Respawn != 0)
                continue;
            if (_ai.Game.FindObject(dwGameID) is MonsterObject monster
                && !_ai.Game.SpecialSpawns.HasRefObj(unchecked((uint)monster.Record.RefCharID)))
                nestSlot.MaxTotalCount = unchecked(nestSlot.MaxTotalCount - 1);
        }
    }

    /// <summary>
    /// sub_55EC10: while the hive is below OverwriteMaxTotalCount the due nests (only the slot's spawn
    /// nest when it has one) spawn.
    /// </summary>
    private void SpawnNestsOverwrite(ushort wWorldID, ushort wLayerID, HiveSlot slot)
    {
        if (Ref.OverwriteMaxTotalCount <= slot.Spawned)
            return;
        uint dwTick = _ai.Tick;
        Nest? spawnNest = slot.SpawnNest;
        slot.LastStep = dwTick;
        if (spawnNest == null)
        {
            foreach (Nest nest in _nests)
            {
                NestSlot nestSlot = slot.Nests[nest.Index];
                if (dwTick < unchecked(nestSlot.LastTime + nestSlot.Delay) || nestSlot.Count >= nest.Ref.MaxTotalCount)
                    continue;
                if (nest.Spawn(wWorldID, wLayerID, nestSlot) != 0)
                    slot.IncSpawned();
                if (Ref.OverwriteMaxTotalCount <= slot.Spawned)
                    return;
            }
            return;
        }
        NestSlot only = slot.Nests[spawnNest.Index];
        if (dwTick < unchecked(only.LastTime + only.Delay) || only.Count >= spawnNest.Ref.MaxTotalCount
            || spawnNest.Spawn(wWorldID, wLayerID, only) == 0)
            return;
        slot.IncSpawned();
    }

    /// <summary>
    /// sub_55EEC0 (AI::CNest::OnLeave): a monster of the hive left. With OverwriteMaxTotalCount, when
    /// the hive was full every nest restarts (for a count of 1 a random one becomes the spawn nest);
    /// one monster less (asserted at 0).
    /// </summary>
    public void OnNestLeave(HiveSlot slot)
    {
        if (OverwriteMax && slot.Spawned == Ref.OverwriteMaxTotalCount)
        {
            int nCount = _nests.Count;
            int nPick = nCount != 0 ? Random.Shared.Next(0x8000) % nCount : 0;
            for (int i = 0; i < nCount; ++i)
            {
                Nest nest = _nests[i];
                NestSlot nestSlot = slot.Nests[nest.Index];
                if (nPick == i && Ref.OverwriteMaxTotalCount == 1)
                {
                    slot.SpawnNest = nest;
                    nest.BindSlot(nestSlot);
                }
                nest.RestartSlot(nestSlot);
            }
        }
        if (slot.Spawned == 0)
            Diagnostics.AssertFail("CAIHive::OnNestLeave");
        else
            --slot.Spawned;
    }

    /// <summary>sub_55EFE0: the spawn nest of a new slot for OverwriteMaxTotalCount 1 (the only nest, else a random one), else null.</summary>
    public Nest? GetSlotValue()
    {
        int nCount = _nests.Count;
        if (Ref.OverwriteMaxTotalCount != 1 || nCount == 0)
            return null;
        return _nests[nCount == 1 ? 0 : Random.Shared.Next(0x8000) % nCount];
    }

    /// <summary>sub_55F080: the nest of the hive with the ID, null without one.</summary>
    public Nest? FindNest(uint dwNestID) => _nestMap.GetValueOrDefault(dwNestID);

    /// <summary>
    /// sub_55F0E0 (CGameAI.OnSchedule, every 30 s): for KeepMonsterCountType 1 the players at the
    /// nests set the spawn rate.
    /// </summary>
    public void OnSchedule(ushort wWorldID, ushort wLayerID, HiveSlot slot)
    {
        if (Ref.KeepMonsterCountType != 1)
            return;
        uint dwPCCount = 0;
        foreach (Nest nest in _nests)
            dwPCCount = unchecked(dwPCCount + (uint)nest.GetPCCount(wWorldID, wLayerID));
        UpdateSpawnRate(dwPCCount, slot);
    }

    /// <summary>
    /// sub_55F190: two player samples make an average of the two-entry history; the rate is
    /// SpawnSpeed per <see cref="MaxCount"/> players (0 for a max count of 0, BUG GS-1073), clamped to
    /// 0 .. MaxIncrease. A new rate goes to every nest slot (with a new delay).
    /// </summary>
    /// <remarks>
    /// The original's CLAMP log ("AIHive.cpp" line 572) needs a MaxIncrease below 0; the column is
    /// unsigned, so it is never written.
    /// </remarks>
    public void UpdateSpawnRate(uint dwPCCount, HiveSlot slot)
    {
        ++slot.PCSamples;
        slot.PCSum = unchecked(slot.PCSum + dwPCCount);
        if (slot.PCSamples >= 2)
        {
            slot.PCHistory[slot.PCHistIndex] = slot.PCSum >> 1;
            slot.PCHistIndex = (slot.PCHistIndex + 1) % 2;
            slot.PCSum = 0;
            slot.PCAverage = unchecked(slot.PCHistory[1] + slot.PCHistory[0]) >> 1;
            slot.PCSamples = 0;
        }
        slot.PCCount = slot.PCAverage;
        uint dwSteps = MaxCount != 0 ? unchecked((uint)(long)(slot.PCAverage / (double)MaxCount)) : 0;
        float fRate = unchecked(Ref.SpawnSpeed * dwSteps);
        if (0.0 > fRate)
            fRate = 0f;
        else if ((float)Ref.MaxIncrease <= fRate)
            fRate = Ref.MaxIncrease;

        if (fRate != slot.SpawnRate)
        {
            foreach (Nest nest in _nests)
                nest.SetSlotRate(slot.Nests[nest.Index], fRate);
            slot.SpawnRate = fRate;
        }
    }
}
