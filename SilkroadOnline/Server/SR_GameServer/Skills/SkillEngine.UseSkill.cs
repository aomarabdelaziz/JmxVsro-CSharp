using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Skills;

// CGCharSkillBlock::UseSkill (sub_59B8D0, ZoeZoeRnd.cpp:6624): a skill the game casts for a
// character (the buffs of the items, server events, arenas, flag worlds, training camps, sieges).
public sealed partial class SkillEngine
{
    /// <summary>The cast state of a buff UseSkill starts (0x3000).</summary>
    public const ushort UseSkillCastState = 0x3000;
    /// <summary>The target flag of a UseSkill cast (0x20).</summary>
    public const byte UseSkillTargetFlag = 0x20;

    private static int s_nSummonNoted;

    /// <summary>
    /// CGCharSkillBlock::UseSkill (sub_59B8D0). A skill with 'cbuf' and 'dura' becomes a timed job
    /// of category 0 of a player (the skill ID, dura / 1000 seconds, the item serial). Otherwise
    /// the pre-engage checks (CheckSkillPreEngageCondition_2, kind 0xFFFF; an error goes to the
    /// owner as 0xB070 {2, error}); an 'msch' skill takes <paramref name="dwValue"/> as its
    /// transform value. The buff action (target flag 0x20, cast state 0x3000, stage 1) joins the
    /// block, the cast start and the result {1} are sent, and the action gets a fresh parameter
    /// block (no costs). False when the skill is null or a step fails.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the NPC an 'efr3' skill summons (CGObjFactory::CreateNPC with the summon
    /// init, and the 'lnks' link to it): such a skill fails here.
    /// </remarks>
    public bool UseSkill(CharacterObject owner, SkillData? skill, long nItemSerial, uint dwValue)
    {
        if (skill == null)
            return false;
        SkillParams p = skill.Params;
        if (p.Has(SkillSlot.Cbuf) && p.Has(SkillSlot.Dura))
        {
            if (owner is not PlayerCharacter player)
                return false;
            int nSeconds = unchecked((int)((uint)p.Get(SkillSlot.Dura) / 1000));
            return player.TimedJobMgr.AddJob(_game, 0, unchecked((int)skill.ID), nSeconds, 0, 0, 0, 0, 0, nItemSerial, 0);
        }

        SkillTargetBlock targets = new() { Flag = UseSkillTargetFlag, MainTargetID = 0, TargetID = 0, SkillID = skill.ID };
        if (p.Has(SkillSlot.Msch))
            targets.MschValue = dwValue;
        ushort wError = CheckPreEngage(owner, targets, 0xFF, null);
        if (wError != 0)
        {
            SendError(owner, wError);
            return false;
        }

        if (p.Has(SkillSlot.Efr3))
        {
            if (Interlocked.Exchange(ref s_nSummonNoted, 1) == 0)
                Util.Diagnostics.Log(LogFlags.Notify, "Not ported yet: the NPC a used 'efr3' skill summons (CGCharSkillBlock::UseSkill, CGObjFactory::CreateNPC)");
            return false;
        }

        SkillActionData data = new(skill, ActionIds) { HPCost = 0, MPCost = 0, HwanCost = 0 };
        SkillAction action = new(targets, data) { CastState = UseSkillCastState, StartTick = Now, Stage = 1 };
        owner.SkillBlock.AddAction(action);
        SendCastStart(owner, action.Data, action.CastState, action.Targets);
        SendResult(owner, 1, 0, action.Data.ActionID, false);
        // The original gives the action a new parameter block (its own action ID) after the result
        // and deletes the first one.
        SkillActionData first = action.Data;
        action.Data = new SkillActionData(skill, ActionIds) { HPCost = 0, MPCost = 0, HwanCost = 0 };
        first.Release(ActionIds);
        return true;
    }

    /// <summary>
    /// UseSkill of the skill of the ID (the callers pass FindRefSkill / the reference skill); false
    /// for an unknown ID.
    /// </summary>
    public bool UseSkill(CharacterObject owner, uint dwSkillID, long nItemSerial = 0, uint dwValue = 0) =>
        UseSkill(owner, Table.Find(dwSkillID), nItemSerial, dwValue);
}
