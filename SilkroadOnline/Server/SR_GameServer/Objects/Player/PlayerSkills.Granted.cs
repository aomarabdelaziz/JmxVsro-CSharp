using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Player;

// The skills an item grants (CGCharSkillBlock::AddGrantedSkill / GrantSkill / RemoveSkill,
// ZoeZoeRnd.cpp): the socket stones and the plus bonus of a devil spirit.
public sealed partial class PlayerSkills
{
    /// <summary>
    /// The map insert of CGCharSkillBlock::AddGrantedSkill (sub_59EA40) / GrantSkill (sub_5A1C10):
    /// the skill joins the learned skills in state 3 (granted, no record); an entry of the ID that
    /// is already there stays (false).
    /// </summary>
    internal bool AddGranted(uint dwSkillID, RefSkill skill) =>
        _skills.TryAdd(dwSkillID, new LearnedSkill(null, SkillState.Granted, skill));
}
