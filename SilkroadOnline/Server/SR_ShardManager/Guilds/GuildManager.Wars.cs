using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager.Guilds;

// The guild wars (Guild.cpp).
public sealed partial class GuildManager
{
    /// <summary>The seconds a hostile request waits (trs_guild_job of 0x7112).</summary>
    public const float HostileRequestTimeout = 60.0f;

    /// <summary>
    /// The winner of a war whose time is over: the guild with more points (the second guild on a
    /// draw; points compared unsigned).
    /// </summary>
    public static uint WinnerByPoints(InstanceGuildWar war) =>
        (uint)war.GetPointGain(0) <= (uint)war.GetPointGain(1) ? (uint)war.GetGuild(1) : (uint)war.GetGuild(0);

    /// <summary>
    /// CGuildManager::CheckGuildWarTimeouts (0x438430, every second): every war with an end time
    /// that has passed and unequal points ends with the guild of more points as winner
    /// (0x38F5 subtype 28); a failing end asserts.
    /// </summary>
    public void CheckGuildWarTimeouts()
    {
        uint dwNow = PackedDateTime.GetLocal();
        List<InstanceGuildWar>? due = null;
        foreach (InstanceGuildWar war in GuildWars.Values)
        {
            DBTimestamp end = war.WarEndTime;
            if (GuildWarRecords.HasEndTime(end) && war.GetPointGain(0) != war.GetPointGain(1) &&
                PackedDateTime.Compare(ServerCommon.Shard.GameWorldContext.PackTime(0, end), dwNow) >= 0)
            {
                (due ??= []).Add(war);
            }
        }
        if (due == null)
            return;
        foreach (InstanceGuildWar war in due)
        {
            uint dwWarID = (uint)war.ID;
            uint dwWinner = WinnerByPoints(war);
            if (DBEndGuildWar(dwWinner, dwWarID) == GuildResults.Ok)
                SendGuildWarEnded(dwWarID, dwWinner);
            else
                Diagnostics.AssertFail("CGuildManager::CheckGuildWarTimeouts: end");
        }
    }

    /// <summary>CGuildManager::BroadcastGuildWarState (0x4385e0, every minute): 0x38F5 subtype 31 with the packed local time.</summary>
    public void BroadcastGuildWarState() => Broadcast(GuildMessages.GuildWarState(PackedDateTime.GetLocal()));

