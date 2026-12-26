using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The gacha tables (slots 0x06, 0x46, 0x47) and the win / lose reward sets built from them
// (CRefInstanceGenerator::BuildWinLoseRewardTable 0x4ab710, RefDataGacha.cpp).
public sealed partial class ReferenceData
{
    /// <summary>The points a LOSE set shares out (a roll is below this).</summary>
    public const int GachaLosePoints = 10000;

    private readonly SortedDictionary<uint, RefGachaNpcMap> _gachaNpcMaps = [];
    private readonly SortedDictionary<uint, RefGachaCode> _gachaCodes = [];
    // m_vecGachaItemSet: the rows of slot 0x47 until BuildWinLoseRewardTable empties it.
    private readonly List<RefGachaItemSet> _gachaItemSetRows = [];
    private readonly Dictionary<uint, GachaRewardSet> _winLoseRewards = [];

    /// <summary>m_mapGachaNpcMap (slot 0x06): by NPC_ID.</summary>
    public IReadOnlyDictionary<uint, RefGachaNpcMap> GachaNpcMaps => _gachaNpcMaps;

    /// <summary>m_mapGachaCode (slot 0x46): by GachaSetID.</summary>
    public IReadOnlyDictionary<uint, RefGachaCode> GachaCodes => _gachaCodes;

    /// <summary>The gacha sets of an NPC; null when it has none.</summary>
    public RefGachaNpcMap? FindGachaNpcMap(uint dwNpcID) => _gachaNpcMaps.GetValueOrDefault(dwNpcID);

    /// <summary>The kind of a gacha set; null when unknown.</summary>
    public RefGachaCode? FindGachaCode(uint dwSetID) => _gachaCodes.GetValueOrDefault(dwSetID);

    /// <summary>
    /// CReferenceData::RollLoseReward (0x4cc5d0): the row of a LOSE set whose running total is the
    /// first at or above the roll (0..9999; a higher roll asserts). Null for a set that is not
    /// LOSE, has no rewards, or (where the original reads past the end) a roll above its total.
    /// </summary>
    public RefGachaItemSet? RollLoseReward(uint dwSetID, ushort wRoll)
    {
        if (wRoll >= GachaLosePoints)
            ServerCommonDiagnostics.AssertFail("RollLoseReward roll " + wRoll);
        if (FindGachaCode(dwSetID) is not { IsLose: true })
            return null;
        return _winLoseRewards.GetValueOrDefault(dwSetID)?.LowerBound(wRoll);
    }

    /// <summary>CReferenceData::FindWinReward (0x4cc9d0): the row of a WIN set with this key; null for none.</summary>
    public RefGachaItemSet? FindWinReward(uint dwSetID, uint dwItemKey)
    {
        if (FindGachaCode(dwSetID) is not { IsWin: true })
            return null;
        return _winLoseRewards.GetValueOrDefault(dwSetID)?.Find(dwItemKey);
    }

    /// <summary>AddRowUnique&lt;CRefGachaNpcMap&gt; (slot 0x06): by NPC_ID.</summary>
    private bool LoadGachaNpcMap(DBRecord record)
    {
        RefGachaNpcMap map = new();
        RefRowReader row = new(record);
        return InsertUnique(_gachaNpcMaps, map, unchecked((uint)map.Read(ref row)));
    }

    /// <summary>AddRowUnique&lt;CRefGachaCode&gt; (slot 0x46): by GachaSetID.</summary>
    private bool LoadGachaCode(DBRecord record)
    {
        RefGachaCode code = new();
        RefRowReader row = new(record);
        return InsertUnique(_gachaCodes, code, unchecked((uint)code.Read(ref row)));
    }

    /// <summary>
    /// BuildGachaItemSet (slot 0x47): LoadGachaItemSet keeps the rows the reader accepts, then
    /// BuildWinLoseRewardTable. False for an empty table.
    /// </summary>
    private bool BuildGachaItemSet(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefGachaItemSet item = new();
            RefRowReader row = new(record);
            if (item.Read(ref row, this))
                _gachaItemSetRows.Add(item);
        }
        BuildWinLoseRewardTable();
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildWinLoseRewardTable (0x4ab710): a reward set per gacha set of the
    /// rows, in set order: a WIN set keys its rows by <see cref="RefGachaItemSet.WinKey"/>, a LOSE set
    /// by the running total of the points it shares out. A set without a code (the original
    /// reads through the null code) or of another code asserts and gets no rewards. The row
    /// list is emptied afterwards.
    /// </summary>
    private void BuildWinLoseRewardTable()
    {
        SortedDictionary<uint, List<RefGachaItemSet>> rowsBySet = [];
        foreach (RefGachaItemSet item in _gachaItemSetRows)
        {
            if (!rowsBySet.TryGetValue(item.SetID, out List<RefGachaItemSet>? rows))
            {
                rows = [];
                rowsBySet.Add(item.SetID, rows);
                _winLoseRewards.TryAdd(item.SetID, new GachaRewardSet());
            }
            rows.Add(item);
        }

        foreach ((uint dwSetID, List<RefGachaItemSet> rows) in rowsBySet)
        {
            GachaRewardSet rewards = _winLoseRewards[dwSetID];
            RefGachaCode? code = FindGachaCode(dwSetID);
            if (code == null)
            {
                ServerCommonDiagnostics.AssertFail("gacha set without code " + dwSetID);
                continue;
            }
            // CompareStringA over the length of "WIN" / "LOSE": the code begins with it.
            if (RefText.StartsWithNoCase(code.CodeName128, "WIN"))
            {
                foreach (RefGachaItemSet item in rows)
                    rewards.Insert(item.WinKey, item);
            }
            else if (RefText.StartsWithNoCase(code.CodeName128, "LOSE"))
            {
                BuildLoseSet(rows, rewards);
            }
            else
            {
                ServerCommonDiagnostics.AssertFail("gacha code " + code.CodeName128);
            }
        }
        _gachaItemSetRows.Clear();
        foreach (GachaRewardSet rewards in _winLoseRewards.Values)
            rewards.Freeze();
    }

