using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Skills;

// The engagement of a skill an item grants (CGCharSkillBlock::GrantSkill sub_5A1C10, ZoeZoeRnd.cpp).
public sealed partial class SkillEngine
{
    /// <summary>
    /// The passive part of CGCharSkillBlock::GrantSkill (sub_5A1C10): a skill without activity
    /// (Basic_Activity 0) gets a new action (the skill, target flag 0) that its handler engages
    /// (event 3). Nothing for a skill with activity or one the skill table does not have.
    /// </summary>
    internal void EngageGrantedSkill(CharacterObject owner, uint dwSkillID)
    {
        if (Table.Find(dwSkillID) is not { } skill || skill.Ref.BasicActivity != 0)
            return;
        SkillTargetBlock targets = new() { SkillID = skill.ID, Flag = 0 };
        HandleAction(3, owner, new SkillAction(targets, new SkillActionData(skill, ActionIds)));
    }
}
