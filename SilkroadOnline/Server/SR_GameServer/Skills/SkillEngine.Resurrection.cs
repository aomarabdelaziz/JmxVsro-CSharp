using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

// The resurrection of a 'resu' skill (sSkillActor::ApplyEffects, CalcResurrectionExp,
// ZoeZoeRnd.cpp) and the question it asks (trs_wait_response 4 / 8, Transaction.cpp).
public sealed partial class SkillEngine
{
    /// <summary>The wait-response query type of a resurrection.</summary>
    public const byte QueryResurrect = 4;
    /// <summary>The wait-response query type of a resurrection with an 'rmut' skill.</summary>
    public const byte QueryResurrectSkill = 8;

    /// <summary>
    /// 'resu' (sSkillActor::ApplyEffects): every dead player of the targets up to level 'resu' [0]
    /// is asked to accept the resurrection (trs_wait_response 4, or 8 with 'rmut' [0] as the skill
    /// used after it). Accepting brings back the experience of <see cref="CalcResurrectionExp"/>
    /// and the HP / MP of 'heal' ([0] + [1] percent of the maximum HP, [2] + [3] percent of the MP).
    /// </summary>
    private void PostResurrections(CharacterObject chr, SkillData skill, SkillTargetBlock targets)
    {
        SkillParams p = skill.Params;
        foreach (SkillTarget entry in targets.Targets)
        {
            if (FindChar(entry.GameID) is not PlayerCharacter pc || pc.LifeState != 2)
                continue;
            if ((uint)pc.Level > p.GetU(SkillSlot.Resu, 0))
                continue;
            int nHP = 0, nMP = 0;
            if (p.Has(SkillSlot.Heal))
            {
                int nMaxHP = pc.MaxHP;
                int nMaxMP = pc.MaxMP;
                nHP = p.Get(SkillSlot.Heal, 0) - (int)(unchecked(p.GetU(SkillSlot.Heal, 1) * (uint)nMaxHP) / -100.0);
                nMP = p.Get(SkillSlot.Heal, 2) - (int)(unchecked(p.GetU(SkillSlot.Heal, 3) * (uint)nMaxMP) / -100.0);
            }
            uint dwExp = CalcResurrectionExp(pc, p.GetU(SkillSlot.Resu, 1));
            if (p.Has(SkillSlot.Rmut))
                WaitResponse.Post(_game, QueryResurrectSkill, dwExp, pc, chr.GameID, 0, unchecked((uint)nHP), unchecked((uint)nMP), p.GetU(SkillSlot.Rmut, 0));
            else
                WaitResponse.Post(_game, QueryResurrect, dwExp, pc, chr.GameID, 0, unchecked((uint)nHP), unchecked((uint)nMP), 0);
        }
    }

    /// <summary>
    /// CalcResurrectionExp: 'resu' [1] percent (half for a murderer, PK state 2) of the lost
    /// experience (its absolute value), rounded up past 0.000001, in the original's float maths.
    /// </summary>
    internal static uint CalcResurrectionExp(PlayerCharacter pc, uint dwPercent)
    {
        float fRate = (float)(dwPercent / 100.0);
        if (pc.PKState == 2)
            fRate = (float)(fRate * 0.5);
        int nLost = unchecked((int)pc.LostExp);
        float fExp = (float)(Math.Abs((long)nLost) * (double)fRate);
        uint dwExp = unchecked((uint)(long)fExp);
        float fFraction = (float)(fExp - (double)dwExp);
        if (fFraction > 0.000001f)
            ++dwExp;
        return dwExp;
    }
}

/// <summary>
/// trs_wait_response 4 / 8 (Transaction.cpp): the question of a resurrection goes only to a dead
/// target. A dead target that accepts is logged (0x15, 3, the caster), returns to town in place
/// (mode 1), gets the experience back, the HP / MP, the 'rmut' skill, and a camp leader's honor
/// buffs are refreshed. A timeout or failure does nothing.
/// </summary>
public sealed class ResurrectionWaitQuery : IWaitResponseQuery
{
    // The char log operation of a resurrection.
    private const byte LogOpResurrect = 0x15;

    /// <inheritdoc/>
    public ushort TimeoutError => 0;

    /// <inheritdoc/>
    public bool WriteQuestion(Game game, WaitResponse job, PlayerCharacter target, Msg msg) => target.LifeState == 2;

    /// <inheritdoc/>
    public void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer)
    {
        if (byAnswer == 0 || target.LifeState != 2 || target is not PlayerCharacter pc)
            return;
        game.Services.Log.LogChar(null, pc, LogOpResurrect, 3, job.Requester);
        pc.ReturnToTown(game, 1);
        if (job.Param1 != 0)
            pc.OffsetExpPoint(game, 0, job.Param1, 0, false);
        if (job.Param2 != 0 || job.Param3 != 0)
            pc.Recover(unchecked((int)job.Param2), unchecked((int)job.Param3), 8);
        if (job.Param4 != 0)
        {
            if (game.Services.RefData.FindSkill(job.Param4) != null)
                game.SkillEngine.UseSkill(pc, job.Param4);
            else
                Diagnostics.AssertFail("trs_wait_response::OnSuccess: unknown rmut skill");
        }
        if (pc.TrainingCamp is { } camp && camp.IsMemberLeader(pc.CharID))
            camp.RefreshLeaderHonorBuffs();
    }

    /// <inheritdoc/>
    public void OnTargetGone(Game game, WaitResponse job)
    {
    }

    /// <inheritdoc/>
    public void OnFailed(Game game, WaitResponse job, ushort wError)
    {
    }
}
