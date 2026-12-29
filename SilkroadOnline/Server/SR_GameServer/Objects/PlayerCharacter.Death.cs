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

    /// <summary>+0x22A0: the game ID of the caster whose 'stns' stone the player holds (the killer of its death), 0 for none.</summary>
    public uint StoneSourceID { get; internal set; }

    /// <summary>
    /// CGObjPC::DieDefault (slot 306, 0x529B10): a living player dies: the death point outside the
    /// worlds without scrolls, the reset of the death, the commands and the skill block stop (the
    /// killer kept by a stone buff), the combat state ends, the trade states are left, the
    /// character's death; the record is saved and the death notice is sent.
    /// </summary>
    /// <remarks>
    /// The stone source (<see cref="StoneSourceID"/>) survives the stop of the skill block only
    /// while the stone buff is held. The abnormal states end at the next update (SetClearPending).
    /// </remarks>
    public override void DieDefault(Game game)
    {
        if (LifeState != 1)
            return;
        if (!game.IsNoScrollWorld(WorldID))
            SaveDeathPoint(game);
        ResetOnDie();
        LeaveRideAndTeleport(game);
        uint dwKeep = SkillBlock.StoneBuff != null && StoneSourceID != 0 ? StoneSourceID : 0;
        AutoCommands.Stop(true);
        game.SkillEngine.Stop(this, true);
        StoneSourceID = dwKeep;
        SetStateByte0D(0);
        game.LeaveTradeStates(this);
        base.DieDefault(game);
        if (BodyMode == 1)
            SetBodyMode(0, 0xFF, 0.0f, 0);
        game.BackupPlayer(this, -1);
        Abnormal.ClearPending = true;
        SendDeathNotice();
    }

    /// <summary>The log operation of a death (LogChar 20 {last attacker, 0}).</summary>
    public const byte LogOpDeath = 20;

    /// <summary>
    /// LeaveRideAndTeleport (GObjPC_2.cpp:274; slots 306 / 307): the death is logged (20 {the last
    /// attacker, 0}); the ride is released (kind 1, the COS not kept) and a running teleport is
    /// cancelled as by 0x705B.
    /// </summary>
    private void LeaveRideAndTeleport(Game game)
    {
        game.Services.Log.LogChar(null, this, LogOpDeath, LastAttackerID, 0);
        uint dwRideID = CosMgr.RideID;
        if (dwRideID != 0)
            ReleaseCos(game, 1, false, dwRideID);
        if (TeleportState != 0)
            Commands.LogoutCommands.OnTeleportCancelRequest(game, this, new Msg(0x705B));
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
    private void ResetOnDie()
    {
        Potions.Clear();
        _stateChanges.RemoveAll(static c => c.Kind == StateChangeKind.ClearFlags);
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
    /// CGObjPC::OnDeath (slot 311, 0x4E67E0): a dead player's penalty by its killer: the stone's
    /// caster (<see cref="StoneSourceID"/>), else the last attacker.
    /// </summary>
    protected override void OnDeath(Game game, ref uint dwResult)
    {
        if (LifeState != 2)
            return;
        uint dwKillerID = StoneSourceID;
        if (dwKillerID == 0)
        {
            dwKillerID = LastAttackerID;
            if (dwKillerID == 0)
                return;
        }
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
    /// penalty base, lowered by the reduce parameter), after the trijob experience of the player's
    /// level value (OffsetTrijobExp of -GetPCLevelValue).
    /// </summary>
    private void TrijobDeathPenalty(Game game, CharacterObject? killer)
    {
        if (killer == null)
            return;
        OffsetTrijobExp(game, -game.Formulae.GetPCLevelValue(this));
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
