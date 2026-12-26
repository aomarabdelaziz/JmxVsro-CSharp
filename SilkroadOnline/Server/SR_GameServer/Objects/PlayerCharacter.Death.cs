using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The death of a player (GObjPC_2.cpp CGObjPC::DieDefault slot 306 and SendDeathNotice; GObjPC.cpp
// SaveDeathPoint sub_4E0330, ResetOnDie sub_4E67B0, OnDecayed slot 218, OnDeath slot 311,
// ApplyDeathPenalty sub_4E6EC0, TrijobDeathPenalty sub_4E6820, DeathPenalty sub_4E6980,
// SiegeDeathPenalty sub_4E6D60, ApplyExpPenalty, GetDeathDropChance sub_4E6930).
public sealed partial class PlayerCharacter
{
    /// <summary>The death notice (0x3011) to the player: the PvP value of the death.</summary>
    public const ushort MsgDeathNotice = 0x3011;

    private static int s_nRideNoted, s_nHwanNoted, s_nTrijobPenaltyNoted;

    // PARAM_DEATH_PENALTY_REDUCE: the percent the death penalty is lowered by.
    private const ushort ParamDeathPenaltyReduce = 0x101;
    // DEATH_PENALTY_MIN_LEVEL: from the level above it a death costs experience.
    private const byte DeathPenaltyMinLevel = 10;
    // The rates of the experience loss (doubles of float constants in the original).
    private const double RateLossPvP = (double)0.004f, RateLossNormal = (double)0.02f, RateLossMurderer = (double)0.06f,
                         RateThiefMonster = 0.5, RateSiege = (double)0.2f;
    // PK_DEATH_LOSS_4 / _3: the penalty points a murderer loses by dying (PvP value 4 / 3).
    private const int PKDeathLoss4 = 600, PKDeathLoss3 = 200;

    /// <summary>
    /// +1CB4 (its low byte): the PvP value of the last death (CGObjPC::GetAbnormalPvPValue of the
    /// killer: 1 a trade job death, 3 .. 5 a PK death, 6 a siege death); the death notice sends it.
    /// </summary>
    public byte DeathPvPValue { get; internal set; }

    /// <summary>
    /// CGObjPC::DieDefault (slot 306, 0x529B10): a living player dies: the death point outside the
    /// worlds without scrolls, the reset of the death, the commands and the skill block stop (the
    /// killer kept by a stone buff), the combat state ends, the trade states are left, the
    /// character's death; the record is saved and the death notice is sent.
    /// </summary>
    /// <remarks>
    /// The killer ID +0x22A0 is never set by the original but by this slot, so it stays 0 here.
    /// Not ported yet: the ride and the teleport of a riding player (LeaveRideAndTeleport, Phase
    /// 6) and the end of the Hwan body mode 1 (the Hwan fan-out). The abnormal states end at the
    /// next update (SetClearPending).
    /// </remarks>
    public override void DieDefault(Game game)
    {
        if (LifeState != 1)
            return;
        if (!game.IsNoScrollWorld(WorldID))
            SaveDeathPoint(game);
        ResetOnDie();
        if (IsRiding)
            NoteOnce(ref s_nRideNoted, "the ride of a dying player (LeaveRideAndTeleport)");
        AutoCommands.Stop(true);
        game.SkillEngine.Stop(this, true);
        SetStateByte0D(0);
        game.LeaveTradeStates(this);
        base.DieDefault(game);
        if (BodyMode == 1)
            NoteOnce(ref s_nHwanNoted, "the end of the Hwan body mode of a dying player (SetBodyMode(0))");
        game.BackupPlayer(this, -1);
        Abnormal.ClearPending = true;
        SendDeathNotice();
    }

    /// <summary>
    /// CGObjPC::SaveDeathPoint (sub_4E0330): in a world one can return to, the saved place becomes
    /// the death point (DiedRegion / DiedPos / DiedWorldID, group 12).
    /// </summary>
    public void SaveDeathPoint(Game game)
    {
        if (!game.Worlds.CanReturnTo(unchecked((ushort)Record.WorldID)))
            return;
        Record.DiedRegion = Record.LatestRegion;
        Record.DiedPosX = Record.PosX;
        Record.DiedPosY = Record.PosY;
        Record.DiedPosZ = Record.PosZ;
        Record.DiedWorldID = Record.WorldID;
    }

    /// <summary>
    /// CGObjPC::ResetOnDie (sub_4E67B0): the potion recovery ends, the async job of type 0 that
    /// matches (6, 6) goes and the state bytes 8 .. 11 are cleared.
    /// </summary>
    /// <remarks>The potion recovery and the async job of (6, 6) do not exist in the port yet (the potion part of the consumables); only the state bytes are cleared.</remarks>
    private void ResetOnDie()
    {
        for (int i = 8; i < 12; ++i)
            _state[i] = 0;
    }

    /// <summary>SendDeathNotice (GObjPC_2.cpp): 0x3011 {the PvP value of the death} to the player.</summary>
    private void SendDeathNotice()
    {
        if (AllocClientMsg(MsgDeathNotice) is not { } msg)
            return;
        msg.WriteByte(DeathPvPValue);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::OnDeath (slot 311): a dead player's penalty by its killer, the last attacker (the
    /// killer ID +0x22A0 is never set).
    /// </summary>
    protected override void OnDeath(Game game, ref uint dwResult)
    {
        if (LifeState != 2)
            return;
        uint dwKillerID = LastAttackerID;
        if (dwKillerID == 0)
            return;
        ApplyDeathPenalty(game, game.FindObject(dwKillerID) as CharacterObject);
    }

    /// <summary>
    /// CGObjPC::ApplyDeathPenalty (sub_4E6EC0): the PvP value of the death (the death notice's byte)
    /// picks the penalty: 1 the trade job, 3 .. 5 the PK, 6 the siege.
    /// </summary>
    public void ApplyDeathPenalty(Game game, CharacterObject? killer)
    {
        DeathPvPValue = GetAbnormalPvPValue(game, killer, this);
        switch (DeathPvPValue)
        {
            case 1:
                TrijobDeathPenalty(game, killer);
                break;
            case 3:
            case 4:
            case 5:
                DeathPenalty(game, killer);
                break;
            case 6:
                SiegeDeathPenalty(game, killer);
                break;
        }
    }

    /// <summary>
    /// CGObjPC::TrijobDeathPenalty (sub_4E6820): the experience of the lower level's row (6 x its
    /// penalty base, lowered by the reduce parameter).
    /// </summary>
    /// <remarks>Not ported yet: the trijob experience lost first (OffsetTrijobExp of the level value, Phase 6).</remarks>
    private void TrijobDeathPenalty(Game game, CharacterObject? killer)
    {
        if (killer == null)
            return;
        NoteOnce(ref s_nTrijobPenaltyNoted, "the trijob experience of a trade job death (OffsetTrijobExp, Phase 6)");
        byte byLevel = Level >= killer.Level ? killer.Level : Level;
        if (game.Services.RefData.GetLevelData(byLevel) is not { } row)
            return;
        int nBase = 6 * row.GUST_Mob_Exp;
        int nReduce = (int)(GetParam(ParamDeathPenaltyReduce) / 100.0 * nBase);
        if (nReduce > 0)
            nBase -= nReduce;
        if (nBase > 0)
            OffsetExpPoint(game, GameID, -nBase, 0, false);
    }

    /// <summary>
    /// CGObjPC::GetDeathDropChance (sub_4E6930): the percent of the item drop by the penalty
    /// points: 5 without, 30 below 4000, 50 below 15000, 70 below 30000, else 100.
    /// </summary>
    public int GetDeathDropChance()
    {
        int nPoint = Record.PKPenaltyPoint;
        if (nPoint <= 0)
            return 5;
        if (nPoint < 4000)
            return 30;
        if (nPoint < 15000)
            return 50;
        return nPoint >= 30000 ? 100 : 70;
    }

    /// <summary>
    /// CGObjPC::DeathPenalty (sub_4E6980): a player killer gets the victim's experience (doubled
    /// for a murderer outside a guild war). Above level 10 the victim loses experience (a player
    /// killer 0.4 %, a monster 2 %, a murderer 2 % / 6 % with 20 / 60 skill points; half for a
    /// thief monster); a murderer dying with PvP value 4 / 3 loses 600 / 200 penalty points and a
    /// daily murder.
    /// </summary>
    /// <remarks>The item drop of the death is <see cref="DeathDrop"/> (the storage operation 0x17).</remarks>
    private void DeathPenalty(Game game, CharacterObject? killer)
    {
        bool bNotGuildWar = DeathPvPValue != 5;
        bool bMurderer = Record.PKPenaltyPoint > 0;
        if (killer is PlayerCharacter killerPC)
        {
            int nExp = game.Formulae.CalcPCExp(this, killerPC);
            if (bNotGuildWar && bMurderer)
                nExp += nExp;
            killerPC.GainPCKillExp(game, this, nExp);
        }

        if (Level > DeathPenaltyMinLevel)
        {
            int nSkillLoss = 0;
            if (killer != null && LevelData is { } row)
            {
                int nLoss, nBase;
                if (killer is PlayerCharacter)
                {
                    if (bNotGuildWar && bMurderer)
                    {
                        nLoss = (int)(row.Exp_C * RateLossNormal);
                        nBase = 100 * row.GUST_Mob_Exp;
                        nSkillLoss = 20;
                    }
                    else
                    {
                        nLoss = (int)(row.Exp_C * RateLossPvP);
                        nBase = 20 * row.GUST_Mob_Exp;
                    }
                }
                else
                {
                    if (bNotGuildWar && bMurderer)
                    {
                        nLoss = (int)(row.Exp_C * RateLossMurderer);
                        nBase = 300 * row.GUST_Mob_Exp;
                        nSkillLoss = 60;
                    }
                    else
                    {
                        nLoss = (int)(row.Exp_C * RateLossNormal);
                        nBase = 100 * row.GUST_Mob_Exp;
                    }
                    if (killer is MonsterObject { IsThief: true })
                        nBase = (int)(nBase * RateThiefMonster);
                }
                ApplyExpPenalty(game, nBase, nLoss, 6168);
            }
            int nSkillPoint = Record.RemainSkillPoint;
            if (nSkillLoss > 0 && nSkillPoint > 0)
            {
                if (nSkillPoint < nSkillLoss)
                    nSkillLoss = nSkillPoint;
                if (nSkillLoss > 0)
                    OffsetSkillPoint(-nSkillLoss, 1);
            }
            DeathDrop(game, bNotGuildWar);
        }

        int nPointLoss;
        switch (DeathPvPValue)
        {
            case 4:
                nPointLoss = PKDeathLoss4;
                break;
            case 3:
                nPointLoss = PKDeathLoss3;
                break;
            default:
                return;
        }
        if (Record.PKPenaltyPoint > 0)
            OffsetPKPenaltyPoint(game, -nPointLoss);
        if (unchecked((sbyte)Record.DailyPK) > 0)
            OffsetDailyPK(game, -1, false);
    }

    /// <summary>
    /// CGObjPC::SiegeDeathPenalty (sub_4E6D60): a player killer gets the experience; above level 10
    /// the victim loses 20 % of the penalty (a player killer 0.4 %, else 2 % of the level at most).
    /// </summary>
    private void SiegeDeathPenalty(Game game, CharacterObject? killer)
    {
        if (killer is PlayerCharacter killerPC)
            killerPC.GainPCKillExp(game, this, game.Formulae.CalcPCExp(this, killerPC));
        if (Level <= DeathPenaltyMinLevel || killer == null || LevelData is not { } row)
            return;
        int nLoss, nBase;
        if (killer is PlayerCharacter)
        {
            nLoss = (int)(row.Exp_C * RateLossPvP);
            nBase = 20 * row.GUST_Mob_Exp;
        }
        else
        {
            nLoss = (int)(row.Exp_C * RateLossNormal);
            nBase = 100 * row.GUST_Mob_Exp;
        }
        nBase = (int)(nBase * RateSiege);
        ApplyExpPenalty(game, nBase, nLoss, 6300);
    }

    /// <summary>
    /// ApplyExpPenalty (GObjPC.cpp): the penalty <paramref name="nBase"/> is kept in 1 ..
    /// <paramref name="nLoss"/> (a loss below 1 logs the CLAMP of <paramref name="nLine"/> and the
    /// penalty is at most the loss), lowered by the reduce parameter's percent, and taken from the
    /// experience.
    /// </summary>
    private void ApplyExpPenalty(Game game, int nBase, int nLoss, int nLine)
    {
        if (nLoss >= 1)
        {
            if (nBase < 1)
                nBase = 1;
            else if (nBase >= nLoss)
                nBase = nLoss;
        }
        else
        {
            Diagnostics.Log(0x2000001, $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)nLoss:F3}) value), File: {GObjPCFile}, Line: {nLine}");
            nBase = 1;
            if (nBase >= nLoss)
                nBase = nLoss;
        }
        int nReduce = (int)(GetParam(ParamDeathPenaltyReduce) / 100.0 * nBase);
        if (nReduce > 0)
            nBase -= nReduce;
        if (nBase > 0)
            OffsetExpPoint(game, GameID, -nBase, 0, false);
    }

    /// <summary>CGObjPC::OnDecayed (slot 218, 0x4E6F40): the player leaves, then is disconnected (reason 4).</summary>
    protected override void OnDecayed(Game? game)
    {
        base.OnDecayed(game);
        game?.DisconnectPlayer(this, 4);
    }
}
