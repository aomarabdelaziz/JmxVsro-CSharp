using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// Slots 4 (_RefSkillMastery) and 5 (_RefSkill): RefDataObj.cpp.
public sealed partial class ReferenceData
{
    private readonly Dictionary<uint, RefSkillMastery> _skillMasteries = [];
    private readonly Dictionary<uint, RefSkill> _skills = [];
    private readonly Dictionary<string, RefSkill> _skillsByCodeName = new(StringComparer.Ordinal);

    /// <summary>m_mapSkillMastery (slot 4): the masteries by ID.</summary>
    public IReadOnlyDictionary<uint, RefSkillMastery> SkillMasteries => _skillMasteries;

    /// <summary>m_mapSkill (slot 5): the skills in service by ID.</summary>
    public IReadOnlyDictionary<uint, RefSkill> Skills => _skills;

    /// <summary>m_mapSkillByCodeName (slot 5): the skills by Basic_Code (case-sensitive).</summary>
    public IReadOnlyDictionary<string, RefSkill> SkillsByCodeName => _skillsByCodeName;

    /// <summary>CReferenceData::FindSkillMastery (0x46f7f0): null when unknown.</summary>
    public RefSkillMastery? FindSkillMastery(uint dwID) => _skillMasteries.GetValueOrDefault(dwID);

    /// <summary>CReferenceData::FindSkill (0x46f920): null when unknown.</summary>
    public RefSkill? FindSkill(uint dwID) => _skills.GetValueOrDefault(dwID);

    /// <summary>The skill of a Basic_Code (m_mapSkillByCodeName), null when unknown.</summary>
    public RefSkill? FindSkillByCodeName(string strCodeName) => _skillsByCodeName.GetValueOrDefault(strCodeName);

    /// <summary>Adds a skill by ID and Basic_Code without its table (tests; the first of an ID or code stays).</summary>
    internal void AddSkill(RefSkill skill)
    {
        _skills.TryAdd(unchecked((uint)skill.ID), skill);
        _skillsByCodeName.TryAdd(skill.BasicCode, skill);
    }

    /// <summary>Adds a mastery by ID without its table (tests; the first of an ID stays).</summary>
    internal void AddSkillMastery(RefSkillMastery mastery) => _skillMasteries.TryAdd(unchecked((uint)mastery.ID), mastery);

    /// <summary>
    /// CRefInstanceGenerator::BuildUnique: false for an empty table; a row with key 0 is dropped; a
    /// key that is already there asserts twice and fails.
    /// </summary>
    private static bool BuildUnique<T>(RefTableEntry table, Dictionary<uint, T> map, ReadRow<T> read) where T : class, new()
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            T item = new();
            RefRowReader row = new(record);
            uint nKey = unchecked((uint)read(item, ref row));
            if (nKey == 0)
                continue;
            if (map.ContainsKey(nKey))
            {
                ServerCommonDiagnostics.AssertFail("BuildUnique duplicate " + nKey);
                ServerCommonDiagnostics.AssertFail("BuildUnique " + table.TableName);
                return false;
            }
            map.Add(nKey, item);
        }
        return true;
    }

    private delegate int ReadRow<T>(T item, ref RefRowReader row);

    /// <summary>CRefInstanceGenerator::BuildRefSkillMastery (0x4cf730, slot 4).</summary>
    private bool BuildRefSkillMastery(RefTableEntry table) =>
        BuildUnique(table, _skillMasteries, static (RefSkillMastery m, ref RefRowReader row) => m.Read(ref row));

    /// <summary>
    /// CRefInstanceGenerator::BuildRefSkill (0x4cf7a0, slot 5): the skills in service by ID (the
    /// result of the loop is not looked at), then BuildRefSkillByCodename; always true.
    /// </summary>
    private bool BuildRefSkill(RefTableEntry table)
    {
        BuildUnique(table, _skills, static (RefSkill s, ref RefRowReader row) => s.Read(ref row));
        BuildRefSkillByCodename();
        return true;
    }

    /// <summary>
    /// CReferenceData::BuildRefSkillByCodename (0x4e9820): every skill by Basic_Code in ID order; a
    /// code that is already there asserts and the first skill keeps it.
    /// </summary>
    private void BuildRefSkillByCodename()
    {
        List<uint> keys = [.. _skills.Keys];
        keys.Sort();
        foreach (uint dwID in keys)
        {
            RefSkill skill = _skills[dwID];
            if (!_skillsByCodeName.TryAdd(skill.BasicCode, skill))
            {
                ServerCommonDiagnostics.AssertFail(
                    "RefInstanceGenerator.h(2383): m_RefSkillByCodename.end() == m_RefSkillByCodename.find(pRefSkill->m_Basic_Code.c_str())");
            }
        }
    }
}
