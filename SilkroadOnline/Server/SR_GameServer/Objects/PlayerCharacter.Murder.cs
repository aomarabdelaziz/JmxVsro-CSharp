using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The murder (PK) values and kills of a player (GObjPC.cpp: OnKill sub_4E1F60, OnKillNPC
// sub_4EB6B0, GetAbnormalPvPValue, OffsetPKPenaltyPoint sub_4EAE70, OffsetTotalPK sub_4EAFD0,
// ClearPK sub_4EB080, OffsetDailyPK sub_4EB140, vf421 0x4EAC40; GObjPC_2.cpp vf415's PK part).
public sealed partial class PlayerCharacter
{
    /// <summary>The penalty point (0x30CD) to the player: the int.</summary>
    public const ushort MsgPKPenaltyPoint = 0x30CD;
    /// <summary>The daily murders (0x30CE) to the player: the byte.</summary>
    public const ushort MsgDailyPK = 0x30CE;
    /// <summary>The total murders (0x30D3) to the player: the short.</summary>
    public const ushort MsgTotalPK = 0x30D3;

    /// <summary>PK_PENALTY_POINT_MAX: the most penalty points.</summary>
    public const int PKPenaltyPointMax = 200000;
    /// <summary>PK_COUNT_MAX: the most daily / total murders.</summary>
    public const int PKCountMax = 15;
    /// <summary>The log operation of a player's kill of a player (LogChar 0x13).</summary>
    public const byte LogOpPlayerKill = 0x13;

    /// <summary>
    /// CGObjPC::ReleaseRelations (GObjPC.cpp:7990): every observer of the
    /// player's relations that is a player stops its actions (StopActions (0)). Unlike
    /// CGObjChar::ReleaseRelations the relations stay.
    /// </summary>
    public void ReleaseRelations(Game game)
    {
        foreach (Relations.ObjectRelation relation in Relations.Observers.ToArray())
        {
            if (relation.Owner is PlayerCharacter pc)
                pc.StopActions(game.SkillEngine, 0);
        }
    }

    /// <summary>
    /// CGObjPC::OnKill (sub_4E1F60): the player killed <paramref name="target"/> (by hitting
    /// <paramref name="hit"/>). The PvP value of a player target decides: 3 (a murder) adds a
    /// murder, 1200 penalty points per two murders and the daily murders (more for a lower
    /// victim) unless the plain world's rule allows the attack, and logs 0x13 {victim, 3}.
    /// </summary>
    /// <remarks>
    /// The PvP kind of the attack is the PvP value of the abnormal state that dealt the damage
    /// (<paramref name="attack"/> +0x5C) when it has one, else the value of the players. A trade job kill (PvP value 1, or a thief monster killed by a
    /// thief or trader, a hunter monster by a hunter) gives the trijob experience (the party's
    /// CParty::ShareTrijobExp, else OffsetTrijobExp of CalcLevelValueRate); a player's hit of PvP
    /// value 1 also gives 3 x the lower level's GUST_Mob_Exp and logs 0x13 {victim, 1}. The guild war kill (PvP value 5) reports to CGuildManager::OnWarKill.
    /// </remarks>
    public void OnKill(Game game, CharacterObject? target, CharacterObject hit, Abnormal.AbnormalStatus? attack = null)
    {
        if (target == null)
            return;
        if (target is PlayerCharacter victim)
        {
            uint dwKind = attack is { PvPValue: not 0 } ? attack.PvPValue : GetAbnormalPvPValue(game, this, victim);
            switch (dwKind)
            {
                case 1:
                    ShareTrijobKill(game, victim);
                    if (hit is PlayerCharacter)
                    {
                        PlayerCharacter lower = Level < victim.Level ? this : victim;
                        if (game.Services.RefData.GetLevelData(lower.Level) is { } row)
                            GainPCKillExp(game, victim, 3 * row.GUST_Mob_Exp);
                        LogPlayerKill(game, victim, 1);
                    }
                    break;
                case 3:
                    if (CurHP > 0)
                    {
                        if (!IsLawfulTarget(victim))
                        {
                            OffsetTotalPK(game, 1, false);
                            OffsetPKPenaltyPoint(game, (Record.TotalPK + 1) / 2 * 1200);
                            int nDailyPK = 1;
                            int nDiff = victim.Level - Level;
                            if (nDiff < 0)
                                nDailyPK = 2 * (Math.Abs(nDiff) / 5) + 1;
                            OffsetDailyPK(game, nDailyPK, true);
                        }
                        LogPlayerKill(game, victim, 3);
                    }
                    break;
                case 5:
                    game.Guilds.OnWarKill(hit, this, victim);
                    LogPlayerKill(game, victim, 5);
                    break;
            }
            return;
        }
        if (target is MonsterObject monster)
        {
            byte byJob = GetJobState();
            if ((monster.IsThief && byJob is 3 or 1) || (monster.IsHunter && byJob == 2))
                ShareTrijobKill(game, monster);
        }
    }

    // The trijob experience of a job kill: the party shares it (CParty::ShareTrijobExp), else the
    // killer gets its CalcLevelValueRate against the target.
    private void ShareTrijobKill(Game game, CharacterObject target)
    {
        if (Party != null)
            Party.ShareTrijobExp(this, target);
        else
            OffsetTrijobExp(game, game.Formulae.CalcLevelValueRate(this, target));
    }

    // LogChar 0x13 {the victim, the PvP value}; the original's first data is the victim's pointer.
    private void LogPlayerKill(Game game, PlayerCharacter victim, uint dwKind) =>
        game.Services.Log.LogCharVersus(this, victim, LogOpPlayerKill, dwKind);

    /// <summary>
    /// CGObjPC::OnKillNPC (sub_4EB6B0): a murderer's kill of an NPC lowers the penalty point by the
    /// level grade of the NPC against the player (10, 7, 5, 3, 1).
    /// </summary>
    public void OnKillNPC(Game game, CharacterObject npc)
    {
        if (Record.PKPenaltyPoint <= 0)
            return;
        int nDelta = 0;
        switch (Formulae.GetLevelGrade(npc.Level, Level))
        {
            case 0: nDelta = 10; break;
            case 1: nDelta = 7; break;
            case 2: nDelta = 5; break;
            case 3: nDelta = 3; break;
            case 4: nDelta = 1; break;
            default: Diagnostics.AssertFail("CGObjPC::OnKillNPC: level grade"); break;
        }
        OffsetPKPenaltyPoint(game, -nDelta);
    }

    /// <summary>
    /// CGObjPC::vf421 (0x4EAC40): the experience of a killed player (no skill experience) for its
    /// game ID; then the gold pets share the kill (<see cref="Cos.CosManager.ShareGoldExp"/>).
    /// </summary>
    public void GainPCKillExp(Game game, CharacterObject killed, int nExp)
    {
        if (killed is not PlayerCharacter)
            return;
        OffsetExpPoint(game, killed.GameID, nExp, 0, false);
        CosMgr.ShareGoldExp(game, killed);
    }

    /// <summary>
    /// CGObjPC::GetAbnormalPvPValue (sub_4E6590): the kind of <paramref name="owner"/>'s death by
    /// <paramref name="caster"/>: 6 in a siege world while a siege runs; an NPC is 1 (a job monster of the owner's trade job) or 4; a
    /// player is 2 (free battle teams), 1 (a job suit of an enemy job), 5 (a hostile guild) or
    /// 3. 0 without both or for another caster.
    /// </summary>
    /// <remarks>
    /// A running siege in the owner's siege world is 6; the flag world enemies (10 s after its
    /// start) and the arena enemies (its slot time over) are 2. A COS caster stands for its owner
    /// after the NPC branch (as in the C++; a COS is an NPC, so that branch answers for it first).
    /// </remarks>
    public static byte GetAbnormalPvPValue(Game game, CharacterObject? caster, CharacterObject? owner)
    {
        if (owner == null || caster == null)
            return 0;
        if (game.Siege.IsSiegeRunning && game.IsSiegeWorld(owner.WorldID))
            return 6;
        uint dwOwnerWorld = owner.WorldID | (uint)owner.LayerID << 16;
        World.FlagEvent.FlagWorldManager flags = game.Worlds.FlagWorlds;
        if (unchecked(flags.TickBase + 10000) <= game.TickCount && flags.HasWorld(dwOwnerWorld) && flags.AreEnemies(owner, caster))
            return 2;
        if (game.Worlds.BattleArenas.IsArenaSlotTimeOver(dwOwnerWorld) && game.Worlds.BattleArenas.AreEnemies(owner, caster))
            return 2;
        if (caster.IsNpc)
        {
            if (caster is MonsterObject monster)
            {
                switch (owner.GetJobState())
                {
                    case 1:
                    case 3:
                        if (monster.IsThief || monster.IsHunter)
                            return 1;
                        break;
                    case 2:
                        if (monster.IsHunter)
                            return 1;
                        break;
                }
            }
            return 4;
        }
        if (caster.IsCos)
            caster = Cos.CosObject.OwnerOf(caster);
        if (caster is not PlayerCharacter casterPC || owner is not PlayerCharacter ownerPC)
            return 0;
        if (ownerPC.CanDamageByAbnormal(casterPC, true))
            return 2;
        if (casterPC.Inventory[8] is { IsJobSuit: true } && ownerPC.IsJobEnemyOf(casterPC))
            return 1;
        return IsHostileGuild(ownerPC, casterPC) ? (byte)5 : (byte)3;
    }

    /// <summary>
    /// CGObjPC::OffsetPKPenaltyPoint (sub_4EAE70): the point changes by <paramref name="nAmount"/>
    /// (0 .. 200000). A point makes PK state 2; at 0 the state is 1 with partners, else 0 unless
    /// dead; a player with murders then gets the PK penalty timed job (category 2, JobID 0, 172800
    /// s, Data1 the packed local time), whose failure sets the point to 1 and PK state 2 ("kek!
    /// Penalty ( record intert failed ) -_-;"). 0x30CD {point} to the player.
    /// </summary>
    public void OffsetPKPenaltyPoint(Game game, int nAmount)
    {
        if (nAmount == 0)
            return;
        int nOld = Record.PKPenaltyPoint;
        int nValue = nAmount + nOld;
        if (nValue < 0)
            nValue = 0;
        else if (nValue >= PKPenaltyPointMax)
            nValue = PKPenaltyPointMax;
        if (nValue == nOld)
            return;
        Record.PKPenaltyPoint = nValue;
        if (Record.PKPenaltyPoint != 0)
        {
            SetPKState(PKStatePenalty);
        }
        else
        {
            if (_pkPartners.Count != 0)
                SetPKState(1);
            else if (LifeState != 2)
                SetPKState(0);
            if (Record.TotalPK > 0)
            {
                uint dwNow = PackedDateTime.Pack(game.LocalNow());
                if (!TimedJobMgr.AddJob(game, TimedJobPenalty, PenaltyKeeper.JobPK, PenaltyKeeper.PKPeriod, unchecked((int)dwNow), 0, 0, 0, 0, 0, 0))
                {
                    Record.PKPenaltyPoint = 1;
                    SetPKState(PKStatePenalty);
                    Diagnostics.Log(LogFlags.FatalToFile, $"kek! Penalty ( record intert failed ) -_-; [ID: {Name}]");
                }
            }
        }
        if (AllocClientMsg(MsgPKPenaltyPoint) is not { } msg)
            return;
        msg.WriteInt32(Record.PKPenaltyPoint);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::OffsetTotalPK (sub_4EAFD0): the murders change by <paramref name="nAmount"/>
    /// (0 .. 15); a change is saved with <paramref name="bSave"/> and goes to the player (0x30D3).
    /// The new count.
    /// </summary>
    public int OffsetTotalPK(Game game, int nAmount, bool bSave)
    {
        int nOld = Record.TotalPK;
        int nValue = nOld;
        if (nAmount == 0)
            return nValue;
        nValue += nAmount;
        if (nValue < 0)
            nValue = 0;
        else if (nValue >= PKCountMax)
            nValue = PKCountMax;
        if (nValue == nOld)
            return nValue;
        Record.TotalPK = (short)nValue;
        if (bSave)
            game.BackupPlayer(this, SaveParts.Record);
        SendTotalPK();
        return nValue;
    }

    /// <summary>CGObjPC::ClearPK (sub_4EB080): no murders and no penalty point; saved with <paramref name="bSave"/>; 0x30D3.</summary>
    public void ClearPK(Game game, bool bSave)
    {
        if (Record.TotalPK == 0)
            return;
        Record.TotalPK = 0;
        Record.PKPenaltyPoint = 0;
        if (bSave)
            game.BackupPlayer(this, SaveParts.Record);
        SendTotalPK();
    }

    private void SendTotalPK()
    {
        if (AllocClientMsg(MsgTotalPK) is not { } msg)
            return;
        msg.WriteUInt16(unchecked((ushort)Record.TotalPK));
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::OnDayChanged (sub_4EB200): a new day clears the daily murders (saved).
    /// </summary>
    public void OnDayChanged(Game game)
    {
        sbyte chDailyPK = unchecked((sbyte)Record.DailyPK);
        if (chDailyPK > 0)
            OffsetDailyPK(game, -chDailyPK, true);
    }

    /// <summary>
    /// CGObjPC::OffsetDailyPK (sub_4EB140): the daily murders (a signed byte) change by
    /// <paramref name="nAmount"/> (at most 15, 0 .. 15); a change goes to the player (0x30CE)
    /// before the save of <paramref name="bSave"/>.
    /// </summary>
    public void OffsetDailyPK(Game game, int nAmount, bool bSave)
    {
        if (nAmount == 0)
            return;
        if (nAmount > PKCountMax)
            nAmount = PKCountMax;
        int nOld = unchecked((sbyte)Record.DailyPK);
        int nValue = nAmount + nOld;
        if (nValue < 0)
            nValue = 0;
        else if (nValue >= PKCountMax)
            nValue = PKCountMax;
        if (nOld == nValue)
            return;
        Record.DailyPK = (byte)nValue;
        if (AllocClientMsg(MsgDailyPK) is { } msg)
        {
            msg.WriteByte(Record.DailyPK);
            SendClientMsg(msg);
        }
        if (bSave)
            game.BackupPlayer(this, SaveParts.Record);
    }

    /// <summary>
    /// +2180 m_dw2180: the seconds of the summon delay (<see cref="StartSummonDelay"/>), counted
    /// down first by the 1 s tick (vf415).
    /// </summary>
    public uint SummonDelaySeconds { get; private set; }

    /// <summary>
    /// CGObjPC::StartSummonDelay (sub_4EB3F0, GS35): false while the summon delay runs; else it
    /// starts with 60 s.
    /// </summary>
    public bool StartSummonDelay()
    {
        if (SummonDelaySeconds != 0)
            return false;
        SummonDelaySeconds = 60;
        return true;
    }

    // +229C: set when the last partner reaches its last second (vf415).
    private bool _bLastPartnerEnding;

    /// <summary>
    /// The PK part of CGObjPC::vf415 (GObjPC_2.cpp:2142): every partner loses a second (a party
    /// member's at once) and goes at 0. The last partner's last second ends the PK state (2 with a
    /// penalty point, else 0); the next tick releases the relations; without partners a living
    /// player's PK state follows the penalty point. The combat seconds (+203C) count down and
    /// state byte 0x0D ends at 0.
    /// </summary>
    /// <remarks>
    /// Then the job mode counter +2178 (<see cref="TickJobModeCountdown"/>). The release of the
    /// relations is <see cref="ReleaseRelations"/>. The summon delay +2180 counts down first.
    /// </remarks>
    private void TickPKPartners(Game? game)
    {
        if (SummonDelaySeconds != 0)
            SummonDelaySeconds--;
        int nMinCount = 1000000;
        if (_pkPartners.Count != 0)
        {
            List<uint>? ended = null;
            foreach (uint dwGameID in _pkPartners.Keys.ToArray())
            {
                int nCount = _pkPartners[dwGameID] - 1;
                if (PartyID != 0 && game?.FindObject(dwGameID) is PlayerCharacter attacker && attacker.PartyID == PartyID)
                    nCount = 0;
                if (nCount <= 0)
                {
                    (ended ??= []).Add(dwGameID);
                    continue;
                }
                _pkPartners[dwGameID] = nCount;
                if (nMinCount > nCount)
                    nMinCount = nCount;
            }
            if (ended != null)
            {
                foreach (uint dwGameID in ended)
                    _pkPartners.Remove(dwGameID);
            }
        }

        int nAttackers = _pkPartners.Count;
        if (nAttackers == 1)
        {
            if (nMinCount == 1)
            {
                SetPKState(Record.PKPenaltyPoint != 0 ? PKStatePenalty : (byte)0);
                _bLastPartnerEnding = true;
            }
        }
        else if (_bLastPartnerEnding)
        {
            if (game != null)
                ReleaseRelations(game);
            _bLastPartnerEnding = false;
        }
        else if (nAttackers == 0 && LifeState != 2)
        {
            SetPKState(Record.PKPenaltyPoint != 0 ? PKStatePenalty : (byte)0);
        }

        if (CombatSeconds > 0)
        {
            int nOld = CombatSeconds;
            CombatSeconds = nOld - 1;
            if (nOld == 1)
                SetStateByte0D(0);
        }
        TickJobModeCountdown();
    }
}