    /// <summary>
    /// Subtype 50, CGuildManager::OnGuildWarBegin (0x439b00): {request, guild 1, guild 2, war
    /// request}: the war begins (0x38F5 subtype 25) or "failed to begin guild war!!!" is logged.
    /// </summary>
    private void OnGuildWarBegin(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID1 = msg.ReadUInt32();
        uint dwGuildID2 = msg.ReadUInt32();
        GuildWarRequest request = GuildWarRequest.ReadFromMsg(msg);
        ushort wResult = DBBeginGuildWar(dwGuildID1, dwGuildID2, request, out InstanceGuildWar? war);
        if (wResult != GuildResults.Ok || war == null)
        {
            if (wResult == GuildResults.Ok)
                wResult = GuildResults.Failed;
            Log.Printf(LogFlags.FatalToFile, $"failed to begin guild war!!! [error_code: {wResult}]");
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        SendGuildWarBegun(war);
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
    }

    /// <summary>
    /// Notify subtype 29, CGuildManager::OnGuildWarCombatResult (0x439c00): {war, killer guild,
    /// killer CharID, killer name, victim guild, victim CharID, victim name, points}:
    /// <see cref="OnCombatResult"/>; a failure is logged.
    /// </summary>
    private void OnGuildWarCombatResult(Msg msg)
    {
        uint dwWarID = msg.ReadUInt32();
        uint dwKillerGuildID = msg.ReadUInt32();
        uint dwKillerCharID = msg.ReadUInt32();
        string killerName = msg.ReadString();
        uint dwVictimGuildID = msg.ReadUInt32();
        uint dwVictimCharID = msg.ReadUInt32();
        string victimName = msg.ReadString();
        int nPoint = msg.ReadInt32();
        ushort wResult;
        InstanceGuildWar? war = FindGuildWar(dwWarID);
        Guild? killerGuild = war != null ? FindGuildT(dwKillerGuildID) : null;
        Guild? victimGuild = war != null ? FindGuildT(dwVictimGuildID) : null;
        GuildMember? killer = killerGuild != null && victimGuild != null ? killerGuild.FindMember(dwKillerCharID) : null;
        GuildMember? victim = killerGuild != null && victimGuild != null ? victimGuild.FindMember(dwVictimCharID) : null;
        if (war != null && killer != null && victim != null)
        {
            wResult = OnCombatResult(war, killer, victim, nPoint, killerName, victimName);
            if (wResult == GuildResults.Ok)
                return;
        }
        else
        {
            wResult = GuildResults.Failed;
        }
        Log.Printf(LogFlags.FatalToFile,
            $"PROCESS GUILD_WAR_COMBAT_RESULT FAILED!!!! error_code[{wResult}] KillerChar[{(int)dwKillerCharID}] Victim[{(int)dwVictimCharID}]");
    }

    /// <summary>
    /// Subtype 30, CGuildManager::OnGuildWarRecordUpdate (0x439e70): {request, guild, booty}: the
    /// booty the game server paid out (it must still be the booty of the record) is cleared; the
    /// answer goes before 0x38F5 subtype 30 with the old booty.
    /// </summary>
    private void OnGuildWarRecordUpdate(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwGuildID = msg.ReadUInt32();
        int nBooty = msg.ReadInt32();
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.GuildNotFound);
            return;
        }
        // Another war can finish between the game server's request and this update.
        if (guild.Record == null || nBooty != guild.Record.Booty)
        {
            SendAckResult(dwSessionID, dwRequestID, GuildResults.Failed);
            return;
        }
        int nOldBooty = guild.Record.Booty;
        ushort wResult = guild.DBClearBooty();
        if (wResult != GuildResults.Ok)
        {
            SendAckResult(dwSessionID, dwRequestID, wResult);
            return;
        }
        SendAckResult(dwSessionID, dwRequestID, GuildResults.Ok);
        SendGuildWarRecordUpdated(dwGuildID, nOldBooty);
    }

    /// <summary>
    /// CGuildManager::DBBeginGuildWar (0x43be90): two different guilds with masters and no war
    /// between them (0x4C3A), a valid victory point index; the new record
    /// (<see cref="GuildWarRecords.Update"/>), _GuildWar_Begin; the war is added under the new ID.
    /// -3 / -2 give 0x4C0C, -1 is logged as already at war (0x4C3A), the rest is logged.
    /// </summary>
    public ushort DBBeginGuildWar(uint dwGuildID1, uint dwGuildID2, in GuildWarRequest request, out InstanceGuildWar? warOut)
    {
        warOut = null;
        if (dwGuildID1 == dwGuildID2 || request.VictoryPointIndex >= GuildConstants.GuildWarVictoryPoint.Length)
            return GuildResults.Failed;
        Guild? guild1 = FindGuildT(dwGuildID1);
        Guild? guild2 = FindGuildT(dwGuildID2);
        if (guild1?.MasterRecord == null || guild2?.MasterRecord == null)
            return GuildResults.Failed;
        if (guild1.FindHostileEntry(guild2.GetID()) != null)
            return GuildResults.AlreadyAtWar;
        if (guild2.FindHostileEntry(guild1.GetID()) != null)
            return GuildResults.AlreadyAtWar;
        DBTable? table = Table(ShardTableSlot.GuildWar);
        if (table?.CreateRecord() is not InstanceGuildWar war)
            return GuildResults.Failed;
        GuildWarRecords.Update(war, dwGuildID1, request, dwGuildID2, DateTime.Now);
        int nMaster2 = guild2.MasterRecord.CharID;
        int nMaster1 = guild1.MasterRecord.CharID;
        string sql = request.Duration == GuildWarRecords.NoEndDuration
            ? GuildSql.GuildWarBeginNoEnd(war.WarType, war.VictoryPointIndex, war.LodgedGold, war.GetGuild(0), war.GetGuild(1), nMaster1, nMaster2)
            : GuildSql.GuildWarBegin(war.WarType, war.VictoryPointIndex, war.LodgedGold, war.WarEndTime, war.GetGuild(0), war.GetGuild(1),
                                     nMaster1, nMaster2);
        if (!Sql.ExecProcedure(sql, out int nResult))
        {
            table.FreeRecord(war);
            return GuildResults.Failed;
        }
        if (nResult > 0)
        {
            war.ID = nResult;
            warOut = war;
            AddGuildWar(war);
            return GuildResults.Ok;
        }
        table.FreeRecord(war);
        if (nResult is -3 or -2)
            return GuildResults.GuildWarBeginRefused;
        if (nResult == -1)
        {
            Log.Printf(LogFlags.FatalToFile, $"GuildWar A[{(int)dwGuildID1}] B[{(int)dwGuildID2}] is already in war");
            return GuildResults.AlreadyAtWar;
        }
        Log.Printf(LogFlags.FatalToFile, $"DBJOB_Begin GuildWar FAILED: GUILD[{(int)dwGuildID1},{(int)dwGuildID2}] error_code[{nResult}]");
        return GuildResults.Failed;
    }

    /// <summary>
    /// CGuildManager::DBEndGuildWar (0x43c130): _GuildWar_EndOfWar; the stake goes to the
    /// winner's booty and the war is removed. 0 is logged (" GuildWar is not exists!!"); results
    /// other than -1, -12345 and -2 assert.
    /// </summary>
    public ushort DBEndGuildWar(uint dwWinnerGuildID, uint dwWarID)
    {
        InstanceGuildWar? war = FindGuildWar(dwWarID);
        if (war == null || ((uint)war.GetGuild(0) != dwWinnerGuildID && (uint)war.GetGuild(1) != dwWinnerGuildID))
            return GuildResults.Failed;
        Guild? winner = FindGuildT(dwWinnerGuildID);
        if (winner == null)
        {
            Diagnostics.AssertFail("CGuildManager::DBEndGuildWar: no winner guild");
            return GuildResults.Failed;
        }
        if (!Sql.ExecProcedure(GuildSql.GuildWarEnd(dwWarID, dwWinnerGuildID, war.LodgedGold), out int nResult))
            return GuildResults.Failed;
        if (nResult > 0)
        {
            winner.AddBooty(war.LodgedGold);
            RemoveGuildWar(war);
            return GuildResults.Ok;
        }
        if (nResult == 0)
        {
            Log.Printf(LogFlags.FatalToFile, $" GuildWar is not exists!! WARID[{(int)dwWarID}]");
            return GuildResults.Failed;
        }
        if (nResult is -1 or -12345 or -2)
            return GuildResults.Failed;
        Diagnostics.AssertFail("CGuildManager::DBEndGuildWar: result " + nResult);
        return GuildResults.Failed;
    }

    /// <summary>
    /// CGuildManager::vf07 (0x43c320): a kill of a guild war: _GuildWar_AccountCombatResult, the
    /// killer side's points and the members' contribution and kill counters (records only), 0x38F5
    /// subtype 29; the war ends when its end time has passed (more points win) or the killer's
    /// side reached the victory points (subtype 28).
    /// </summary>
    public override ushort OnCombatResult(InstanceGuildWar war, GuildMember? killer, GuildMember? victim, int nPoint,
                                          string killerName, string victimName)
    {
        if (killer?.Record == null || victim?.Record == null ||
            war.VictoryPointIndex >= GuildConstants.GuildWarVictoryPoint.Length)
        {
            return GuildResults.Failed;
        }
        uint dwWarID = (uint)war.ID;
        byte bySide = (uint)killer.Record.GuildID != (uint)war.GetGuild(0) ? (byte)1 : (byte)0;
        if (killer.Record.GuildID != war.GetGuild(bySide) || victim.Record.GuildID != war.GetGuild(1 - bySide))
            return GuildResults.Failed;
        uint dwVictoryPoint = 0;
        if (war.VictoryPointIndex != 0)
            dwVictoryPoint = GuildConstants.GuildWarVictoryPoint[war.VictoryPointIndex];
        string sql = GuildSql.GuildWarCombatResult(dwWarID, bySide, nPoint, killer.Record.GuildID, killer.CharID,
                                                   victim.Record.GuildID, victim.CharID);
        if (!Sql.ExecProcedure(sql, out int nResult))
            return GuildResults.DbFailed;
        if (nResult < 0)
            return GuildResults.Failed;
        war.SetPointGain(bySide, war.GetPointGain(bySide) + nPoint);
        InstanceGuildMember killerRecord = killer.Record;
        killerRecord.Contribution = killerRecord.Contribution + nPoint;
        killerRecord.GuildWarKill = killerRecord.GuildWarKill + 1;
        InstanceGuildMember victimRecord = victim.Record;
        victimRecord.GuildWarKilled = victimRecord.GuildWarKilled + 1;
        SendGuildWarCombatResult(victimName, killer, dwWarID, nPoint, victim, killerName);

        uint dwWinner = 0;
        DBTimestamp end = war.WarEndTime;
        if (end.Year != 0 && end.Month != 0 && end.Day != 0)
        {
            uint dwNow = PackedDateTime.GetLocal();
            uint dwEnd = ServerCommon.Shard.GameWorldContext.PackTime(0, end);
            if (PackedDateTime.Compare(dwEnd, dwNow) >= 0)
                dwWinner = WinnerByPoints(war);
        }
        if ((int)dwVictoryPoint > 0 && (uint)war.GetPointGain(bySide) >= dwVictoryPoint)
            dwWinner = (uint)war.GetGuild(bySide);
        if (dwWinner != 0)
        {
            ushort wResult = DBEndGuildWar(dwWinner, dwWarID);
            if (wResult != GuildResults.Ok)
            {
                Diagnostics.AssertFail("CGuildManager::OnCombatResult: end");
                return wResult;
            }
            SendGuildWarEnded(dwWarID, dwWinner);
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuildManager::OnGuildWarHostileRequest (0x43cb50, 0x7C00 with 0x7112): the guild master's
    /// request {war} to end a war; a <see cref="GuildJob"/> of 60 s carries it to the other guild
    /// (0x38F5 subtype 26 first). 1, or the error of the 0x3C01 answer. Any other opcode asserts.
    /// </summary>
    public ushort OnGuildWarHostileRequest(uint dwJID, ushort wOpcode, Msg msg)
    {
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
            return GuildResults.Failed;
        GuildJob job = new(_services);
        if (wOpcode != TransactionOpcodes.GuildWarHostile)
        {
            Diagnostics.AssertFail($"CGuildManager::OnGuildWarHostileRequest: 0x{wOpcode:X4}");
            job.Release();
            return GuildResults.Failed;
        }
        uint dwGuildID = user.GuildID;
        Guild? guild = FindGuildT(dwGuildID);
        if (guild == null)
        {
            job.Release();
            return GuildResults.GuildNotFound;
        }
        if (!guild.IsMemberMaster(user.CharID))
        {
            job.Release();
            return GuildResults.NotMaster;
        }
        uint dwWarID = msg.ReadUInt32();
        InstanceGuildWar? war = FindGuildWar(dwWarID);
        if (war == null || ((uint)war.GetGuild(0) != dwGuildID && (uint)war.GetGuild(1) != dwGuildID))
        {
            job.Release();
            return GuildResults.Failed;
        }
        if (msg.UnreadSize != 0)
            Diagnostics.AssertFail("CGuildManager::OnGuildWarHostileRequest: unread data");
        msg.SkipRemaining();
        uint dwTargetGuildID = (uint)war.GetGuild(0) == dwGuildID ? (uint)war.GetGuild(1) : (uint)war.GetGuild(0);
        job.Init(dwJID, wOpcode, 0, HostileRequestTimeout, dwWarID, dwTargetGuildID);
        SendHostileResult(dwWarID, dwGuildID);
        if (!_services.Transactions.StartJob(job, user, msg))
        {
            job.Release();
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CGuildManager::OnUnjoinHostileGuild (0x43ccf0, trs_guild_job::OnTimeout): the war ends with
    /// <paramref name="dwGuildID"/> as winner (0x38F5 subtype 28); a failure asserts and is logged.
    /// </summary>
    public void OnUnjoinHostileGuild(uint dwWarID, uint dwGuildID)
    {
        if (FindGuildWar(dwWarID) == null)
            return;
        int nError = DBEndGuildWar(dwGuildID, dwWarID);
        if (nError == GuildResults.Ok)
        {
            SendGuildWarEnded(dwWarID, dwGuildID);
            return;
        }
        Diagnostics.AssertFail("CGuildManager::OnUnjoinHostileGuild: end");
        // The original passes only the war ID and the guild ID for the three %d.
        Log.Printf(LogFlags.FatalToFile,
            $"UNJOIN_HOSTILE_GUILD ERROR[{nError}]!!! GUILDWARID[{(int)dwWarID}] RequestorGuildID[{(int)dwGuildID}] ");
    }
}
