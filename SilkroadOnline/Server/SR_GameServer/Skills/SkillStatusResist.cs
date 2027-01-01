namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The resistance of a character to one abnormal state (SKILL_STATUS_RESIST, CGCharSkillBlock
/// m_aStatusResist[17]): the 'real' buffs by level (per level a multimap of value to action ID,
/// Skill::sSkillRecoveryStatus) and the resistances of the items by source (mapByItem).
/// </summary>
public sealed class SkillStatusResist
{
    // mapByLevel: level -> the (value, action ID) pairs ordered by value (a multimap keeps equal
    // values in insertion order).
    // Both maps are made when first used: most resistances hold one kind only.
    private SortedDictionary<uint, List<(uint Value, uint ActionID)>>? _byLevel;
    // mapByItem: the source -> the value (std::map insert: an existing source keeps its value).
    private Dictionary<object, uint>? _byItem;

    /// <summary>
    /// SKILL_STATUS_RESIST::Query (sub_5999E0): the highest level and the top value of its entry
    /// (sSkillRecoveryStatus::GetTopValue, sub_599740: the largest value), the sum of the items.
    /// </summary>
    public void Query(out int nItemSum, out int nLevel, out int nValue)
    {
        nValue = 0;
        nLevel = 0;
        if (_byLevel is { Count: > 0 })
        {
            KeyValuePair<uint, List<(uint Value, uint ActionID)>> last = _byLevel.Last();
            nLevel = unchecked((int)last.Key);
            nValue = last.Value.Count == 0 ? 0 : unchecked((int)last.Value[^1].Value);
        }
        int nSum = 0;
        if (_byItem != null)
        {
            foreach (uint dwValue in _byItem.Values)
                nSum = unchecked(nSum + (int)dwValue);
        }
        nItemSum = nSum;
    }

    /// <summary>
    /// SKILL_STATUS_RESIST::Update (sub_599840): the pair joins the entry of the level; the removal
    /// erases the first pair with both the value and the action ID and an empty entry.
    /// </summary>
    public void Update(uint dwActionID, uint dwLevel, uint dwValue, bool bRemove)
    {
        List<(uint Value, uint ActionID)>? entry = null;
        _byLevel?.TryGetValue(dwLevel, out entry);
        if (!bRemove)
        {
            if (entry == null)
            {
                entry = [];
                (_byLevel ??= []).Add(dwLevel, entry);
            }
            // multimap insert: after the last pair with a value not above the new one.
            int nAt = entry.Count;
            while (nAt > 0 && entry[nAt - 1].Value > dwValue)
                --nAt;
            entry.Insert(nAt, (dwValue, dwActionID));
            return;
        }
        if (entry == null)
            return;
        int nIndex = entry.FindIndex(e => e.Value == dwValue && e.ActionID == dwActionID);
        if (nIndex >= 0)
            entry.RemoveAt(nIndex);
        if (entry.Count == 0)
            _byLevel!.Remove(dwLevel);
    }

    /// <summary>CGCharSkillBlock::AddItemResist (mapByItem.insert): the resistance of a source; an existing source keeps its value.</summary>
    public void AddItem(object source, uint dwValue) =>
        (_byItem ??= new Dictionary<object, uint>(1, ReferenceEqualityComparer.Instance)).TryAdd(source, dwValue);

    /// <summary>CGCharSkillBlock::RemoveItemResists (mapByItem.erase): the resistance of a source leaves.</summary>
    public void RemoveItem(object source) => _byItem?.Remove(source);
}
