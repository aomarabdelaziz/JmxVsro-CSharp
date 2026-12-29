using JmxVsro.GameServer.Skills;

namespace JmxVsro.GameServer.Objects.Npc;

// The skills of a pet that changes its reference (CGObjPC::MutateCOS).
public abstract partial class NpcObject
{
    /// <summary>
    /// CGCharSkillBlock::ResetDefaultSkills (sub_59EB30, ZoeZoeRnd.cpp:6386): the skills are
    /// emptied, then the reference's DefaultSkill 1 .. 10 that exist are learned (a skill already
    /// learned is not added twice).
    /// </summary>
    public void ResetDefaultSkills(SkillTable table)
    {
        _learnedSkills.Clear();
        if (RefChar is not { } refChar)
            return;
        for (int i = 0; i < 10; ++i)
        {
            uint dwSkillID = unchecked((uint)refChar.DefaultSkill[i]);
            if (dwSkillID != 0 && table.Find(dwSkillID) != null)
                _learnedSkills.Add(dwSkillID);
        }
    }
}
