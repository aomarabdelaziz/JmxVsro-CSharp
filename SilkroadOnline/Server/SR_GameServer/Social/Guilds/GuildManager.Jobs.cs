using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Guilds;

namespace JmxVsro.GameServer.Social.Guilds;

// CGuildManager (Guild.cpp): the guild jobs to the shard manager, their answers and failures, and
// the guild questions of trs_wait_response (5 / 6 / 10).
public sealed partial class GuildManager
{
    // The fields of trs_wait_response a guild job keeps in its own (settable) properties.
    private static uint RequesterOf(WaitResponse job) => job is GuildJob guildJob ? guildJob.JobRequester : job.Requester;
    private static uint TargetOf(WaitResponse job) => job is GuildJob guildJob ? guildJob.JobTarget : job.Target;
    private static uint Param1Of(WaitResponse job) => job is GuildJob guildJob ? guildJob.Value1 : job.Param1;
    private static uint Param2Of(WaitResponse job) => job is GuildJob guildJob ? guildJob.Value2 : 0;

    // WaitResponse_SendError<op>: the requester (+2C, taken as a JID) gets {2, error} when online.
    private void SendRequesterError(WaitResponse job, ushort wOpcode, ushort wError) =>
        _game.FindPlayerByJID(RequesterOf(job))?.SendError(wOpcode, wError);

    // WaitResponse_SendFailure<op>: the same ({2, WORD error}).
    private void SendRequesterFailure(WaitResponse job, ushort wOpcode, ushort wError)
    {
        if (_game.FindPlayerByJID(RequesterOf(job)) is { } pc && pc.AllocClientMsg(wOpcode) is { } msg)
        {
            msg.WriteByte(2);
            msg.WriteUInt16(wError);
            pc.SendClientMsg(msg);
        }
    }

    // GuildJob_SendAck: {1} under the opcode.
    private static void SendAck(PlayerCharacter pc, ushort wOpcode)
    {
        if (pc.AllocClientMsg(wOpcode) is { } msg)
        {
            msg.WriteByte(1);
            pc.SendClientMsg(msg);
        }
    }

