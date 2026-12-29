using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai;

/// <summary>AI_SPAWN_ENTRY: a monster that replaces a nest's spawn of one kind, chosen by weight.</summary>
public sealed class SpecialSpawnEntry
{
    /// <summary>+00: the key (unique in the table).</summary>
    public uint Key;
    /// <summary>+04: 1 when the entry counts.</summary>
    public uint Enabled;
    /// <summary>+08: 1 when the nests may choose it.</summary>
    public uint Dw08;
    /// <summary>+0C: the weight.</summary>
    public float Weight;
    /// <summary>+10: the monster.</summary>
    public uint RefObjID;
    /// <summary>+14: the spawn kind it replaces (the low nibble).</summary>
    public uint Kind;
    /// <summary>+18: the new low nibble of the kind.</summary>
    public byte NewKind;
    /// <summary>+1C: the damage a skill does to the monster.</summary>
    public ushort FixedDamage;
    /// <summary>+20: 1: no notice and no CGObjMob::vf398 work.</summary>
    public uint Dw20;
}

/// <summary>
/// CManager_D6A9B4 (GPackageItem.cpp; the original's name is not known): the special spawn table
/// of the nests and the monsters with a fixed skill damage. A member of <see cref="Game"/> rather
/// than the original's global.
/// </summary>
public sealed class SpecialSpawnTable
{
    private readonly List<SpecialSpawnEntry> _entries = [];

    /// <summary>m_vecEntry: in the order they were added.</summary>
    public IReadOnlyList<SpecialSpawnEntry> Entries => _entries;

    /// <summary>
    /// sub_6157E0 (InitializeGame): the table is emptied; with WINTER_EVENT_2009 the snowman entry
    /// (weight 50) is added, else "Failed to InsertNewSpawnData(). Winter event 2009" (asserted).
    /// </summary>
    public void Initialize(ReferenceData refData, bool bWinterEvent2009)
    {
        _entries.Clear();
        if (bWinterEvent2009 && !AddSnowmanEntry(refData, 50f))
        {
            Diagnostics.Log(0x2000001, "Failed to InsertNewSpawnData(). Winter event 2009");
            Diagnostics.AssertFail("CManager_D6A9B4::Initialize");
        }
    }

    /// <summary>
    /// sub_615910: a zeroed entry made the winter snowman (AI_SPAWN_ENTRY::InitSnowman: key 20000,
    /// kind 1 to 0, fixed damage 1, +20 1), then <see cref="AddEntry"/>. As in the original a
    /// missing MOB_EV_WINTER_SNOWMAN asserts and the zeroed entry is added all the same.
    /// </summary>
    public bool AddSnowmanEntry(ReferenceData refData, float fWeight)
    {
        SpecialSpawnEntry entry = new();
        RefObjCommon? refObj = refData.FindRefObjByCodeName("MOB_EV_WINTER_SNOWMAN");
        if (refObj == null)
        {
            Diagnostics.AssertFail("AI_SPAWN_ENTRY::InitSnowman");
        }
        else
        {
            entry.Weight = fWeight;
            entry.Enabled = 1;
            entry.Key = 20000;
            entry.Dw08 = 1;
            entry.FixedDamage = 1;
            entry.Dw20 = 1;
            entry.Kind = 1;
            entry.NewKind = 0;
            entry.RefObjID = unchecked((uint)refObj.ID);
        }
        return AddEntry(entry);
    }

    /// <summary>sub_6158D0: the entry joins the table; false when its key is there already.</summary>
    public bool AddEntry(SpecialSpawnEntry entry)
    {
        if (HasKey(entry.Key))
            return false;
        _entries.Add(entry);
        return true;
    }

    /// <summary>sub_6159A0: an entry has the key.</summary>
    public bool HasKey(uint dwKey) => _entries.Exists(e => e.Key == dwKey);

    /// <summary>sub_6159E0: an entry has the RefObjID.</summary>
    public bool HasRefObj(uint dwRefObjID) => _entries.Exists(e => e.RefObjID == dwRefObjID);

    /// <summary>sub_615A20: the fixed damage of the first entry of the RefObjID, 0 without one.</summary>
    public ushort GetFixedDamage(uint dwRefObjID) => _entries.Find(e => e.RefObjID == dwRefObjID)?.FixedDamage ?? 0;

    /// <summary>sub_615A60: the +20 value of the first entry of the RefObjID, 0 without one.</summary>
    public uint GetEntryValue20(uint dwRefObjID) => _entries.Find(e => e.RefObjID == dwRefObjID)?.Dw20 ?? 0;

    /// <summary>
    /// sub_615AA0: the sum of the weights of the enabled entries (a float); 100 unless the sum is
    /// above 100 (or NaN), else the sum cut to an integer.
    /// </summary>
    public uint GetTotalWeight()
    {
        float fSum = 0f;
        foreach (SpecialSpawnEntry entry in _entries)
        {
            if (entry.Enabled == 1)
                fSum = entry.Weight + fSum;
        }
        if (!(fSum <= 100.0))
            return unchecked((uint)(long)fSum);
        return 100;
    }
}
