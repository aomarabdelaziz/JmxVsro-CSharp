using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.Social.TrainingCamps;
using JmxVsro.ServerCommon.TrainingCamp;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The experience of a player (GObjPC.cpp: GainKillExp slot 420, OffsetExpPoint slot 92, SetLevel
// sub_4E4D90, OffsetSkillPoint; GObjPC_MsgHandler.cpp: InvestStatPoints 0x511470, SetAutoInvest
// 0x518B80).
public sealed partial class PlayerCharacter
{
    /// <summary>The level up notice (0x3054) to the region: the game ID.</summary>
    public const ushort MsgLevelUp = 0x3054;
    /// <summary>The experience message (0x3056) to the player.</summary>
    public const ushort MsgExp = 0x3056;
    /// <summary>The auto invest notice (0xB402) to the region: the game ID and the setting.</summary>
    public const ushort MsgAutoInvest = 0xB402;

    /// <summary>LEVEL_CAP_EXP: the experience stops one short of the next level at 110.</summary>
    public const byte LevelCapExp = 110;
    /// <summary>LEVEL_NO_EXP: from 140 the experience changes no level.</summary>
    public const byte LevelNoExp = 140;
    /// <summary>SKILL_EXP_PER_POINT: the skill experience of one skill point.</summary>
    public const int SkillExpPerPoint = 400;
    /// <summary>STAT_POINTS_PER_LEVEL: the stat points of a new level.</summary>
    public const int StatPointsPerLevel = 5;

    // The parameters of the kill experience (the bonus percents of flag 1, the premium SP of flags 1 / 2).
    private const ushort ParamKillExpBonus = 0x100, ParamKillSpBonus = 0x102, ParamKillExpBonus2 = 0xBA,
                         ParamKillSpBonus2 = 0xCA, ParamKillPremiumSp = 0xC2;
    private const byte LevelAutoInvest = 19, LevelFineRatio = 50;
    private const int LevelSaveEachSp = 74;

    /// <summary>KILL_CAMP_CAP_RATE: the camp bonus of a kill is at most this part of the gain.</summary>
    public const double KillCampCapRate = (double)0.3f;
    /// <summary>KILL_CAMP_PERCENT_RATE: the part of the damage percent a trainee saves up.</summary>
    public const double KillCampPercentRate = (double)0.1f;
    /// <summary>KILL_CAMP_PERCENT_MAX: the most a kill saves up.</summary>
    public const uint KillCampPercentMax = 30;

    /// <summary>+m_dwLostExp: the experience the last negative offset took (as a DWORD).</summary>
    public uint LostExp { get; internal set; }

    /// <summary>
    /// CGObjPC::GainKillExp (slot 420, 0x4EA6A0): the experience and skill experience of
    /// <paramref name="dwDamage"/> on <paramref name="target"/> (CalcExp / CalcSkillExp) scaled by
    /// <paramref name="fRate"/>; flag 2 adds the experience ratio of the settings (the party one
    /// for a party member), flag 1 the bonus parameters, flags 1 / 2 the premium skill experience
    /// (at most 100 %); the event bonuses follow (<see cref="OffsetExpPoint"/>).
    /// </summary>
    /// <remarks>
    /// A camp member that is no mentor gets the training camp part: the damage's percent of the
    /// full experience times 0.1 (at most 30) is saved up (<see cref="OnGainExpInCamp"/>); with
    /// donor buffs the points taken are a percent bonus of the gain, each part capped at 0.3 of the
    /// unscaled gain; without points left the donor buff ends (kind 5). The camp values {donor,
    /// saved points, points left} go with 0x3056. The gold pet shares the kill afterwards, also
    /// when nothing is gained (<see cref="Cos.CosManager.ShareExpWithGoldPet"/>).
    /// </remarks>
    public void GainKillExp(Game game, CharacterObject target, uint dwDamage, float fRate, int nFlags)
    {
        if (dwDamage == 0)
            return;
        long nPartyExp = 0, nPartySP = 0, nBonusExp = 0, nBonusSP = 0;
        int nExpBonus = 0, nSpBonus = 0;
        if ((nFlags & 1) != 0)
        {
            nExpBonus = (int)GetParam(ParamKillExpBonus);
            nSpBonus = (int)GetParam(ParamKillSpBonus);
            nExpBonus += (int)GetParam(ParamKillExpBonus2);
            nSpBonus += (int)GetParam(ParamKillSpBonus2);
        }
        long nPremium = 0;
        if ((nFlags & 3) != 0)
            nPremium = (int)GetParam(ParamKillPremiumSp);

        float fDamage = dwDamage;
        long nExp = unchecked((long)game.Formulae.CalcExp(target, out float fFullExp, this, fDamage));
        int nSP = game.Formulae.CalcSkillExp(this, target, fDamage);
        float fExp = nExp;
        uint dwExpCap = unchecked((uint)(long)(fExp * KillCampCapRate));
        float fSP = nSP;
        uint dwSPCap = unchecked((uint)(long)(fSP * KillCampCapRate));
        long nDamageExp = nExp;
        if (nExp > 0 || nSP > 0)
            GainKillExpParts(game, target, ref nExp, ref nSP, fExp, fSP, fRate, nFlags, nExpBonus, nSpBonus, nPremium,
                             fFullExp, nDamageExp, dwExpCap, dwSPCap, ref nPartyExp, ref nPartySP, ref nBonusExp, ref nBonusSP);
        CosMgr.ShareExpWithGoldPet(game, target, dwDamage, fRate, nExpBonus, nSpBonus, unchecked((byte)nFlags));
    }

    // The gain of GainKillExp (nExp / nSP above 0): the rate, the bonuses, the camp part, then OffsetExpPoint.
    private void GainKillExpParts(Game game, CharacterObject target, ref long nExp, ref int nSP, float fExp, float fSP,
                                  float fRate, int nFlags, int nExpBonus, int nSpBonus, long nPremium, float fFullExp,
                                  long nDamageExp, uint dwExpCap, uint dwSPCap, ref long nPartyExp, ref long nPartySP,
                                  ref long nBonusExp, ref long nBonusSP)
    {
        nExp = (long)((double)fExp * fRate);
        nSP = (int)((double)fSP * fRate);
        GameConfig config = game.Services.Config;
        if ((nFlags & 2) != 0)
        {
            float fRatio = PartyID != 0 ? config.ExpRatioParty : config.ExpRatio;
            if (fRatio >= 1.01f)
            {
                nPartyExp = (long)(nExp * (fRatio - 1.0));
                nPartySP = (int)((fRatio - 1.0) * nSP);
            }
        }
        if (nExpBonus > 0 || nSpBonus > 0)
        {
            nBonusExp = (long)(nExpBonus / 100.0 * nExp);
            nBonusSP = (int)(nSpBonus / 100.0 * nSP);
        }
        long nPremiumSP = 0;
        if (nPremium >= 0)
        {
            if (nPremium >= 100)
                nPremium = 100;
            if (nPremium != 0)
                nPremiumSP = (long)(nPremium / 100.0 * nSP);
        }
        nPartyExp = Math.Max(nPartyExp, 0);
        nPartySP = Math.Max(nPartySP, 0);
        nBonusExp = Math.Max(nBonusExp, 0);
        nBonusSP = Math.Max(nBonusSP, 0);
        nExp += nBonusExp + nPartyExp;
        nSP += unchecked((int)nPartySP + (int)nPremiumSP + (int)nBonusSP);
        if (config.ServerEventExpBonus > 0f)
            nExp += (long)(config.ServerEventExpBonus * (double)nExp);
        if (config.ServerEventSPBonus > 0f)
            nSP += (int)(config.ServerEventSPBonus * (double)nSP);

        // A trainee of a training camp: the camp bonus, at most 30% of the experience.
        uint dwCampPercent = 0, dwCampDone = 0, dwCampValue = 0;
        if (TrainingCamp?.FindMember(CharID) is { IsMentor: false } member)
        {
            dwCampPercent = unchecked((uint)(long)(nDamageExp / (double)fFullExp * 100.0 * KillCampPercentRate));
            if (dwCampPercent >= KillCampPercentMax)
                dwCampPercent = KillCampPercentMax;
            uint dwBonus = 0;
            OnGainExpInCamp(game, ref dwCampPercent, ref dwCampDone, ref dwBonus, ref dwCampValue, member.Record!.MemberClass);
            if (member.CountDonorBuffs() > 0)
            {
                double dRate = dwBonus / 100.0;
                long nCampExp = (long)(nExp * dRate);
                long nCampSP = (long)(dRate * nSP);
                if (nCampExp < 0)
                    nCampExp = 0;
                else if (nCampExp >= dwExpCap)
                    nCampExp = dwExpCap;
                if (nCampSP < 0)
                    nCampSP = 0;
                else if (nCampSP >= dwSPCap)
                    nCampSP = dwSPCap;
                nExp += nCampExp;
                nSP += unchecked((int)nCampSP);
            }
            if (dwCampDone == 0)
                UpdateTrainingCampExpBuff(game, TrainingCampBuffKind.Expired, 0, dwCampValue);
        }
        OffsetExpPoint(game, target.GameID, nExp, nSP, true, [dwCampValue, dwCampPercent, dwCampDone]);
    }

    /// <summary>
    /// CGObjPC::OnGainExpInCamp (sub_4E41F0): nothing for a trainee (class 2) from max level 40;
    /// a member with the save-up buff on (BuffType12 1) saves <paramref name="dwExp"/> up unless
    /// the buff is of type 2, any other first sends the buff state 0 (sub_4E4340) and saves up
    /// (SaveUpExp: the save-up buff of a trainee takes the points, <paramref name="dwExp"/> becomes
    /// its points); with donor buffs the first one gives up to 10 points (TakeDonorBuffPoints:
    /// the points left, the points taken, the donor).
    /// </summary>
    public void OnGainExpInCamp(Game game, ref uint dwExp, ref uint dwLeft, ref uint dwTaken, ref uint dwDonor, byte byKind)
    {
        if (byKind == TrainingCampClass.Trainee && Record.MaxLevel >= 40)
            return;
        TrainingCampMember? member = TrainingCamp?.FindMember(CharID);
        if ((member?.BuffType12 ?? 0) == 1)
        {
            if (!(member!.GetSaveUpBuff().Record is { BuffType: 2 }))
                SaveUpExp(ref dwExp);
        }
        else
        {
            if (TrainingCamp != null)
                UpdateSaveUpBuff(game, 0);
            SaveUpExp(ref dwExp);
        }
        if ((member?.CountDonorBuffs() ?? 0) > 0)
            TakeDonorBuffPoints(ref dwLeft, ref dwTaken, ref dwDonor);
    }

    // sub_4E4250: a trainee's save-up buff takes the experience into its points (group 4); the experience becomes the points.
    private void SaveUpExp(ref uint dwExp)
    {
        if (TrainingCamp?.FindMember(CharID) is not { IsTrainee: true } member || member.Buffs.Count == 0)
            return;
        if (member.GetSaveUpBuff().Record is not { } record)
            return;
        record.RemainBuffPoint = unchecked(record.RemainBuffPoint + (int)dwExp);
        dwExp = unchecked((uint)record.RemainBuffPoint);
    }

    // sub_4E42B0: the first donor buff of a leader or trainee gives up to 10 points (the record keeps the rest, group 4).
    private void TakeDonorBuffPoints(ref uint dwLeft, ref uint dwTaken, ref uint dwDonor)
    {
        if (TrainingCamp?.FindMember(CharID) is not { } member || (!member.IsLeader && !member.IsTrainee))
            return;
        if (member.FindDonorBuff()?.Record is not { } record)
            return;
        int nOld = record.RemainBuffPoint;
        record.RemainBuffPoint = Math.Max(nOld - 10, 0);
        int nNew = record.RemainBuffPoint;
        dwLeft = unchecked((uint)nNew);
        dwTaken = unchecked((uint)(nOld - nNew));
        dwDonor = unchecked((uint)record.DonorCharID);
    }

    /// <summary>
    /// CGObjPC::OffsetExpPoint (slot 92, 0x4E5250): the gains are scaled by the drop rate of the
    /// meter; at level 110 the experience stops one short of the next level, above it none is
    /// taken. Below level 140 the experience raises the level (row by row) or lowers it by one;
    /// every 400 skill experience is a skill point. A changed shown ratio or level saves and logs
    /// (0x17); 0x3056 {source, experience, skill experience, flags[, stat points of a new level]}.
    /// </summary>
    /// <remarks>
    /// <paramref name="bBonus"/> marks the camp bonus block of a kill (<paramref name="campBonus"/>:
    /// donor, saved points, points left; zeros when not given): flag 0x10 with donor buffs (then the
    /// donor and the points left), flag 1 with the save-up buff on and not of type 2 (then the saved
    /// points); a member of a party that shares the experience enters the combat state
    /// (SetStateByte0D 1). A guild member's new skill points gather for the guild, sent
    /// every 10 (CGuild::GatherSkillPoints).
    /// </remarks>
    public bool OffsetExpPoint(Game game, uint dwSourceID, long nExp, long nSkillExp, bool bBonus, uint[]? campBonus = null)
    {
        float fRate = DropRate;
        if (nExp > 0)
            nExp = (long)(nExp * (double)fRate);
        if (nSkillExp > 0)
            nSkillExp = (long)(nSkillExp * (double)fRate);

        if (nExp > 0)
        {
            byte byCurLevel = Record.CurLevel;
            if (byCurLevel > LevelCapExp)
            {
                nExp = 0;
            }
            else if (byCurLevel == LevelCapExp && LevelData is { } capRow)
            {
                long nLevelExp = capRow.Exp_C;
                if (Record.ExpOffset + nExp >= nLevelExp)
                {
                    long nMax = nLevelExp - Record.ExpOffset - 1;
                    if (nMax < 0)
                    {
                        Diagnostics.Log(0x2000001, $"CLAMP() ==> min({0.0:F3}) exceeded max({(double)nMax:F3}) value), File: {GObjPCFile}, Line: 5253");
                        nExp = 0;
                    }
                    if (nExp >= nMax)
                        nExp = nMax;
                }
            }
        }
        if (nExp == 0 && nSkillExp == 0)
            return false;

        int nOldLevel = Level;
        int nNewLevel = nOldLevel;
        int nOldRatio = ExpRatioOf(LevelData);
        int nNewRatio = nOldRatio;
        if (Level < LevelNoExp)
        {
            ReferenceData refData = game.Services.RefData;
            long nRemain = Record.ExpOffset + nExp;
            RefLevel? row = LevelData;
            if (nRemain < 0)
            {
                nNewLevel = nOldLevel - 1;
                if (nNewLevel <= 0)
                {
                    nNewLevel = 1;
                    nRemain = 0;
                }
                else
                {
                    row = refData.GetLevelData(nNewLevel);
                    if (row != null)
                        nRemain += row.Exp_C;
                }
            }
            else if (row != null)
            {
                int nIndex = nOldLevel - 1;
                for (;;)
                {
                    long nLevelExp = row.Exp_C;
                    if (nRemain < nLevelExp)
                        break;
                    if (nNewLevel == LevelCapExp)
                    {
                        // A single award can cross several levels: only the accepted gain is reported.
                        nExp -= nRemain - (nLevelExp - 1);
                        nRemain = nLevelExp - 1;
                        break;
                    }
                    nRemain -= nLevelExp;
                    ++nNewLevel;
                    ++nIndex;
                    row = refData.GetLevelData(nIndex + 1);
                    if (row == null)
                        break;
                }
            }
            if (nRemain < 0)
            {
                Diagnostics.Log(0x1000000, $"{Name}: RemainExpOffset is minus after Level down: RemainExpOffset: {nRemain} [OldLvl: {nOldLevel} NewLvl: {nNewLevel}]");
                nRemain = 0;
            }
            Record.ExpOffset = nRemain;
            if (nOldLevel != nNewLevel)
                SetLevel(game, (byte)nOldLevel, (byte)nNewLevel);
            if (row != null)
                nNewRatio = ExpRatioOf(row);
        }

        int nSkillPoints = 0;
        if (nSkillExp != 0)
        {
            if (nSkillExp <= 0)
                Diagnostics.AssertFail("CGObjPC::OffsetExpPoint: negative skill experience");
            long nSum = Record.SExpOffset + nSkillExp;
            if (nSum >= SkillExpPerPoint)
            {
                nSkillPoints = (int)(nSum / SkillExpPerPoint);
                nSum -= SkillExpPerPoint * (long)nSkillPoints;
                OffsetSkillPoint(nSkillPoints, 0);
                if (nSkillPoints > 0 && Guild != null)
                {
                    GatheredSkillPoints += nSkillPoints;
                    if (GatheredSkillPoints >= Social.Guilds.PlayerGuild.SPGather)
                    {
                        Social.Guilds.Guild.GatherSkillPoints(game, this, GatheredSkillPoints);
                        GatheredSkillPoints = 0;
                    }
                }
            }
            Record.SExpOffset = unchecked((int)nSum);
        }
        if (nExp < 0)
            LostExp = unchecked((uint)nExp);

        int nOldShown, nNewShown;
        if (nOldLevel >= LevelFineRatio)
        {
            nOldShown = nOldRatio / 100;
            nNewShown = nNewRatio / 100;
        }
        else
        {
            nOldShown = nOldRatio / 1000;
            nNewShown = nNewRatio / 1000;
        }
        if (nOldShown != nNewShown || nOldLevel != nNewLevel)
        {
            game.BackupPlayer(this, SaveParts.Record);
            game.Services.Log.LogChar(null, this, 0x17, unchecked((uint)nOldRatio), unchecked((uint)nNewRatio));
        }
        if (nNewLevel == LevelSaveEachSp && nOldShown == nNewShown && nSkillPoints > 0)
            game.BackupPlayer(this, SaveParts.Record);

        TrainingCampMember? campMember = TrainingCamp?.FindMember(CharID);
        bool bHigh = bBonus && (campMember?.CountDonorBuffs() ?? 0) > 0;
        bool bLow = bBonus && campMember is { BuffType12: 1 } && !(campMember.GetSaveUpBuff().Record is { BuffType: 2 });
        byte byFlags = (byte)((bHigh ? 0x10 : 0) | (bLow ? 1 : 0));
        uint[] bonus = campBonus ?? [0, 0, 0];
        Msg? msg = AllocClientMsg(MsgExp);
        msg?.WriteUInt32(dwSourceID).WriteUInt64(unchecked((ulong)nExp)).WriteUInt64(unchecked((ulong)nSkillExp)).WriteByte(byFlags);
        if (msg != null && (byFlags & 0x0F) == 1)
            msg.WriteUInt32(bonus[1]);
        if (msg != null && (byFlags & 0xF0) == 0x10)
            msg.WriteUInt32(bonus[0]).WriteUInt32(bonus[2]);
        // A member of a party that shares the experience enters the combat state (before the send).
        if (Party is { } party && (party.Type & Social.Parties.Party.TypeShareExp) != 0)
            SetStateByte0D(1);
        if (msg == null)
            return false;
        if (nNewLevel > nOldLevel)
            msg.WriteUInt16(unchecked((ushort)Record.RemainStatPoint));
        SendClientMsg(msg);
        return true;
    }

    // ExpRatio (GObjPC.cpp): the experience of the level in 1 / 100000 of the row (0 without one).
    private int ExpRatioOf(RefLevel? row) =>
        row == null || row.Exp_C == 0 ? 0 : unchecked((int)(100000L * Record.ExpOffset / row.Exp_C));

    /// <summary>
    /// CGObjPC::SetLevel (sub_4E4D90): the level of the record and its log (0x16); above the old
    /// maximum the new maximum, five stat points a level (one each invested into strength and
    /// intellect) and the auto invest setting off above level 19. The level row follows; a level up
    /// heals (0x80) and goes to the region (0x3054). The level parameter, the level factor
    /// 1.02 ^ (level - 1) of the parameters 0x36 / 0x37, the equipment parameters, the experience
    /// rates and the stats follow.
    /// </summary>
    /// <remarks>
    /// A new highest level prepares the default quests (_RefDefaultQuest, b05 in the new levels) of
    /// the player's quest manager; a level up raises event 0x11 (RaiseEvent2) and, with
    /// <see cref="BillingExtra"/> (+0x2300, the 0x6903 value) 1, sends 0x6904 {JID, 1, level} to the
    /// shard manager (GObjPC.cpp:5196). The relations get kind 8.
    /// </remarks>
    public void SetLevel(Game game, byte byOldLevel, byte byLevel)
    {
        short sStatPoint = Record.RemainStatPoint;
        byte byMaxLevel = Record.MaxLevel;
        Record.CurLevel = byLevel;
        Guild?.OnMemberLevel(game, CharID, byLevel);
        OnCampLevelChanged(game, byLevel, byMaxLevel);
        game.Services.Log.LogChar(null, this, 0x16, byOldLevel, byLevel);

        if (byLevel > byMaxLevel)
        {
            int nGained = byLevel - byMaxLevel;
            Record.MaxLevel = byLevel;
            if ((ushort)sStatPoint >= 0xFFFA)
                Diagnostics.AssertFail("CGObjPC::SetLevel: stat points");
            Record.RemainStatPoint = unchecked((short)(sStatPoint + StatPointsPerLevel * nGained));
            InvestStatPoints(nGained, nGained);
            CosMgr.RefreshCartInventory(game);
            if (byLevel > LevelAutoInvest)
                SetAutoInvest((byte)(Record.AutoInvestExp & 0xFE));
            foreach (ServerCommon.Reference.RefDefaultQuest row in game.Services.RefData.DefaultQuests.Values)
            {
                if (row.B05 > byLevel || row.B05 <= byMaxLevel)
                    continue;
                if (game.Quests.FindQuestByCodeName(row.Name) is { } quest)
                    Quests.PrepareQuestData(game, unchecked((uint)quest.ID));
            }
        }

        LevelData = game.Services.RefData.GetLevelData(byLevel);
        if (byLevel > byOldLevel)
        {
            Recover(MaxHP - CurHP, MaxMP - CurMP, 0x80);
            Msg msg = new(MsgLevelUp);
            msg.WriteUInt32(GameID);
            SendToBlock(msg);
            if (BillingExtra == 1)
            {
                Msg shard = new(MsgShardLevelUp);
                shard.WriteUInt32(JID).WriteUInt32(1).WriteUInt32(byLevel);
                game.ShardManagerSender(shard);
            }
        }
        Params.Set(ParamID.Level, ParamCategory.Base, 0, Record.CurLevel);
        if (byLevel > byOldLevel)
            RaiseEvent2(0x11, 0, null);

        float fRate = (float)(LevelFactor(Level - 1) * 100.0);
        Params.Set(0x36, ParamCategory.Percent, 0, fRate);
        Params.Set(0x37, ParamCategory.Percent, 0, fRate);
        DateTime now = game.LocalNow();
        RefreshEquipParamEntries(bAvatar: false, bRemoveFirst: true, now);
        RefreshEquipParamEntries(bAvatar: true, bRemoveFirst: true, now);
        UpdateExpRates();
        SendCharStats();
        NotifyRelations(8);
    }

    /// <summary>MSG_SHARD_LEVEL_UP: a level up of a player whose 0x6903 value is 1.</summary>
    public const ushort MsgShardLevelUp = 0x6904;

    // 1.02 ^ nExponent by squaring (the x87 loop of SetLevel).
    private static double LevelFactor(int nExponent)
    {
        double dBase = 1.02;
        uint uBits = nExponent < 0 ? (uint)-nExponent : (uint)nExponent;
        double dResult = 1.0;
        for (;;)
        {
            if ((uBits & 1) != 0)
                dResult *= dBase;
            uBits >>= 1;
            if (uBits == 0)
                break;
            dBase *= dBase;
        }
        return nExponent < 0 ? 1.0 / dResult : dResult;
    }

    /// <summary>
    /// CGObjPC::OffsetSkillPoint: the skill points change by <paramref name="nAmount"/> (kept in
    /// 0 .. int.MaxValue) and go to the player (0x304E kind 2 with <paramref name="byFlag"/>).
    /// </summary>
    public bool OffsetSkillPoint(int nAmount, byte byFlag)
    {
        if (nAmount == 0)
            return false;
        int nPoints = Record.RemainSkillPoint;
        if (nPoints < 0)
            Diagnostics.AssertFail("CGObjPC::OffsetSkillPoint: negative points");
        long nSum = (long)nPoints + nAmount;
        Record.RemainSkillPoint = nSum > int.MaxValue ? int.MaxValue : (nSum < 0 ? 0 : (int)nSum);
        SendStatUpdate(2, byFlag);
        return true;
    }

    /// <summary>
    /// CGObjPC::InvestStatPoints (0x511470): the points come from RemainStatPoint (none when there
    /// are none or too few; negative arguments assert); each stat goes to the record and the
    /// parameters, then the stats are sent. True on success.
    /// </summary>
    public bool InvestStatPoints(int nStr, int nInt)
    {
        if (nStr < 0 || nInt < 0)
            Diagnostics.AssertFail("CGObjPC::InvestStatPoints: negative");
        short sPoints = Record.RemainStatPoint;
        if (sPoints == 0 || sPoints < nStr + nInt)
            return false;
        if (nStr != 0)
        {
            sPoints = (short)(sPoints - nStr);
            if (sPoints < 0)
                Diagnostics.AssertFail("CGObjPC::InvestStatPoints: points");
            Record.RemainStatPoint = sPoints;
            Record.Strength = (short)(nStr + Record.Strength);
            Params.Set(ParamID.Strength, ParamCategory.Base, 0, (ushort)Record.Strength);
        }
        if (nInt != 0)
        {
            sPoints = (short)(sPoints - nInt);
            if (sPoints < 0)
                Diagnostics.AssertFail("CGObjPC::InvestStatPoints: points");
            Record.RemainStatPoint = sPoints;
            Record.Intellect = (short)(nInt + Record.Intellect);
            Params.Set(ParamID.Intellect, ParamCategory.Base, 0, (ushort)Record.Intellect);
        }
        SendCharStats();
        return true;
    }

    /// <summary>
    /// CGObjPC::SetAutoInvest (0x518B80): bit 1 is refused above MaxLevel 19; a changed setting
    /// goes to the record and the region (0xB402 {game ID, setting}).
    /// </summary>
    public void SetAutoInvest(byte byAutoInvest)
    {
        if ((byAutoInvest & 1) != 0 && Record.MaxLevel > 0x13)
            return;
        if (Record.AutoInvestExp == byAutoInvest)
            return;
        Record.AutoInvestExp = byAutoInvest;
        Msg msg = new(MsgAutoInvest);
        msg.WriteUInt32(GameID).WriteByte(byAutoInvest);
        SendToBlock(msg);
    }
}
