using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The bless buff and the dungeon of a fortress (SiegeFortressCommon.cpp: PostQuery6 / 7 / 8, the
// QUERY_SIEGE_6 / _8 answers of CSiegeFortress::OnQuerySucceeded, SendKind25ToShardManager;
// SiegeFortress.cpp: IsDungeonCountOutdated).
public sealed partial class SiegeFortress
{
    /// <summary>
    /// The 0x385F kind a player leaving the fortress's dungeon sends the shard manager (25; the
    /// shard's echo gives a dungeon entry back, <see cref="SiegeFortressManager.OnShardMsg"/>).
    /// </summary>
    public const byte NotifyDungeonEntryBack = 25;

    /// <summary>
    /// sub_61FA80 (SendKind25ToShardManager; CDataDrivenGameWorld::vf15 for a siege dungeon): 0x385F
    /// {25, DWORD FortressID} to the shard manager; the send's result as a byte.
    /// </summary>
    public byte SendKind25ToShardManager(Game game)
    {
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(NotifyDungeonEntryBack);
        msg.WriteUInt32(FortressID);
        return game.ShardManagerSender(msg) ? (byte)1 : (byte)0;
    }

    /// <summary>
    /// sub_62E230 (IsDungeonCountOutdated): a dungeon count other than 0 made on another day than
    /// today. False (asserted) without a record.
    /// </summary>
    public bool IsDungeonCountOutdated(Game game)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CSiegeFortress::IsDungeonCountOutdated: no record");
            return false;
        }
        if (Record.CreatedDungeonCount == 0)
            return false;
        DateTime now = game.LocalNow();
        DBTimestamp ts = Record.CreatedDungeonTime;
        return now.Year != ts.Year || now.Month != ts.Month || now.Day != ts.Day;
    }

    /// <summary>sub_621640 (PostQuery6): QUERY_SIEGE_6 (the bless buff) of the player with the BlessID (asserting).</summary>
    public bool PostQuery6(Game game, PlayerCharacter pc, uint dwBlessID) =>
        InitAndPost(game, this, pc, SiegeQueryJob.Kind6, dwBlessID, null, true);

    /// <summary>sub_61FA00 (PostQuery7): QUERY_SIEGE_7 (the dungeon count saved); a failure asserts.</summary>
    public bool PostQuery7(Game game)
    {
        if (InitAndPost(game, this, null, SiegeQueryJob.Kind7, 0, null, false))
            return true;
        Diagnostics.AssertFail("CSiegeFortress::PostQuery7");
        return false;
    }

    /// <summary>sub_6216D0 (PostQuery8): QUERY_SIEGE_8 (the entry into the dungeon) of the player (asserting).</summary>
    public bool PostQuery8(Game game, PlayerCharacter pc) =>
        InitAndPost(game, this, pc, SiegeQueryJob.Kind8, 0, null, true);

    // SiegeQuery_SendResultChecked: SendResult with a checked packet.
    private static void SendResultChecked(PlayerCharacter pc, byte byKind, byte byResult, ushort wValue) =>
        SendResult(pc, byKind, byResult, wValue);

    /// <summary>
    /// QUERY_SIEGE_6 of CSiegeFortress::OnQuerySucceeded (the bless buff): without the player the
    /// answer asserts (false). An unknown bless {28, 2, 0x2840} and logged (false); the skill not
    /// ready {28, 2, 0x284A}; the buff not applicable 0xB070 {0x300C}. The guild's GP go (reason 0,
    /// the JID; a failure {28, 2, 0x2841}, logged, false), the gold (0x2E), then the skill: a failed
    /// one gives the GP (job 45) and the gold (0x2F) back with {28, 2, 0x2841}. Else the skill's
    /// cool time starts, {28, 1}, char log 0xF1 and fortress log 10. True when handled.
    /// </summary>
    private bool OnBlessBuffQueryDone(Game game, SiegeQueryJob job)
    {
        if (job.GetPlayer() is not { } pc)
            return false;
        uint dwBlessID = unchecked((uint)job.Value);
        ReferenceData refData = game.Services.RefData;
        if (!refData.SiegeBlessBuffs.TryGetValue(unchecked((int)dwBlessID), out RefSiegeBlessBuff? bless))
        {
            SendResultChecked(pc, 28, 2, 0x2840);
            Diagnostics.Log(0x2000001, $"QUERY_SIEGE_ENGAGE_BLESS_BUFF_SUCCEEDED. Not found RefBless[{dwBlessID}]");
            return false;
        }
        SkillData? skill = game.Skills.Find(unchecked((uint)bless.RefBlessBuffID));
        if (skill == null || !pc.CoolTimes.IsSkillReady(skill, false, true, false, game.TickCount, game))
        {
            SendResultChecked(pc, 28, 2, 0x284A);
            return true;
        }
        if (!game.SkillEngine.CanApplyBuff(pc, skill, pc))
        {
            pc.SendError(SkillEngine.MsgCast, SiegeFortressManager.SkillErrorBuff);
            return true;
        }
        ushort wResult = game.Guilds.SendGatheredSPChange(0, pc.GuildID, job.JID, -bless.NeedGP);
        if (wResult != 1)
        {
            SendResultChecked(pc, 28, 2, 0x2841);
            Diagnostics.Log(0x2000001,
                $"QUERY_SIEGE_ENGAGE_BLESS_BUFF_SUCCEEDED. Failed to consume GP. ErrorCode[{wResult}], BlessID[{dwBlessID}], GuildID[{GuildID}], CharID[{job.CharID}]");
            return false;
        }
        pc.OffsetGold(game.Services.Log, -bless.NeedGold, 0x2E, 1, 0);
        if (!game.SkillEngine.UseSkill(pc, skill, 0, 0))
        {
            game.Guilds.SendShardGuildJob45(pc.GuildID, unchecked((uint)bless.NeedGP));
            pc.OffsetGold(game.Services.Log, bless.NeedGold, 0x2F, 1, 0);
            SendResultChecked(pc, 28, 2, 0x2841);
            return true;
        }
        pc.CoolTimes.StartSkillCoolTime(skill, pc.Param140, game.TickCount, game, pc);
        if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
        {
            msg.WriteByte(28);
            msg.WriteByte(1);
            pc.SendClientMsg(msg);
        }
        game.Services.Log.LogCharByID(null, job.CharID, 0xF1, dwBlessID, 0);
        game.Services.Log.LogSiegeFortress(FortressID, null, 10, job.CharID, dwBlessID, 0);
        return true;
    }

    /// <summary>
    /// QUERY_SIEGE_8 of CSiegeFortress::OnQuerySucceeded (the entry into the dungeon): without the
    /// player the answer asserts (false). No guild {31, 2, 0x280B}; no dungeon row {31, 2, 0x2842};
    /// less gold than EntryGold {31, 2, 0x280F}; less GP than EntryGP {31, 2, 0x280E}; no wicket of
    /// the open dungeon {31, 2, 2} (false). The GP (reason 7; a failure {31, 2, 0x2846}) and the
    /// gold (0x30) are paid, the place saved as the last teleport place, and the wicket lets the
    /// player in: the entries count up and fortress log 14. Refused: the GP (job 45) and the gold
    /// (0x31) come back with {31, 2, 0x2846} (false).
    /// </summary>
    private bool OnEntryDungeonQueryDone(Game game, SiegeQueryJob job)
    {
        if (job.GetPlayer() is not { } pc)
            return false;
        if (pc.Guild is not { } guild)
        {
            SendResultChecked(pc, 31, 2, 0x280B);
            return true;
        }
        if (!game.Services.RefData.SiegeDungeons.TryGetValue(unchecked((int)FortressID), out RefSiegeDungeon? dungeon))
        {
            SendResultChecked(pc, 31, 2, 0x2842);
            return true;
        }
        if (dungeon.EntryGold > (long)pc.Record.RemainGold)
        {
            SendResultChecked(pc, 31, 2, 0x280F);
            return true;
        }
        if (dungeon.EntryGP > (guild.Record?.GatheredSP ?? 0))
        {
            SendResultChecked(pc, 31, 2, 0x280E);
            return true;
        }
        if (game.Worlds.BoxOffice.FindWicket(DungeonWorldKey, false) is not { } wicket)
        {
            if (pc.AllocClientMsg(MsgSiegeAnswer) is { } error)
            {
                error.WriteByte(31);
                error.WriteByte(2);
                error.WriteUInt16(2);
                pc.SendClientMsg(error);
            }
            return false;
        }
        if (dungeon.EntryGP != 0
            && game.Guilds.SendGatheredSPChange(7, pc.GuildID, job.JID, -dungeon.EntryGP) != 1)
        {
            SendResultChecked(pc, 31, 2, 0x2846);
            return true;
        }
        if (dungeon.EntryGold != 0)
            pc.OffsetGold(game.Services.Log, -dungeon.EntryGold, 0x30, 1, 0);
        pc.SaveCurPosAsLastTelPosition(game.Worlds);
        if (wicket.EnterInstance(game, pc, true))
        {
            ++DungeonEntries;
            game.Services.Log.LogSiegeFortress(FortressID, null, 14, job.CharID, 0, 0);
            return true;
        }
        if (dungeon.EntryGP != 0)
            game.Guilds.SendShardGuildJob45(pc.GuildID, unchecked((uint)dungeon.EntryGP));
        if (dungeon.EntryGold != 0)
            pc.OffsetGold(game.Services.Log, dungeon.EntryGold, 0x31, 1, 0);
        if (pc.AllocClientMsg(MsgSiegeAnswer) is not { } msg)
            return false;
        msg.WriteByte(31);
        msg.WriteByte(2);
        msg.WriteUInt16(0x2846);
        pc.SendClientMsg(msg);
        return false;
    }
}
