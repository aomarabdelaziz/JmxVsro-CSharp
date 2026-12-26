using JmxVsro.GameServer.Objects.Npc;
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

    private static int s_nTrijobNoted, s_nGuildWarNoted, s_nPenaltyJobNoted, s_nPvPWorldNoted,
                       s_nGoldPetShareNoted, s_nReleaseNoted;

    /// <summary>
    /// CGObjPC::OnKill (sub_4E1F60): the player killed <paramref name="target"/> (by hitting
    /// <paramref name="hit"/>). The PvP value of a player target decides: 3 (a murder) adds a
    /// murder, 1200 penalty points per two murders and the daily murders (more for a lower
    /// victim) unless the plain world's rule allows the attack, and logs 0x13 {victim, 3}.
    /// </summary>
    /// <remarks>
    /// The PvP kind of the attack is the PvP value of the abnormal state that dealt the damage
    /// (<paramref name="attack"/> +0x5C) when it has one, else the value of the players. Not ported yet: the trade job kills (PvP value 1 and the job
    /// monsters: the trijob experience, Phase 6; its experience and log 0x13 {victim, 1} follow
    /// the job), the guild war kill (PvP value 5, CGuildManager::OnWarKill, Phase 5).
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
                    NoteOnce(ref s_nTrijobNoted, "the trade job kills (the trijob experience, CParty::ShareTrijobExp / OffsetTrijobExp, Phase 6)");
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
                    NoteOnce(ref s_nGuildWarNoted, "the guild war kill (CGuildManager::OnWarKill, Phase 5)");
                    LogPlayerKill(game, victim, 5);
                    break;
            }
            return;
        }
        if (target is MonsterObject monster)
        {
            byte byJob = GetJobState();
            if ((monster.IsThief && byJob is 3 or 1) || (monster.IsHunter && byJob == 2))
                NoteOnce(ref s_nTrijobNoted, "the trade job kills (the trijob experience, CParty::ShareTrijobExp / OffsetTrijobExp, Phase 6)");
        }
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
    /// game ID.
    /// </summary>
    /// <remarks>Not ported yet: the share of the kill with a gold pet (ShareGoldExp, Phase 6).</remarks>
    public void GainPCKillExp(Game game, CharacterObject killed, int nExp)
    {
        if (killed is not PlayerCharacter)
            return;
        OffsetExpPoint(game, killed.GameID, nExp, 0, false);
        NoteOnce(ref s_nGoldPetShareNoted, "the share of a player kill with a gold pet (CGObjPC_COSManager::ShareGoldExp, Phase 6)");
    }

    /// <summary>
    /// CGObjPC::GetAbnormalPvPValue: the kind of <paramref name="owner"/>'s death by
    /// <paramref name="caster"/>: an NPC is 1 (a job monster of the owner's trade job) or 4; a
    /// player is 2 (free battle teams), 1 (a job suit of an enemy job), 5 (a hostile guild) or
    /// 3. 0 without both or for another caster.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the siege (6) of a running siege, the flag world and battle arena enemies
    /// (2; Phase 7), a COS caster counting for its owner (Phase 6), the hostile guilds (5; Phase 5).
    /// </remarks>
    public static byte GetAbnormalPvPValue(Game game, CharacterObject? caster, CharacterObject? owner)
    {
        if (owner == null || caster == null)
            return 0;
        _ = game;
        NoteOnce(ref s_nPvPWorldNoted, "the siege, flag world and battle arena kinds of GetAbnormalPvPValue (Phase 7)");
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
        if (caster is not PlayerCharacter casterPC || owner is not PlayerCharacter ownerPC)
            return 0;
        if (ownerPC.CanDamageByAbnormal(casterPC, true))
            return 2;
        if (casterPC.Inventory[8] is { IsJobSuit: true } && ownerPC.IsJobEnemyOf(casterPC))
            return 1;
        return 3;
    }

    /// <summary>
    /// CGObjPC::OffsetPKPenaltyPoint (sub_4EAE70): the point changes by <paramref name="nAmount"/>
    /// (0 .. 200000). A point makes PK state 2; at 0 the state is 1 with partners, else 0 unless
    /// dead. 0x30CD {point} to the player.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the penalty timed job (kind 2, 172800 s) of a player with murders at 0
    /// points; its failure would set the point to 1 with "kek! Penalty ( record intert failed ) -_-;".
    /// </remarks>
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
                NoteOnce(ref s_nPenaltyJobNoted, "the murder penalty timed job (CTimedJobMgr::AddJob kind 2, 172800 s)");
        }
        _ = game;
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
    /// Not ported yet: ReleaseRelations of the relation entries (Phase 5) and the counters +2180 /
    /// +2178 (the trade jobs, Phase 6).
    /// </remarks>
    private void TickPKPartners(Game? game)
    {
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
            NoteOnce(ref s_nReleaseNoted, "the release of the relation entries when the last PK partner ends (CGObjPC::ReleaseRelations, Phase 5)");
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
    }
}
