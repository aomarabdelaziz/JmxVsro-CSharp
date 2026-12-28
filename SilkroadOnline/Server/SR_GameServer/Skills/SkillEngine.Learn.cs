using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Skills;

// The learning of skills and masteries of a player (CGCharSkillBlock, ZoeZoeRnd.cpp) and the
// skill-manage database job they post (AQ_SkillManager).
public sealed partial class SkillEngine
{
    /// <summary>The answer of a learned skill (0xB0A1).</summary>
    public const ushort MsgLearnSkillAck = 0xB0A1;
    /// <summary>The answer of a raised mastery (0xB0A2).</summary>
    public const ushort MsgRaiseMasteryAck = 0xB0A2;
    /// <summary>The answer of a withdrawn skill (0xB202).</summary>
    public const ushort MsgWithdrawSkillAck = 0xB202;
    /// <summary>The answer of a withdrawn mastery (0xB203).</summary>
    public const ushort MsgWithdrawMasteryAck = 0xB203;

    /// <summary>The results of CanLearnSkill (the low word, 0x34xx).</summary>
    public static class LearnResult
    {
        /// <summary>The skill can be learned.</summary>
        public const ushort Ok = 0x3400;
        /// <summary>A required mastery is missing.</summary>
        public const ushort NoMastery = 0x3401;
        /// <summary>A required mastery level is too low.</summary>
        public const ushort MasteryLevel = 0x3402;
        /// <summary>Too little strength.</summary>
        public const ushort Strength = 0x3403;
        /// <summary>Too little intellect.</summary>
        public const ushort Intellect = 0x3404;
        /// <summary>The skill is of the other race.</summary>
        public const ushort Race = 0x3405;
        /// <summary>Not the next level of the group, or a required skill is missing.</summary>
        public const ushort Level = 0x3406;
        /// <summary>A required skill level is too low.</summary>
        public const ushort SkillLevel = 0x3407;
        /// <summary>The skill cannot be learned (unknown, not a player, no SP cost, the job not posted).</summary>
        public const ushort Failed = 0x3409;
        /// <summary>Too few skill points.</summary>
        public const ushort SkillPoints = 0x340A;
        /// <summary>A first level skill that is not level 1: the learn abuser (disconnected).</summary>
        public const ushort Abuser = 0x340C;
    }

    /// <summary>The errors of RaiseMastery (0xB0A2 {2, error}).</summary>
    public static class MasteryError
    {
        /// <summary>No such mastery, an amount other than 1, or an unknown country.</summary>
        public const ushort Invalid = 0x3801;
        /// <summary>Too few skill points.</summary>
        public const ushort SkillPoints = 0x3802;
        /// <summary>The job could not be posted.</summary>
        public const ushort Failed = 0x3803;
        /// <summary>The mastery would pass the character level.</summary>
        public const ushort Level = 0x3804;
        /// <summary>The mastery limit of the country.</summary>
        public const ushort Limit = 0x3805;
    }

    /// <summary>The mastery limit of the Chinese (country 0): 330 levels.</summary>
    public const int MasteryLimitChinese = 330;
    /// <summary>The mastery limit of the Europeans (country 1): 240 levels (and twice the level).</summary>
    public const int MasteryLimitEuropean = 240;
    /// <summary>The level data rows the mastery cost reads stop above level 120.</summary>
    public const int MasteryCostMaxLevel = 120;

    /// <summary>The log operations of the learning (LogChar 26 a mastery, 27 a skill).</summary>
    public const byte LogOpRaiseMastery = 26, LogOpLearnSkill = 27;

    /// <summary>
    /// The post of a skill-manage job (GameDBJob_Post (job, 1): the second overlap task); null posts
    /// to the main process. Tests set it to run the job by hand.
    /// </summary>
    public Func<OverlapJobLocal, bool>? SkillJobPoster { get; set; }

    /// <summary>
    /// GameDBJob_Post (job, 1) of an AQ_SkillManager (<see cref="SkillManageJob"/>): false (the job
    /// released) when it is not posted.
    /// </summary>
    public bool PostSkillManage(PlayerCharacter player, int nOp, uint dwSkillID, uint dwValue)
    {
        GameServices services = _game.Services;
        SkillManageJob job = SkillManageJob.Create(services.HasMain ? services.Main.MainTask : null, services.Queries,
                                                   _game, _game.CountQuery, player, nOp, dwSkillID, dwValue);
        bool bPosted = SkillJobPoster != null
            ? SkillJobPoster(job)
            : services.HasMain && services.Main.PostJobToTask(job, services.Main.OverlapTasks[1]);
        if (!bPosted)
            job.ReturnToPool();
        return bPosted;
    }

