using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// The skills and masteries a player learned (the part of CGCharSkillBlock, ZoeZoeRnd.cpp, that
/// the character data fills): the learned skills by ID, the masteries by ID, and the lists the
/// client gets (the usable masteries, the top learned level of each skill).
/// </summary>
/// <remarks>
/// The buffs, casting and the rest of the skill block are the character's SkillBlock / SkillEngine.
/// </remarks>
public sealed partial class PlayerSkills
{
    /// <summary>The states of a learned skill (Skill::sSkill +byState).</summary>
    public static class SkillState
    {
        /// <summary>Learned.</summary>
        public const byte Learned = 0;
        /// <summary>Left out of the skill list.</summary>
        public const byte Hidden = 2;
        /// <summary>Granted by the game (no record).</summary>
        public const byte Granted = 3;
    }

    /// <summary>The mastery state that leaves a mastery out of the list (Skill::sSkillMastery::STATE_UNUSABLE).</summary>
    public const byte MasteryUnusable = 3;

    /// <summary>A learned skill (Skill::sSkill): its record (null for a granted skill), state and reference.</summary>
    public sealed record LearnedSkill(InstanceSkill? Record, byte State, RefSkill Ref);

    /// <summary>A mastery (Skill::sSkillMastery): its record, state and reference.</summary>
    public sealed record Mastery(InstanceSkillMastery Record, byte State, RefSkillMastery Ref);

    private readonly SortedDictionary<uint, LearnedSkill> _skills = [];
    private readonly SortedDictionary<uint, Mastery> _masteries = [];
    private readonly List<uint> _masteryList = [];
    private readonly List<uint> _skillList = [];

    /// <summary>m_mapSkill: the learned skills by ID.</summary>
    public IReadOnlyDictionary<uint, LearnedSkill> Skills => _skills;
    /// <summary>m_mapMastery: the masteries by ID.</summary>
    public IReadOnlyDictionary<uint, Mastery> Masteries => _masteries;

    /// <summary>
    /// CGCharSkillBlock::FindLearnedSkill (sub_59D680): the learned skill of the ID unless it is
    /// hidden (state 2), null otherwise.
    /// </summary>
    public LearnedSkill? FindLearned(uint dwSkillID) =>
        _skills.TryGetValue(dwSkillID, out LearnedSkill? skill) && skill.State != SkillState.Hidden ? skill : null;

    /// <summary>CGCharSkillBlock::GetMasteryLevel (ZoeZoeRnd.cpp:5402): the level of the mastery, 0 without it.</summary>
    public byte GetMasteryLevel(uint dwMasteryID) => _masteries.TryGetValue(dwMasteryID, out Mastery? mastery) ? mastery.Record.Level : (byte)0;
    /// <summary>CGCharSkillBlock::GetMaxMasteryLevel (sub at ZoeZoeRnd.cpp:5051): the highest level of a usable mastery.</summary>
    public byte GetMaxMasteryLevel()
    {
        byte byMax = 0;
        foreach (Mastery mastery in _masteries.Values)
        {
            if (mastery.State != MasteryUnusable && byMax < mastery.Record.Level)
                byMax = mastery.Record.Level;
        }
        return byMax;
    }

    /// <summary>
    /// CGCharSkillBlock::GetTopMasteries (ZoeZoeRnd.cpp:5490; the party member info): the IDs of
    /// the two usable masteries with a level, the highest level first; 0 for a missing one.
    /// </summary>
    /// <remarks>
    /// The original's std::sort leaves the order of equal levels to the sort; the port keeps the
    /// ID order for them (a stable sort of the map's order).
    /// </remarks>
    public void GetTopMasteries(out uint dwFirst, out uint dwSecond)
    {
        dwFirst = 0;
        dwSecond = 0;
        List<Mastery> usable = [];
        foreach (Mastery mastery in _masteries.Values)
        {
            if (mastery.State != MasteryUnusable && mastery.Record.Level != 0)
                usable.Add(mastery);
        }
        List<Mastery> sorted = [.. usable.OrderByDescending(static m => m.Record.Level)];
        if (sorted.Count > 0)
            dwFirst = unchecked((uint)sorted[0].Record.MasteryID);
        if (sorted.Count > 1)
            dwSecond = unchecked((uint)sorted[1].Record.MasteryID);
    }

    /// <summary>m_vec2B8: the IDs of the usable masteries, in ID order.</summary>
    public IReadOnlyList<uint> MasteryList => _masteryList;
    /// <summary>m_vecSkillID: the top learned level of each skill shown in the skill window.</summary>
    public IReadOnlyList<uint> SkillList => _skillList;