    // GuildJob_AckRequester<op>: {1} to the requester; a gone requester asserts.
    private void AckRequester(GuildJob job, ushort wOpcode)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is { } pc)
            SendAck(pc, wOpcode);
        else
            Diagnostics.AssertFail("GuildJob_AckRequester: no requester");
    }

    /// <summary>
    /// CGuildManager::SendJoinFailed (sub_5CCBD0): kind 1 finds the requester and the target by
    /// JID, else by game ID; the log row 69 (error, kind) of the CharID of the first parameter;
    /// 0xB0F3 to the requester, 0xB0F8 to the target.
    /// </summary>
    private void SendJoinFailed(uint dwKind, WaitResponse job, ushort wError)
    {
        PlayerCharacter? requester;
        PlayerCharacter? target;
        if (dwKind == 1)
        {
            requester = _game.FindPlayerByJID(RequesterOf(job));
            target = _game.FindPlayerByJID(TargetOf(job));
        }
        else
        {
            requester = _game.FindPlayerByGameID(RequesterOf(job));
            target = _game.FindPlayerByGameID(TargetOf(job));
        }
        _game.Services.Log.LogCharByID(null, Param1Of(job), 69, wError, dwKind);
        requester?.SendError(GuildOpcodes.InviteAck, wError);
        target?.SendError(GuildOpcodes.InviteeAck, wError);
    }

    /// <summary>
    /// CGuildManager::OnWaitResponse (sub_5C8510): the answer of the target to a guild question
    /// of the requester (both by game ID). 5 the guild invitation (job 2), 6 the alliance
    /// invitation (job 11), 10 the guild war declaration (job 50; the lodged gold of both is
    /// checked, then taken from both, reason 10).
    /// </summary>
    internal void OnWaitResponse(WaitResponse job, byte byAnswer)
    {
        PlayerCharacter? requester = _game.FindPlayerByGameID(job.Requester);
        PlayerCharacter? target = _game.FindPlayerByGameID(job.Target);
        ushort wError = GuildError.Failed;
        switch (job.QueryType)
        {
            case QueryGuildInvite:
                if (requester == null)
                {
                    SendJoinFailed(0, job, GuildError.RequesterGone);
                    return;
                }
                if (target == null)
                {
                    SendJoinFailed(0, job, GuildError.Invalid);
                    return;
                }
                if (byAnswer != 1)
                {
                    SendJoinFailed(0, job, GuildError.Refused);
                    return;
                }
                if (SendGuildJobReq(0, target, requester, 2, 0) != 1)
                    SendJoinFailed(0, job, GuildError.Failed);
                return;
            case QueryAllianceInvite:
                if (requester != null && target != null)
                {
                    if (byAnswer == 1)
                    {
                        if (SendGuildJobReq(target.GuildID, null, requester, 11, target.CharID) != 1)
                            SendRequesterError(job, GuildOpcodes.AllianceInviteAck, GuildError.Failed);
                        return;
                    }
                    wError = GuildError.AllianceRefused;
                }
                SendRequesterError(job, GuildOpcodes.AllianceInviteAck, wError);
                return;
            case QueryGuildWar:
            {
                if (requester == null)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.RequesterGone);
                    return;
                }
                if (target == null)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.Invalid);
                    return;
                }
                if (requester.Guild is not { MasterRecord: { } requesterMaster } || (uint)requesterMaster.CharID != requester.CharID)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.NotMaster);
                    return;
                }
                if (target.Guild is not { MasterRecord: { } targetMaster } || (uint)targetMaster.CharID != target.CharID)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.TargetNotMaster);
                    return;
                }
                if (byAnswer != 1)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.Refused);
                    return;
                }
                uint dwGold = job.GuildJob.Dw08;
                if (target.Record.RemainGold < dwGold)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.Gold);
                    return;
                }
                if (requester.Record.RemainGold < dwGold)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.WarGold);
                    return;
                }
                int nResult = SendGuildJobReq(0, target, requester, 50, 0, job.GuildJob);
                if (nResult != 1)
                {
                    SendRequesterError(job, GuildOpcodes.WarAck, GuildError.Failed);
                    return;
                }
                requester.OffsetGold(_game.Services.Log, -(long)dwGold, 10, nResult, 0);
                target.OffsetGold(_game.Services.Log, -(long)job.GuildJob.Dw08, 10, 1, 0);
                return;
            }
            default:
                Diagnostics.AssertFail("CGuildManager::OnWaitResponse: query type " + job.QueryType);
                return;
        }
    }

    /// <summary>
    /// CGuildManager::SendGuildJobReq (sub_5C80A0): a guild job of the query type for the player,
    /// its fields by type (see the remarks of the original), started; 1 when it started. A type
    /// that needs a guild the player has not, or an unknown type, gives 0 without a job; a job
    /// that does not start fails with 2 (OnTrsFailed) and gives 0.
    /// </summary>
    /// <param name="dwValue">The value (a CharID, guild ID or amount by type).</param>
    /// <param name="arg">The other player (2, 50) or the member (3) or the old attributes (43, a uint).</param>
    /// <param name="pc">The requester.</param>
    /// <param name="byQueryType">The job kind.</param>
    /// <param name="dwValue2">The second value.</param>
    /// <param name="warData">The war data of type 50.</param>
    /// <param name="text">The text(s) of types 10 (two), 33 and 37.</param>
    /// <param name="pairs">The permission pairs of type 20.</param>
    internal int SendGuildJobReq(uint dwValue, object? arg, PlayerCharacter pc, byte byQueryType, uint dwValue2,
                                 GuildJobData warData = default, string? text = null, string? text2 = null,
                                 IReadOnlyList<(uint, uint)>? pairs = null)
    {
        GuildJob job = new(_game, pc.GameID) { QueryType = byQueryType };
        Guild? guild;
        switch (byQueryType)
        {
            case 50:
                job.JobRequester = pc.JID;
                job.Value1 = pc.GuildID;
                job.Value2 = (arg as PlayerCharacter)?.GuildID ?? 0;
                job.WarData = warData;
                break;
            case 0:
                job.JobRequester = pc.JID;
                job.Value1 = pc.CharID;
                job.Name = text ?? string.Empty;
                break;
            case 2:
                guild = pc.Guild;
                if (guild == null)
                {
                    Diagnostics.Log(LogFlags.Warning, "can't find guild to join! (CGuildMamager::SendOlappedGuildJobReqToSM())");
                    return 0;
                }
                if (arg is not PlayerCharacter other)
                {
                    Diagnostics.AssertFail("CGuildManager::SendGuildJobReq: not a player");
                    return 0;
                }
                job.JobRequester = pc.JID;
                job.JobTarget = other.JID;
                job.SubjectID = guild.GetID();
                job.Value1 = pc.CharID;
                job.Value2 = other.CharID;
                break;
            case 3:
            {
                guild = pc.Guild;
                if (guild == null)
                {
                    Diagnostics.Log(LogFlags.Warning, "can't find guild to leave! (maybe dismissed) (CGuildMamager::SendOlappedGuildJobReqToSM())");
                    return 0;
                }
                if (arg is not GuildMember member)
                {
                    Diagnostics.Log(LogFlags.Warning, "invalid guild member ptr! (CGuildMamager::SendOlappedGuildJobReqToSM())");
                    return 0;
                }
                job.JobRequester = pc.JID;
                job.JobTarget = MemberPC(member)?.JID ?? 0;
                job.Value2 = dwValue2;
                job.Value1 = dwValue;
                job.SubjectID = guild.GetID();
                break;
            }
            case 1:
                job.JobRequester = pc.JID;
                job.SubjectID = dwValue;
                job.Value1 = dwValue2;
                break;
            case 9:
            case 21:
            case 39:
                job.JobRequester = pc.JID;
                job.SubjectID = pc.GuildID;
                break;
            case 16:
            case 19:
            case 20:
            case 30:
            case 33:
                job.JobRequester = pc.JID;
                job.Value1 = dwValue;
                job.SubjectID = pc.GuildID;
                job.Pairs = pairs ?? [];
                job.Text = text ?? string.Empty;
                break;
            case 36:
                job.JobRequester = pc.JID;
                job.SubjectID = pc.GuildID;
                job.Value1 = pc.CharID;
                job.Value2 = dwValue;
                break;
            case 37:
                job.JobRequester = pc.JID;
                job.SubjectID = pc.GuildID;
                job.JobTarget = dwValue;
                job.Text = text ?? string.Empty;
                break;
            case 38:
                job.JobRequester = pc.JID;
                job.SubjectID = pc.GuildID;
                if (arg is byte[] crest)
                    crest.AsSpan(0, Math.Min(0x100, crest.Length)).CopyTo(job.Data);
                break;
            case 40:
                if (pc.Guild is not { } allianceGuild)
                    return 0;
                job.JobRequester = pc.JID;
                job.SubjectID = allianceGuild.AllianceIDChecked;
                if (arg is byte[] allianceCrest)
                    allianceCrest.AsSpan(0, Math.Min(0x100, allianceCrest.Length)).CopyTo(job.Data);
                break;
            case 41:
                if (pc.Guild is not { } crestGuild)
                    return 0;
                job.JobRequester = pc.JID;
                job.SubjectID = crestGuild.AllianceIDChecked;
                break;
            case 43:
                if (pc.Guild == null)
                    return 0;
                job.JobRequester = pc.JID;
                job.Value3 = arg is uint dwOld ? dwOld : 0;
                job.Value2 = dwValue2;
                job.Value1 = dwValue;
                job.SubjectID = pc.GuildID;
                break;
            case 42:
            case 44:
            case 46:
                if (pc.Guild == null)
                    return 0;
                goto case 10;
            case 10:
            case 11:
            case 17:
                job.JobRequester = pc.JID;
                job.Value2 = dwValue2;
                job.Value1 = dwValue;
                job.SubjectID = pc.GuildID;
                if (byQueryType == 10)
                {
                    job.Text = text ?? string.Empty;
                    job.Text2 = text2 ?? string.Empty;
                }
                break;
            default:
                return 0;
        }
        int nResult = _game.Transactions.Start(job);
        if (nResult == 1)
            return nResult;
        job.OnFailure(GuildError.Failed);
        return 0;
    }

    /// <summary>
    /// CGuildManager::OnTrsFailed (sub_5CC8D0): a failed question 0x3080 answers by its type (5
    /// the join failure, 6 0xB0FB, 10 0xB110); a failed guild job 0xB8F7 by its type. Any other
    /// pair asserts.
    /// </summary>
    /// <remarks>
    /// The question's requester is a game ID; the original's WaitResponse_SendError still looks
    /// it up as a JID (types 6 and 10), which the port keeps.
    /// </remarks>
    internal void OnTrsFailed(WaitResponse job, ushort wError)
    {
        if (job.Opcode != GuildOpcodes.JobAnswer)
        {
            switch (job.QueryType)
            {
                case QueryGuildInvite:
                    SendJoinFailed(0, job, wError);
                    break;
                case QueryAllianceInvite:
                    SendRequesterError(job, GuildOpcodes.AllianceInviteAck, wError);
                    break;
                case QueryGuildWar:
                    SendRequesterError(job, GuildOpcodes.WarAck, wError);
                    break;
                default:
                    Diagnostics.AssertFail("CGuildManager::OnTrsFailed: query type " + job.QueryType);
                    break;
            }
            return;
        }
        switch (job.QueryType)
        {
            case 0: SendCreateFailed(job, wError); break;
            case 1: SendRequesterError(job, GuildOpcodes.DisbandAck, wError); break;
            case 2: SendJoinFailed(1, job, wError); break;
            case 3: SendRequesterError(job, Param2Of(job) == 1 ? GuildOpcodes.LeaveAck : GuildOpcodes.KickAck, wError); break;
            case 9: SendRequesterError(job, GuildOpcodes.LevelUpAck, wError); break;
            case 10: SendRequesterError(job, GuildOpcodes.NoticeAck, wError); break;
            case 11: SendRequesterError(job, GuildOpcodes.AllianceInviteAck, wError); break;
            case 16: SendRequesterError(job, GuildOpcodes.LeaveAllianceAck, wError); break;
            case 17: SendRequesterError(job, GuildOpcodes.KickAllianceGuildAck, wError); break;
            case 19: SendRequesterError(job, GuildOpcodes.TransferMasterAck, wError); break;
            case 20: SendRequesterError(job, GuildOpcodes.PermissionsAck, wError); break;
            case 30: SendRequesterError(job, GuildOpcodes.BootyAck, wError); break;
            case 33: SendRequesterError(job, GuildOpcodes.NameAck, wError); break;
            case 36: SendB250Failure(job, wError); break;
            case 37: SendRequesterFailure(job, GuildOpcodes.NicknameAck, wError); break;
            case 38: LogCrestFailed(job, true, "Failed to register guild crest for [{0}] guild"); break;
            case 39: LogCrestFailed(job, true, "Failed to unregister guild crest for [{0}] guild"); break;
            case 40: LogCrestFailed(job, false, "Failed to register alliance crest by char [{0}]"); break;
            case 41: LogCrestFailed(job, false, "Failed to unregister alliance crest by char [{0}]"); break;
            case 42: SendRequesterFailure(job, GuildOpcodes.DonateSPAck, wError); break;
            case 43: SendRequesterFailure(job, GuildOpcodes.MercenaryAttrAck, wError); break;
            case 44: break;
            case 46: SendRequesterFailure(job, GuildOpcodes.SiegeAuthorityAck, wError); break;
            case 50: SendRequesterError(job, GuildOpcodes.WarAck, wError); break;
            default:
                Diagnostics.AssertFail("CGuildManager::OnTrsFailed: query type " + job.QueryType);
                break;
        }
    }

    // LogGuildCrest*Failed (sub_5CD020 / sub_5CD100) and LogCrest*Failed: 0x1000000 with the guild name or the player's name.
    private void LogCrestFailed(WaitResponse job, bool bGuildName, string format)
    {
        if (_game.FindPlayerByJID(RequesterOf(job)) is { } pc)
            Diagnostics.Log(LogFlags.Warning, string.Format(format, bGuildName ? pc.GuildName : pc.Name));
    }

    // sub_5CCB50: 0xB0F0 {2, error} to the requester and the log row 62 (of the player, or of the CharID +34).
    private void SendCreateFailed(WaitResponse job, ushort wError)
    {
        PlayerCharacter? pc = _game.FindPlayerByJID(RequesterOf(job));
        pc?.SendError(GuildOpcodes.CreateAck, wError);
        if (pc != null)
            _game.Services.Log.LogChar(null, pc, 62, wError, 0);
        else
            _game.Services.Log.LogCharByID(null, Param1Of(job), 62, wError, 0);
    }

    // sub_5CCE50: 0xB250 {2, error[, the name of the lock member with 0x4C48]}.
    private void SendB250Failure(WaitResponse job, ushort wError)
    {
        if (_game.FindPlayerByJID(RequesterOf(job)) is not { } pc || pc.AllocClientMsg(GuildOpcodes.Ack7250) is not { } msg)
            return;
        msg.WriteByte(2);
        msg.WriteUInt16(wError);
        if (wError == GuildError.Locked)
        {
            string name = string.Empty;
            if (base.FindGuild(job.SubjectID) is { LockMember.Record: { } lockRecord })
                name = lockRecord.CharName;
            msg.WriteString(name);
        }
        pc.SendClientMsg(msg);
    }

    /// <summary>CGuildManager::OnJobResult (sub_5C8990): the answer of the guild job by its type; an unknown type asserts.</summary>
    internal void OnJobResult(GuildJob job)
    {
        switch (job.QueryType)
        {
            case 0: OnGuildCreated(job); break;
            case 1:
                // sub_5C8B00 OnGuildLeft: the leave penalty timed job (2, 1, 259200 s), then {1}.
                if (_game.FindPlayerByJID(job.JobRequester) is { } leaver)
                {
                    leaver.TimedJobMgr.AddJob(_game, PlayerGuild.TimedJobPenalty, PlayerGuild.TimedJobGuildPenalty, PlayerGuild.LeaveJobSeconds, 1, 0, 0, 0, 0, 0, 0);
                    SendAck(leaver, GuildOpcodes.DisbandAck);
                }
                break;
            case 2: OnGuildJoined(job); break;
            case 3:
                if (_game.FindPlayerByJID(job.JobRequester) is { } remover)
                    SendAck(remover, job.Value2 == 1 ? GuildOpcodes.LeaveAck : GuildOpcodes.KickAck);
                break;
            case 9: OnGuildLevelUp(job); break;
            case 10:
                if (_game.FindPlayerByJID(job.JobRequester) is not { } noticePC || FindGuild(job.SubjectID) == null)
                {
                    Diagnostics.AssertFail("CGuildManager::OnJobAckB0F9: player or guild");
                    break;
                }
                SendAck(noticePC, GuildOpcodes.NoticeAck);
                break;
            case 11: case 13: case 30: case 38: case 39: case 40: case 41: case 44: case 50:
                return;
            case 16: AckRequester(job, GuildOpcodes.LeaveAllianceAck); break;
            case 17: AckRequester(job, GuildOpcodes.KickAllianceGuildAck); break;
            case 19: OnMasterTransferred(job); break;
            case 20: AckRequester(job, GuildOpcodes.PermissionsAck); break;
            case 21: AckRequester(job, GuildOpcodes.ElectionAck); break;
            case 33: AckRequester(job, GuildOpcodes.NameAck); break;
            case 36: OnRequestB250Done(job); break;
            case 37: OnNicknameUpdated(job); break;
            case 42: OnSPDonated(job); break;
            case 43: OnMercenaryAttrPaid(job); break;
            case 46: OnSiegeAuthorityUpdated(job); break;
            default:
                Diagnostics.AssertFail("CGuildManager::OnJobResult: query type " + job.QueryType);
                break;
        }
    }

    // sub_5C8BF0: the fee (500000, PayGold500000), the log 61 "Gold: %I64d ==> %I64d", 0xB0F0 {1, the guild 0xFF}, the guild info.
    private void OnGuildCreated(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc)
        {
            _game.Services.Log.LogCharByID(null, job.Value1, 61, 0, 0);
            return;
        }
        long nGoldBefore = pc.Record.RemainGold;
        // CGObjPC::PayGold500000 (GObjPC.cpp:5072): 500000 gold (reason 4), the backup 0x80.
        pc.OffsetGold(_game.Services.Log, -500000, 4, 1, 0);
        _game.BackupPlayer(pc, 0x80);
        _game.Services.Log.LogChar($"Gold: {nGoldBefore} ==> {pc.Record.RemainGold}", pc, 61, 1, 0);
        Msg? msg = pc.AllocClientMsg(GuildOpcodes.CreateAck);
        msg?.WriteByte(1);
        Guild? guild = FindGuild(job.Value2);
        if (guild != null)
        {
            guild.AttachPC(pc);
            if (msg != null)
                guild.WriteToMsg(msg, 0xFF);
        }
        else
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildCreated: guild");
        }
        if (msg != null)
            pc.SendClientMsg(msg);
        if (guild != null)
            pc.SendGuildInfo(_game);
    }

    // sub_5C8D40: the log 68 (guild name); the new member's player joins and gets the guild data.
    private void OnGuildJoined(GuildJob job)
    {
        if (FindGuild(job.SubjectID) is not { } guild)
            return;
        string guildName = guild.Name;
        if (_game.FindPlayerByJID(job.JobTarget) is not { } pc)
        {
            _game.Services.Log.LogCharByID(guildName, job.Value2, 68, 0, 0);
            return;
        }
        _game.Services.Log.LogChar(guildName, pc, 68, 0, 0);
        guild.AttachPC(pc);
        SendGuildData(guild, pc);
    }

    /// <summary>
    /// The guild data of a player (the tail of OnGuildJoined sub_5C8D40, also the enter world):
    /// 0x34B3, the guild (Serialize 0xFF) split under 0x3101, 0x34B4, the alliance 0x3102, the
    /// hostile wars 0x3109 when there are any, and the guild info to the region.
    /// </summary>
    internal void SendGuildData(Guild guild, PlayerCharacter pc)
    {
        if (pc.AllocClientMsg(GuildOpcodes.DataBegin) is { } begin)
            pc.SendClientMsg(begin);
        ServerCommon.Util.ByteStream stream = new(0x8000);
        guild.Serialize(stream, 0xFF);
        pc.SendSplit(stream.Data, GuildOpcodes.Data);
        if (pc.AllocClientMsg(GuildOpcodes.DataEnd) is { } end)
            pc.SendClientMsg(end);
        if (FindGuildAlliance(guild.AllianceIDChecked) is { } alliance && pc.AllocClientMsg(GuildOpcodes.AllianceInfo) is { } allianceMsg)
        {
            alliance.WriteToMsg(_game, allianceMsg);
            pc.SendClientMsg(allianceMsg);
        }
        if (guild.HostileCount != 0 && pc.AllocClientMsg(GuildOpcodes.HostileWars) is { } wars)
        {
            guild.WriteHostileWars(_game, wars);
            pc.SendClientMsg(wars);
        }
        pc.SendGuildInfo(_game);
    }

    // sub_5C8FD0: the fee of the level before the level-up (reason 5), the backup 0x80, {1}, the log 65.
    private void OnGuildLevelUp(GuildJob job)
    {
        uint dwGuildID = job.SubjectID;
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc || FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnGuildLevelUp: player or guild");
            return;
        }
        byte byLevel = guild.LevelChecked;
        if (byLevel < 2 || byLevel > 5)
            Diagnostics.AssertFail("CGuildManager::OnGuildLevelUp: level " + byLevel);
        byLevel = byLevel < 2 ? (byte)2 : byLevel >= 5 ? (byte)5 : byLevel;
        pc.OffsetGold(_game.Services.Log, -Guild.LevelUpGold[byLevel - 1], 5, 1, 0);
        _game.BackupPlayer(pc, 0x80);
        SendAck(pc, GuildOpcodes.LevelUpAck);
        _game.Services.Log.LogCharByID(guild.Name, pc.CharID, 65, dwGuildID, byLevel);
    }

    // sub_5C92D0: {1}, the log 85 "[Guild : %s]GuildMaster : %s =====> %s" of the player and of the new master online.
    private void OnMasterTransferred(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc)
        {
            Diagnostics.AssertFail("CGuildManager::OnMasterTransferred: player");
            return;
        }
        SendAck(pc, GuildOpcodes.TransferMasterAck);
        if (FindGuild(job.SubjectID) is not { } guild)
            return;
        string master = guild.MasterRecord!.CharName;
        string desc = $"[Guild : {guild.Name}]GuildMaster : {pc.Name} =====> {master}";
        _game.Services.Log.LogChar(desc, pc, 85, 0, 0);
        if (_game.FindPlayerByName(master) is { } masterPC)
            _game.Services.Log.LogChar(desc, masterPC, 85, 0, 0);
    }

    // sub_5C9650: {1} under 0xB250 (value 1, log 78) or 0xB251 (log 79).
    private void OnRequestB250Done(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc)
        {
            Diagnostics.AssertFail("CGuildManager::OnRequestB250Done: player");
            return;
        }
        bool bFirst = job.Value2 == 1;
        SendAck(pc, bFirst ? GuildOpcodes.Ack7250 : GuildOpcodes.Ack7251);
        if (FindGuild(job.SubjectID) is not { } guild)
            return;
        _game.Services.Log.LogCharByID(guild.Name, pc.CharID, bFirst ? (byte)78 : (byte)79, pc.GuildID, 0);
    }

    // sub_5C97C0: 0xB256 {1, guild, CharID, nickname}; the log 80 "GuildNick Updated to [%s] by [%s]" of the member.
    private void OnNicknameUpdated(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc)
        {
            Diagnostics.AssertFail("CGuildManager::OnNicknameUpdated: player");
            return;
        }
        if (pc.AllocClientMsg(GuildOpcodes.NicknameAck) is { } msg)
        {
            msg.WriteByte(1);
            msg.WriteUInt32(job.SubjectID).WriteUInt32(job.JobTarget);
            msg.WriteString(job.Text);
            pc.SendClientMsg(msg);
        }
        _game.Services.Log.LogCharByID($"GuildNick Updated to [{job.Text}] by [{pc.Name}]", job.JobTarget, 80, 0, 0);
    }

    // sub_5C98E0: the skill points go, the backup 0x80, 0xB258 {1, points}, the log 73.
    private void OnSPDonated(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc)
        {
            Diagnostics.AssertFail("CGuildManager::OnSPDonated: player");
            return;
        }
        uint dwSP = job.Value2;
        pc.OffsetSkillPoint(-(int)dwSP, 0);
        _game.BackupPlayer(pc, 0x80);
        if (pc.AllocClientMsg(GuildOpcodes.DonateSPAck) is { } msg)
        {
            msg.WriteByte(1);
            msg.WriteUInt32(dwSP);
            pc.SendClientMsg(msg);
        }
        _game.Services.Log.LogChar($"Invested {dwSP} SP to guild [{pc.GuildName}]", pc, 73, dwSP, 0);
    }

    // sub_5C99A0: the gold (reason 15), the backup 0x80, the mercenary bonus, the log 84 (new attribute, guild attribute).
    private void OnMercenaryAttrPaid(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc || pc.Guild is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnMercenaryAttrPaid: player or guild");
            return;
        }
        if (!guild.IsMemberMaster(pc.CharID))
            Diagnostics.AssertFail("CGuildManager::OnMercenaryAttrPaid: not master");
        pc.OffsetGold(_game.Services.Log, -(long)job.Value1, 15, 1, 0);
        _game.BackupPlayer(pc, 0x80);
        pc.CosMgr.ApplyMercenaryGuildBonus();
        _game.Services.Log.LogCharByID(null, pc.CharID, 84, (byte)job.Value3, guild.Record!.MercenaryAttr);
    }

    // sub_5C9A80: 0xB0FF {1, guild, CharID, authority}; the log 230.
    private void OnSiegeAuthorityUpdated(GuildJob job)
    {
        if (_game.FindPlayerByJID(job.JobRequester) is not { } pc || pc.Guild is not { } guild)
        {
            Diagnostics.AssertFail("CGuildManager::OnSiegeAuthorityUpdated: player or guild");
            return;
        }
        if (!guild.IsMemberMaster(pc.CharID))
            Diagnostics.AssertFail("CGuildManager::OnSiegeAuthorityUpdated: not master");
        if (pc.AllocClientMsg(GuildOpcodes.SiegeAuthorityAck) is { } msg)
        {
            msg.WriteByte(1);
            msg.WriteUInt32(job.SubjectID).WriteUInt32(job.Value1);
            msg.WriteByte((byte)job.Value2);
            pc.SendClientMsg(msg);
        }
        _game.Services.Log.LogCharByID($"Guild Member[DBID: {(int)job.Value1}] Authority Updated to [{(int)job.Value2}] by [{pc.Name}]", pc.CharID, 230, 0, 0);
    }
}

/// <summary>
/// The guild questions of trs_wait_response (query types 5 / 6 / 10): the timeout fails with
/// 0x4C10; the answer goes to CGuildManager::OnWaitResponse, a gone target or a failure to
/// CGuildManager::OnTrsFailed. Type 10 asks with the requester guild's name and the war request.
/// </summary>
public sealed class GuildWaitQuery : IWaitResponseQuery
{
    /// <inheritdoc/>
    public ushort TimeoutError => GuildError.TimedOut;

    /// <inheritdoc/>
    public bool WriteQuestion(Game game, WaitResponse job, PlayerCharacter target, Msg msg)
    {
        if (job.QueryType == GuildManager.QueryGuildWar)
        {
            msg.WriteString(game.Guilds.FindGuild(job.SubjectID)?.Name ?? string.Empty);
            job.GuildJob.Write(msg);
        }
        return true;
    }

    /// <inheritdoc/>
    public void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer) =>
        game.Guilds.OnWaitResponse(job, byAnswer);

    /// <inheritdoc/>
    public void OnFailed(Game game, WaitResponse job, ushort wError) => game.Guilds.OnTrsFailed(job, wError);
}