    /// <summary>
    /// CGCharSkillBlock::OnSkillManage (sub_59EDC0): the answer of a skill-manage job. A failure
    /// disconnects the player (reason 4); a success answers {1, ...}: operations 1 / 3 the ID and
    /// the value as a byte, operation 0 (or a value) the value as a DWORD, otherwise the ID; then the
    /// stats. An unknown operation asserts.
    /// </summary>
    public void OnSkillManage(PlayerCharacter player, int nOp, bool bSuccess, uint dwSkillID, uint dwValue)
    {
        ushort wOpcode;
        switch (nOp)
        {
            case SkillManageJob.OpLearnSkill:
                wOpcode = MsgLearnSkillAck;
                break;
            case SkillManageJob.OpRaiseMastery:
                wOpcode = MsgRaiseMasteryAck;
                break;
            case SkillManageJob.OpWithdrawSkill:
                wOpcode = MsgWithdrawSkillAck;
                break;
            case SkillManageJob.OpWithdrawMastery:
                wOpcode = MsgWithdrawMasteryAck;
                break;
            default:
                Diagnostics.AssertFail("CGCharSkillBlock::OnSkillManage: operation " + nOp);
                return;
        }
        if (!bSuccess)
        {
            _game.DisconnectPlayer(player, 4);
            return;
        }
        if (player.AllocClientMsg(wOpcode) is { } msg)
        {
            msg.WriteByte(1);
            if (nOp == SkillManageJob.OpRaiseMastery || nOp == SkillManageJob.OpWithdrawMastery)
                msg.WriteUInt32(dwSkillID).WriteByte(unchecked((byte)dwValue));
            else if (nOp == SkillManageJob.OpLearnSkill || dwValue != 0)
                msg.WriteUInt32(dwValue);
            else
                msg.WriteUInt32(dwSkillID);
            player.SendClientMsg(msg);
        }
        player.SendCharStats();
    }

    /// <summary>
    /// CGCharSkillBlock::CanLearnSkill (sub_59E450): an unknown skill asserts (0x3409), as does a
    /// skill without an SP cost; the required masteries and their levels, the strength and intellect
    /// (the parameters truncated), the race (3 both), the next level of the group (no learned level:
    /// it must be level 1, else <see cref="LearnResult.Abuser"/>), the required skills and their
    /// levels, then the skill points (unsigned).
    /// </summary>
    public ushort CanLearnSkill(PlayerCharacter player, uint dwSkillID)
    {
        ReferenceData refData = _game.Services.RefData;
        if (refData.FindSkill(dwSkillID) is not { } skill)
        {
            Diagnostics.AssertFail("CGCharSkillBlock::CanLearnSkill: unknown skill");
            return LearnResult.Failed;
        }
        if (skill.ReqLearnSP == 0)
            return LearnResult.Failed;

        PlayerSkills skills = player.Skills;
        ReadOnlySpan<int> anMastery = [skill.ReqCommonMastery1, skill.ReqCommonMastery2];
        ReadOnlySpan<byte> abyMasteryLevel = [skill.ReqCommonMasteryLevel1, skill.ReqCommonMasteryLevel2];
        for (int i = 0; i < 2; ++i)
        {
            if (anMastery[i] == 0)
                continue;
            if (skills.FindMastery(unchecked((uint)anMastery[i])) is not { } mastery)
                return LearnResult.NoMastery;
            if (abyMasteryLevel[i] > mastery.Record.Level)
                return LearnResult.MasteryLevel;
        }
        if (skill.ReqCommonStr != 0 && (ushort)skill.ReqCommonStr > (int)player.GetParam(ParamID.Strength))
            return LearnResult.Strength;
        if (skill.ReqCommonInt != 0 && (ushort)skill.ReqCommonInt > (int)player.GetParam(ParamID.Intellect))
            return LearnResult.Intellect;

        byte byRace = skill.ReqLearnRace;
        if (byRace != 3 && byRace != (player.Ref?.Country ?? 0))
            return LearnResult.Race;

        if (skills.FindTopSkillOfGroup(skill.GroupID, refData) is { } learned)
        {
            if (learned.BasicLevel + 1 != skill.BasicLevel)
                return LearnResult.Level;
        }
        else if (skill.BasicLevel != 1)
        {
            return LearnResult.Abuser;
        }

        ReadOnlySpan<int> anReqSkill = [skill.ReqLearnSkill1, skill.ReqLearnSkill2, skill.ReqLearnSkill3];
        ReadOnlySpan<byte> abyReqLevel = [skill.ReqLearnSkillLevel1, skill.ReqLearnSkillLevel2, skill.ReqLearnSkillLevel3];
        for (int i = 0; i < 3; ++i)
        {
            if (anReqSkill[i] == 0)
                continue;
            if (skills.FindTopSkillOfGroup(anReqSkill[i], refData) is not { } req)
                return LearnResult.Level;
            if (abyReqLevel[i] > req.BasicLevel)
                return LearnResult.SkillLevel;
        }
        if (unchecked((uint)player.Record.RemainSkillPoint) < unchecked((uint)skill.ReqLearnSP))
            return LearnResult.SkillPoints;
        return LearnResult.Ok;
    }