    /// <summary>
    /// CGCharSkillBlock::LoadPCSkills (sub_59F8C0): the skill records (an unknown skill is logged and
    /// dropped, a second row of a skill dropped), the mastery records (an unknown mastery asserts and
    /// fails the load), the siege weapon skill of the country (a failure is logged), then the lists.
    /// The records taken leave their lists.
    /// </summary>
    public bool Load(List<InstanceSkill> skills, List<InstanceSkillMastery> masteries, ReferenceData refData,
                     SkillLevels levels, byte byCountry, long nCharID)
    {
        foreach (InstanceSkill record in skills)
        {
            uint dwSkillID = unchecked((uint)record.SkillID);
            RefSkill? skill = refData.FindSkill(dwSkillID);
            if (skill == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"PC learned skill reference is not exists!!! RefSkill ID[{record.SkillID}] CharID[{unchecked((int)nCharID)}]");
                continue;
            }
            _skills.TryAdd(dwSkillID, new LearnedSkill(record, SkillState.Learned, skill));
        }
        skills.Clear();

        while (masteries.Count > 0)
        {
            InstanceSkillMastery record = masteries[0];
            RefSkillMastery? mastery = refData.FindSkillMastery(unchecked((uint)record.MasteryID));
            if (mastery == null)
            {
                Diagnostics.AssertFail("CGCharSkillBlock::LoadPCSkills: unknown mastery");
                return false;
            }
            masteries.RemoveAt(0);
            _masteries.TryAdd(unchecked((uint)record.MasteryID), new Mastery(record, 0, mastery));
        }

        if (!AddGrantedSkill(levels.FortressWeaponSkillID(byCountry), refData))
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"siegeweapon skill register failed Country[{byCountry}] CharID[{unchecked((int)nCharID)}]");
        }
        RebuildLists(levels);
        return true;
    }

    /// <summary>
    /// CGCharSkillBlock::AddHarmonySkills (ZoeZoeRnd.cpp:6462): every skill of g_listHarmonySkill
    /// becomes a granted skill (state 3, no record) unless the ID is there already. The lists are
    /// not rebuilt.
    /// </summary>
    public void AddHarmonySkills(IEnumerable<Skills.SkillData> harmonySkills)
    {
        foreach (Skills.SkillData skill in harmonySkills)
            _skills.TryAdd(unchecked((uint)skill.Ref.ID), new LearnedSkill(null, SkillState.Granted, skill.Ref));
    }

    /// <summary>CGCharSkillBlock::AddGrantedSkill (sub_59EA40): a skill of the game (state 3, no record); false when unknown.</summary>
    private bool AddGrantedSkill(uint dwSkillID, ReferenceData refData)
    {
        RefSkill? skill = refData.FindSkill(dwSkillID);
        if (skill == null)
            return false;
        _skills.TryAdd(dwSkillID, new LearnedSkill(null, SkillState.Granted, skill));
        return true;
    }

    /// <summary>
    /// CGCharSkillBlock::RebuildSkillLists (sub_59D610): the masteries that are not unusable; for
    /// each skill not hidden and shown in the window (UI_SkillColumn not 0xFF) the highest level of
    /// its chain of learned next levels, once.
    /// </summary>
    public void RebuildLists(SkillLevels levels)
    {
        _masteryList.Clear();
        foreach (Mastery mastery in _masteries.Values)
        {
            if (mastery.State != MasteryUnusable)
                _masteryList.Add(unchecked((uint)mastery.Ref.ID));
        }

        _skillList.Clear();
        foreach (LearnedSkill learned in _skills.Values)
        {
            if (learned.State == SkillState.Hidden || learned.Ref.UISkillColumn == 0xFF)
                continue;
            uint dwID = unchecked((uint)learned.Ref.ID);
            RefSkill level = learned.Ref;
            while (levels.NextLevel(level) is { } next)
            {
                if (!_skills.ContainsKey(unchecked((uint)next.ID)))
                    break;
                dwID = unchecked((uint)next.ID);
                if (levels.NextLevel(next) == null)
                    break;
                level = next;
            }
            if (!_skillList.Contains(dwID))
                _skillList.Add(dwID);
        }
    }

    /// <summary>
    /// CGCharSkillBlock::WriteSkillListToStream (sub_59E570): 0, then 1 + mastery ID + level for each
    /// usable mastery, 2; 0, then 1 + skill ID + 1 for each listed skill, 2.
    /// </summary>
    public void WriteSkillList(ByteStream stream)
    {
        stream.WriteByte(0);
        foreach (uint dwMasteryID in _masteryList)
        {
            InstanceSkillMastery record = _masteries[dwMasteryID].Record;
            stream.WriteByte(1).WriteDword(unchecked((uint)record.MasteryID)).WriteByte(record.Level);
        }
        stream.WriteByte(2);
        stream.WriteByte(0);
        foreach (uint dwSkillID in _skillList)
            stream.WriteByte(1).WriteDword(dwSkillID).WriteByte(1);
        stream.WriteByte(2);
    }

}