    /// <summary>
    /// RefGacha_BuildLoseSet (the LOSE half of 0x4ab710): every row gets its share of 10000
    /// points, the integer parts first, then the remainder in rounds weighted by the fractions;
    /// each row is keyed by the running total of its points. The float math is the original's.
    /// A total weight of 0 (NaN shares) or a remainder no fraction can take (the original never
    /// ends its rounds) asserts and the set gets no rewards.
    /// </summary>
    private static void BuildLoseSet(List<RefGachaItemSet> rows, GachaRewardSet rewards)
    {
        uint dwTotal = 0;
        foreach (RefGachaItemSet item in rows)
            dwTotal += item.Weight;
        if (dwTotal == 0)
        {
            ServerCommonDiagnostics.AssertFail("gacha LOSE set of weight 0");
            return;
        }

        int nCount = rows.Count;
        Span<float> share = nCount <= 64 ? stackalloc float[nCount] : new float[nCount];
        Span<float> scaled = nCount <= 64 ? stackalloc float[nCount] : new float[nCount];
        Span<float> fraction = nCount <= 64 ? stackalloc float[nCount] : new float[nCount];
        Span<float> extra = nCount <= 64 ? stackalloc float[nCount] : new float[nCount];
        Span<float> pending = nCount <= 64 ? stackalloc float[nCount] : new float[nCount];
        extra.Clear();
        pending.Clear();

        float fFractionSum = 0.0f;
        uint dwPointsSum = 0;
        for (int i = 0; i < nCount; ++i)
        {
            share[i] = (float)(rows[i].Weight / (double)dwTotal);
            scaled[i] = (float)(share[i] * 10000.0);
            uint dwPoints = unchecked((uint)(long)scaled[i]);
            fraction[i] = scaled[i] - dwPoints;
            fFractionSum += fraction[i];
            dwPointsSum += dwPoints;
        }

        int nRemainder = GachaLosePoints - (int)dwPointsSum;
        if (nRemainder != 0 && (nRemainder < 0 || !(fFractionSum > 0.0f)))
        {
            ServerCommonDiagnostics.AssertFail("gacha LOSE remainder " + nRemainder);
            return;
        }
        int nLeft = nRemainder;
        while (nLeft != 0)
        {
            for (int i = 0; i < nCount && nLeft != 0; ++i)
            {
                float fShareSq = share[i] * share[i];
                float fFraction = fraction[i] / fFractionSum;
                float fWeight = fFraction * fFraction * fShareSq;
                fWeight = (float)Math.Sqrt(fWeight);
                fWeight = fWeight / fFractionSum * nRemainder;
                pending[i] += fWeight;
                if (pending[i] >= 1.0f)
                {
                    int nPoints = Math.Min((int)pending[i], nLeft);
                    pending[i] -= nPoints;
                    extra[i] += nPoints;
                    nLeft -= nPoints;
                }
            }
        }

        uint dwRunning = 0;
        for (int i = 0; i < nCount; ++i)
        {
            dwRunning += unchecked((uint)(long)(extra[i] + scaled[i]));
            rewards.Insert(dwRunning, rows[i]);
        }
        if (dwRunning != GachaLosePoints && dwRunning != GachaLosePoints - 1)
            ServerCommonDiagnostics.AssertFail("gacha LOSE total " + dwRunning);
    }
}

/// <summary>
/// RefWinLoseRewardSetMap: the rewards of one gacha set by key (the WIN key or the LOSE running
/// total), kept sorted once the build is over for the lower-bound roll.
/// </summary>
public sealed class GachaRewardSet
{
    private SortedDictionary<uint, RefGachaItemSet>? _building = [];
    private uint[] _keys = [];
    private RefGachaItemSet[] _values = [];

    /// <summary>The reward count.</summary>
    public int Count => _building?.Count ?? _keys.Length;

    /// <summary>The keys in order.</summary>
    public ReadOnlySpan<uint> Keys => _keys;

    /// <summary>The rewards in key order.</summary>
    public IReadOnlyList<RefGachaItemSet> Rewards => _values;

    /// <summary>The reward with this key; null for none.</summary>
    public RefGachaItemSet? Find(uint dwKey)
    {
        int n = Array.BinarySearch(_keys, dwKey);
        return n >= 0 ? _values[n] : null;
    }

    /// <summary>std::map::lower_bound: the reward of the first key at or above this one; null past the end.</summary>
    public RefGachaItemSet? LowerBound(uint dwKey)
    {
        int n = Array.BinarySearch(_keys, dwKey);
        if (n < 0)
            n = ~n;
        return n < _keys.Length ? _values[n] : null;
    }

    // RefGacha_InsertReward: a key that is there asserts and keeps the old row.
    internal void Insert(uint dwKey, RefGachaItemSet item)
    {
        if (_building == null || !_building.TryAdd(dwKey, item))
            ServerCommonDiagnostics.AssertFail("gacha reward key " + dwKey);
    }

    internal void Freeze()
    {
        if (_building == null)
            return;
        _keys = [.. _building.Keys];
        _values = [.. _building.Values];
        _building = null;
    }
}