    /// <summary>
    /// CGCharSkillBlock::LearnSkill (sub_59BFE0): <see cref="LearnResult.Abuser"/> logs "Skill
    /// Learn Abuser!!" and disconnects. A learnable skill replaces its learned previous level (its
    /// actions end: event 6, 0xB072 {1, ID} to the region for 3, the parameters go), gets a new
    /// record (enabled), the lists are rebuilt and a passive skill is engaged (event 3). With the
    /// skill-manage job (operation 0, previous ID, skill ID) posted the skill points are paid, the
    /// player is saved (0x80) and the learning logged (27 "SP,remaining SP"); the answer comes from
    /// the job. Otherwise 0xB0A1 {2, result} (0x3409 when the job was not posted).
    /// </summary>
    /// <remarks>
    /// The original changes the skills before the post and keeps them when the post fails; so does
    /// the port.
    /// </remarks>
    public void LearnSkill(PlayerCharacter player, uint dwSkillID)
    {
        ushort wResult = CanLearnSkill(player, dwSkillID);
        if (wResult == LearnResult.Abuser)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Skill Learn Abuser!! (CharName : {player.Name}, SkillID : {unchecked((int)dwSkillID)})");
            _game.DisconnectPlayer(player, 4);
            return;
        }
        if (wResult == LearnResult.Ok)
        {
            RefSkill skill = _game.Services.RefData.FindSkill(dwSkillID)!;
            SkillLevels levels = _game.SkillLevels;
            PlayerSkills skills = player.Skills;
            uint dwPrevID = 0;
            if (levels.PrevLevel(skill) is { } prev && skills.FindLearned(unchecked((uint)prev.ID)) != null)
            {
                dwPrevID = unchecked((uint)prev.ID);
                EndActionsOfSkill(player, dwPrevID);
                skills.RemoveLearned(dwPrevID);
            }

            InstanceSkill record = new();
            record.InitData();
            record.CharID = unchecked((int)player.Record.CharID);
            record.SkillID = unchecked((int)dwSkillID);
            record.Enable = 1;
            record.ClearAllDirty();
            skills.AddLearned(record, skill);
            skills.RebuildLists(levels);
            if (skill.BasicActivity == 0 && Table.Find(dwSkillID) is { } data)
            {
                SkillTargetBlock targets = new() { SkillID = data.ID, Flag = 0 };
                HandleAction(3, player, new SkillAction(targets, new SkillActionData(data, ActionIds)));
            }

            if (PostSkillManage(player, SkillManageJob.OpLearnSkill, dwPrevID, dwSkillID))
            {
                player.OffsetSkillPoint(-skill.ReqLearnSP, 0);
                _game.BackupPlayer(player, 0x80);
                string desc = string.Create(CultureInfo.InvariantCulture, $"{skill.ReqLearnSP},{player.Record.RemainSkillPoint}");
                _game.Services.Log.LogChar(desc, player, LogOpLearnSkill, dwPrevID, dwSkillID);
                return;
            }
            wResult = LearnResult.Failed;
        }
        player.SendError(MsgLearnSkillAck, wResult);
    }

    /// <summary>
    /// The actions of a skill end (the loops of LearnSkill / WithdrawSkill over m_listBuff): event 6
    /// (3: 0xB072 {1, ID} to the region), the skill's parameters and the action's go, the action is
    /// released and leaves the list. <paramref name="bKeepTargetHeld"/>: the actions held as the
    /// target (SKILL_HOLDER_TARGET, a buff another caster put on the owner) stay, as in WithdrawSkill
    /// (ZoeZoeRnd.cpp:6917) and RemoveGrantedSkill; LearnSkill ends them too.
    /// </summary>
    internal void EndActionsOfSkill(CharacterObject owner, uint dwSkillID, bool bKeepTargetHeld = false)
    {
        List<SkillAction> actions = owner.SkillBlock.Actions;
        for (int i = 0; i < actions.Count;)
        {
            SkillAction action = actions[i];
            if (action.Data.Skill.ID != dwSkillID || (bKeepTargetHeld && action.Data.Holder == SkillHolder.Target))
            {
                ++i;
                continue;
            }
            if (HandleAction(6, owner, action) == 3)
                SendActionEnd(owner, action.Data.ActionID);
            RemoveSkillParams(owner, action.Data.Skill);
            owner.Params.RemoveFromAllAndNotify(action.ParamKey);
            action.Release(ActionIds);
            actions.RemoveAt(i);
        }
    }

    /// <summary>
    /// CGCharSkillBlock::RaiseMastery (sub_59C4E0): a known usable mastery and an amount of 1
    /// (0x3801 otherwise); the country limit (Chinese 330 levels, Europeans 240 and twice the level,
    /// another country 0x3801: 0x3805); the character level (0x3804). Level 0 becomes 1 for free;
    /// another level costs the mastery SP of the level data (Exp_M, up to level 120), paid only when
    /// the player has them (0x3802). The level goes up, the experience rates change, the masteries
    /// are saved (0x20), and the skill-manage job (operation 1, mastery, new level) is posted (0x3803
    /// otherwise); a cost is paid, saved (0x80) and logged (26 "SP,remaining SP"). 1 on success
    /// (the answer comes from the job), 0 after an error answer (0xB0A2 {2, error}).
    /// </summary>
    public int RaiseMastery(PlayerCharacter player, uint dwMasteryID, byte byAmount)
    {
        PlayerSkills skills = player.Skills;
        if (skills.FindMastery(dwMasteryID) is not { } entry || byAmount != 1)
            return SendMasteryError(player, MasteryError.Invalid);

        byte byCountry = player.Ref?.Country ?? 0;
        if (byCountry == 0)
        {
            if (byAmount + skills.SumMasteryLevels() > MasteryLimitChinese)
                return SendMasteryError(player, MasteryError.Limit);
        }
        else if (byCountry == 1)
        {
            int nSum = byAmount + skills.SumMasteryLevels();
            if (nSum > MasteryLimitEuropean)
                return SendMasteryError(player, MasteryError.Limit);
            int nLevel = player.Level;
            if (nLevel + nLevel < nSum)
                return SendMasteryError(player, MasteryError.Limit);
        }
        else if (byCountry != 2)
        {
            return SendMasteryError(player, MasteryError.Invalid);
        }

        InstanceSkillMastery record = entry.Record;
        if (byAmount + record.Level > player.Level)
            return SendMasteryError(player, MasteryError.Level);
        int nCost = 0;
        byte byLevel = record.Level;
        if (byLevel != 0)
        {
            for (int nCur = byLevel; nCur < byLevel + byAmount && nCur <= MasteryCostMaxLevel; ++nCur)
            {
                if (_game.Services.RefData.GetLevelData(nCur) is { } row)
                    nCost += row.Exp_M;
                else
                    Diagnostics.AssertFail("CGCharSkillBlock::RaiseMastery: no level data " + nCur);
            }
            if (unchecked((uint)nCost) > unchecked((uint)player.Record.RemainSkillPoint))
                return SendMasteryError(player, MasteryError.SkillPoints);
            record.Level = (byte)(record.Level + 1);
        }
        else
        {
            record.Level = 1;
        }
        record.ClearAllDirty();
        player.UpdateExpRates();
        _game.BackupPlayer(player, 0x20);
        if (!PostSkillManage(player, SkillManageJob.OpRaiseMastery, unchecked((uint)record.MasteryID), record.Level))
            return SendMasteryError(player, MasteryError.Failed);
        if (nCost > 0)
        {
            player.OffsetSkillPoint(-nCost, 0);
            _game.BackupPlayer(player, 0x80);
            string desc = string.Create(CultureInfo.InvariantCulture, $"{nCost},{player.Record.RemainSkillPoint}");
            _game.Services.Log.LogChar(desc, player, LogOpRaiseMastery, unchecked((uint)record.MasteryID), record.Level);
        }
        return 1;
    }

    /// <summary>SendMasteryError (ZoeZoeRnd.cpp:373): 0xB0A2 {2, error}; 0 for the caller.</summary>
    private static int SendMasteryError(PlayerCharacter player, ushort wError)
    {
        player.SendError(MsgRaiseMasteryAck, wError);
        return 0;
    }
}
