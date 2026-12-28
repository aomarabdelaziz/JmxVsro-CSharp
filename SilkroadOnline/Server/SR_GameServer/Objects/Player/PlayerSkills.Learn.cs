using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Player;

// The lookups and changes of the skill and mastery learning (CGCharSkillBlock, ZoeZoeRnd.cpp).
public sealed partial class PlayerSkills
{
    /// <summary>
    /// CGCharSkillBlock::FindMastery (sub_59D6F0): the mastery of the ID unless it is unusable
    /// (state 3), null otherwise.
    /// </summary>
    public Mastery? FindMastery(uint dwMasteryID) =>
        _masteries.TryGetValue(dwMasteryID, out Mastery? mastery) && mastery.State != MasteryUnusable ? mastery : null;

    /// <summary>CGCharSkillBlock::SumMasteryLevels (sub_59E7C0): the levels of the usable masteries added.</summary>
    public int SumMasteryLevels()
    {
        int nSum = 0;
        foreach (Mastery mastery in _masteries.Values)
        {
            if (mastery.State != MasteryUnusable)
                nSum += mastery.Record.Level;
        }
        return nSum;
    }

    /// <summary>
    /// CGCharSkillBlock::FindTopSkillOfGroup (sub_59D760): of the listed skills
    /// (<see cref="SkillList"/>), the one of the group with the highest level (the first of equal
    /// levels); a listed ID the reference data does not know is skipped.
    /// </summary>
    public RefSkill? FindTopSkillOfGroup(int nGroupID, ReferenceData refData)
    {
        uint dwTopLevel = 0;
        RefSkill? top = null;
        foreach (uint dwSkillID in _skillList)
        {
            if (refData.FindSkill(dwSkillID) is not { } skill)
                continue;
            if (skill.GroupID == nGroupID && skill.BasicLevel > dwTopLevel)
            {
                top = skill;
                dwTopLevel = skill.BasicLevel;
            }
        }
        return top;
    }

    /// <summary>
    /// The learned skill leaves m_mapSkill (the record goes back to table 5, Skill::sSkill::Delete);
    /// false when it was not learned.
    /// </summary>
    internal bool RemoveLearned(uint dwSkillID) => _skills.Remove(dwSkillID);

    /// <summary>
    /// m_mapSkill.insert of a new Skill::sSkill (state 0) with its record; a skill already in the
    /// map stays (std::map::insert).
    /// </summary>
    internal bool AddLearned(InstanceSkill record, RefSkill skill) =>
        _skills.TryAdd(unchecked((uint)skill.ID), new LearnedSkill(record, SkillState.Learned, skill));
}
