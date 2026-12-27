using System.Globalization;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.TradeJobs;

/// <summary>
/// The answers of the trijob jobs (GObjPC.cpp: OnTrijobJob and its kinds 997 .. 1215, and
/// CGObjPC::OnQueryFailed type 13) and the post of a job (PostTrijobJob, GObjPC_MsgHandler.cpp:807).
/// </summary>
public static class TrijobAnswers
{
    /// <summary>MSG_TRIJOB_JOIN_ACK.</summary>
    public const ushort JoinAck = 0xB0E1;
    /// <summary>MSG_TRIJOB_LEAVE_ACK.</summary>
    public const ushort LeaveAck = 0xB0E2;
    /// <summary>MSG_TRIJOB_NICKNAME_ACK.</summary>
    public const ushort NickNameAck = 0xB0E3;
    /// <summary>MSG_TRIJOB_RANKING_ACK.</summary>
    public const ushort RankingAck = 0xB0E4;
    /// <summary>MSG_TRIJOB_REWARD_ACK.</summary>
    public const ushort RewardAck = 0xB0E5;
    /// <summary>MSG_TRIJOB_OLD_DATA_ACK.</summary>
    public const ushort OldDataAck = 0xB0E6;

    /// <summary>The enroll fee per level above the lowest level (5000 x (level - 20)).</summary>
    public const int JoinFee = 5000;
    /// <summary>TRIJOB_MIN_LEVEL: the lowest level that may join a job.</summary>
    public const byte MinLevel = 20;
    /// <summary>The fee of a new nick name per level when the player has one.</summary>
    public const int RenameFee = 50000;
    /// <summary>TRIJOB_REJOIN_DELAY: the seconds a player who left a job may not join (timed job 2 / 2).</summary>
    public const int RejoinDelay = 604800;
    /// <summary>The penalty timed job of a job left (category 2, job ID 2).</summary>
    public const int RejoinJobID = 2;

    // The gold reasons of the enroll fee and the nick name fee.
    private const int GoldReasonJoin = 13, GoldReasonNickName = 14;

    private enum QueryResult
    {
        // QUERY_DONE: the player is free again (OnUnpost).
        Done,
        // QUERY_RETURN: no OnUnpost.
        Return,
    }

    /// <summary>
    /// PostTrijobJob (GObjPC_MsgHandler.cpp:807): a job of the kind with the data, posted to the
    /// overlap task <paramref name="nTask"/> (GameDBJob_Post: task 1 for 1, else task 0). False when it
    /// cannot be made or posted.
    /// </summary>
    public static bool Post(Game game, PlayerCharacter pc, TrijobJobKind kind, TrijobJobData data, int nTask)
    {
        TrijobJob job = new(game);
        if (!job.Init(pc, kind, data))
        {
            job.ReturnToPool();
            return false;
        }
        return game.PostTrijobJob(job, nTask);
    }

    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for an AQ_Trijob (type 13). Succeeded (OnTrijobJob): the answer
    /// of the kind (kinds 3 and 4 have none); a done answer frees the player (OnUnpost). Failed
    /// (OnQueryFailed): the error answer of the kind, then "AQ Failed! Log out!! [AQType: 13]" and
    /// the player is disconnected (4).
    /// </summary>
    public static void OnJobResult(Game game, PlayerCharacter pc, TrijobJob job, bool bSucceeded)
    {
        if (!bSucceeded)
        {
            OnJobFailed(game, pc, job);
            return;
        }
        QueryResult eResult = job.Kind switch
        {
            TrijobJobKind.QueryOldInfo => OnJoined(game, pc, job),
            TrijobJobKind.CanAssignNickName => OnNickNameChecked(pc, job),
            TrijobJobKind.AssignNickName => OnNickNameAssigned(game, pc, job),
            TrijobJobKind.GetOldData => OnOldDataLoaded(pc, job),
            TrijobJobKind.InsertSafeTrade => OnSafeTradeInserted(game, pc, job),
            TrijobJobKind.DeleteSafeTrade => OnLeft(game, pc),
            _ => QueryResult.Done,
        };
        if (eResult == QueryResult.Done)
            job.OnUnpost();
    }

    /// <summary>
    /// OnTrijobJoined (GObjPC.cpp:1000; kind 0): a result of 0 or less answers 0x4828. The enroll fee
    /// 5000 x (level - 20) is paid (reason 13); a trader gets the safe trade record of the character
    /// (selected at once, "WHERE CharID = %d"; a failed select or not one record asserts and answers 2),
    /// the others the job; then 0xB0E1 {1, type, the old level, the old experience}, the save (0x480),
    /// the char log 0x5D "JobType: %s, Enroll Fee: %u" and the job that deletes the old data (task 1;
    /// a failure is logged).
    /// </summary>
    private static QueryResult OnJoined(Game game, PlayerCharacter pc, TrijobJob job)
    {
        if (unchecked((int)job.Result) <= 0)
        {
            pc.SendError(JoinAck, 0x4828);
            return QueryResult.Done;
        }
        uint dwFee = unchecked((uint)(JoinFee * (pc.Level - MinLevel)));
        pc.OffsetGold(game.Services.Log, -(long)dwFee, GoldReasonJoin, 1, 0);
        byte byType = job.Data.ByteValue;
        (byte byOldLevel, int nOldExp) = job.OldJobs[0];
        if (byType == TrijobType.Trader)
        {
            game.CountQuery();
            List<InstanceCharTrijobSafeTrade> list = [];
            string clause = string.Create(CultureInfo.InvariantCulture, $"WHERE CharID = {unchecked((int)pc.CharID)}");
            if (!game.Services.Queries.SelectWhere(ShardTableSlot.CharTrijobSafeTrade, clause, list))
            {
                Diagnostics.AssertFail("OnTrijobJoined: the safe trade select");
                pc.SendError(JoinAck, 2);
                return QueryResult.Done;
            }
            if (list.Count != 1)
            {
                Diagnostics.AssertFail("OnTrijobJoined: the safe trade records");
                foreach (InstanceCharTrijobSafeTrade record in list)
                    record.Owner?.FreeRecord(record);
                pc.SendError(JoinAck, 2);
                return QueryResult.Done;
            }
            pc.SetTraderJob(byType, byOldLevel, nOldExp, list[0]);
        }
        else
        {
            pc.SetTrijob(byType, byOldLevel, nOldExp);
        }

        if (pc.AllocClientMsg(JoinAck) is { } msg)
        {
            msg.WriteByte(1).WriteByte(byType).WriteByte(byOldLevel).WriteUInt32(unchecked((uint)nOldExp));
            pc.SendClientMsg(msg);
        }
        game.BackupPlayer(pc, 0x480);
        game.Services.Log.LogChar($"JobType: {pc.GetTrijobTypeName()}, Enroll Fee: {dwFee}", pc, 0x5D, 0, 0);

        TrijobJob delete = new(game);
        if (!delete.Init(pc, TrijobJobKind.DeleteOldData, default))
        {
            Diagnostics.Log(LogFlags.Warning, "Failed to initialize Trijob AQ for Deleting Old Data");
            delete.ReturnToPool();
        }
        else if (!game.PostTrijobJob(delete, 1))
        {
            Diagnostics.Log(LogFlags.Warning, "Failed to post Trijob AQ for Deleting Old Data");
        }
        return QueryResult.Done;
    }

    /// <summary>TrijobNameError (GObjPC.cpp:844): -2 0x4826, -1 0x4825, else 2.</summary>
    public static ushort NameError(int nResult) => nResult == -2 ? (ushort)0x4826 : nResult != -1 ? (ushort)2 : (ushort)0x4825;

    /// <summary>OnTrijobNickNameChecked (GObjPC.cpp:1073; kind 1): 0xB0E3 {1, 0, the name} or {2, the error, 0, the name}.</summary>
    private static QueryResult OnNickNameChecked(PlayerCharacter pc, TrijobJob job)
    {
        int nResult = unchecked((int)job.Result);
        if (pc.AllocClientMsg(NickNameAck) is not { } msg)
            return QueryResult.Done;
        if (nResult > 0)
            msg.WriteByte(1).WriteByte(0);
        else
            msg.WriteByte(2).WriteUInt16(NameError(nResult)).WriteByte(0);
        msg.WriteString(job.Data.Name);
        pc.SendClientMsg(msg);
        return QueryResult.Done;
    }

    /// <summary>
    /// OnTrijobNickNameAssigned (GObjPC.cpp:1100; kind 2): a result of 0 or less answers {2, the error,
    /// 1, the name}. A player with a nick name pays 50000 x level (reason 14); the char log 0x5F
    /// "NickName Update: %s -> %s, Fee: %u", the old name leaves the game's nick name map and the new
    /// one joins it, the record takes it, 0xB0E3 {1, 1, the name} and the save (0x80).
    /// </summary>
    private static QueryResult OnNickNameAssigned(Game game, PlayerCharacter pc, TrijobJob job)
    {
        int nResult = unchecked((int)job.Result);
        string newName = job.Data.Name;
        if (nResult <= 0)
        {
            if (pc.AllocClientMsg(NickNameAck) is { } error)
            {
                error.WriteByte(2).WriteUInt16(NameError(nResult)).WriteByte(1).WriteString(newName);
                pc.SendClientMsg(error);
            }
            return QueryResult.Done;
        }
        uint dwFee = 0;
        if (pc.NickName.Length > 0)
        {
            dwFee = unchecked((uint)(RenameFee * pc.Level));
            pc.OffsetGold(game.Services.Log, -(long)dwFee, GoldReasonNickName, 1, 0);
        }
        game.Services.Log.LogChar($"NickName Update: {pc.NickName} -> {newName}, Fee: {dwFee}", pc, 0x5F, 0, 0);
        if (pc.NickName.Length > 0)
            game.RemovePlayerName2(pc.NickName);
        if (newName.Length != 0)
            game.AddPlayerName2(newName, pc);
        pc.Record.NickName16 = newName;
        if (pc.AllocClientMsg(NickNameAck) is { } msg)
        {
            msg.WriteByte(1).WriteByte(1).WriteString(newName);
            pc.SendClientMsg(msg);
        }
        game.BackupPlayer(pc, 0x80);
        return QueryResult.Done;
    }

    /// <summary>OnTrijobOldDataLoaded (GObjPC.cpp:1145; kind 5): a count of 0 or less answers 0x4829; else 0xB0E6 {1, the three old jobs}.</summary>
    private static QueryResult OnOldDataLoaded(PlayerCharacter pc, TrijobJob job)
    {
        if (unchecked((int)job.Result) <= 0)
        {
            pc.SendError(OldDataAck, 0x4829);
            return QueryResult.Done;
        }
        if (pc.AllocClientMsg(OldDataAck) is { } msg)
        {
            msg.WriteByte(1);
            foreach ((byte byLevel, int nExp) in job.OldJobs)
                msg.WriteByte(byLevel).WriteUInt32(unchecked((uint)nExp));
            pc.SendClientMsg(msg);
        }
        return QueryResult.Done;
    }

    /// <summary>
    /// OnTrijobSafeTradeInserted (GObjPC.cpp:1166; kind 6): the job of kind 0 for the same data (task
    /// 0); when it cannot be made or posted 0xB0E1 {2, 2} and the player stays busy (no OnUnpost).
    /// </summary>
    private static QueryResult OnSafeTradeInserted(Game game, PlayerCharacter pc, TrijobJob job)
    {
        TrijobJob query = new(game);
        if (!query.Init(pc, TrijobJobKind.QueryOldInfo, job.Data))
        {
            query.ReturnToPool();
            pc.SendError(JoinAck, 2);
            return QueryResult.Return;
        }
        if (game.PostTrijobJob(query, 0))
            return QueryResult.Done;
        pc.SendError(JoinAck, 2);
        return QueryResult.Return;
    }

    /// <summary>
    /// OnTrijobLeft (GObjPC.cpp:1183; kind 7): the job is left: the timed job of a week (category 2,
    /// job ID 2), the trijob record reset, the nick name cleared, the save (0x480) and 0xB0E2 {1}.
    /// </summary>
    private static QueryResult OnLeft(Game game, PlayerCharacter pc)
    {
        LeaveJob(game, pc);
        return QueryResult.Done;
    }

    /// <summary>
    /// The leave of a job (OnTrijobLeft, and OnTrijobLeaveReq for a thief or hunter): the rejoin
    /// penalty (RegisterTimedJob (2, 2, 604800)), <see cref="PlayerCharacter.ResetTrijob"/>, the nick
    /// name cleared (PassTextToRecord), the save (0x480) and 0xB0E2 {1}.
    /// </summary>
    public static void LeaveJob(Game game, PlayerCharacter pc)
    {
        pc.TimedJobMgr.AddJob(game, TimedJobCategory.Penalty, RejoinJobID, RejoinDelay, 0, 0, 0, 0, 0, 0, 0);
        pc.ResetTrijob(game);
        pc.Record.NickName16 = string.Empty;
        game.BackupPlayer(pc, 0x480);
        if (pc.AllocClientMsg(LeaveAck) is { } msg)
        {
            msg.WriteByte(1);
            pc.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CGObjPC::OnQueryFailed (GObjPC.cpp:6383) for type 13: kinds 0 / 6 answer 0xB0E1 {2, 2}, kinds 1
    /// / 2 0xB0E3 {2, 2, the kind (0 / 1), the name}, kind 5 0xB0E6 {2, 2} and a log; kinds 3, 4 and 7
    /// are logged. Then "AQ Failed! Log out!! [AQType: 13]" and the player is disconnected (4).
    /// </summary>
    private static void OnJobFailed(Game game, PlayerCharacter pc, TrijobJob job)
    {
        switch (job.Kind)
        {
            case TrijobJobKind.QueryOldInfo:
            case TrijobJobKind.InsertSafeTrade:
                pc.SendError(JoinAck, 2);
                break;
            case TrijobJobKind.CanAssignNickName:
            case TrijobJobKind.AssignNickName:
                if (pc.AllocClientMsg(NickNameAck) is { } msg)
                {
                    byte byKind = job.Kind == TrijobJobKind.AssignNickName ? (byte)1 : (byte)0;
                    msg.WriteByte(2).WriteUInt16(2).WriteByte(byKind).WriteString(job.Data.Name);
                    pc.SendClientMsg(msg);
                }
                break;
            case TrijobJobKind.AddReward:
                Diagnostics.Log(LogFlags.Warning, "AQ_Trijob for Update Reward Failed!!");
                break;
            case TrijobJobKind.DeleteOldData:
                Diagnostics.Log(LogFlags.Warning, "AQ_Trijob for Deleting Old Trijob Data Failed!!");
                break;
            case TrijobJobKind.GetOldData:
                if (pc.AllocClientMsg(OldDataAck) is { } old)
                {
                    old.WriteByte(2).WriteUInt16(2);
                    pc.SendClientMsg(old);
                }
                Diagnostics.Log(LogFlags.Warning, "AQ_Trijob for Getting Old Trijob Data Failed!!");
                break;
            case TrijobJobKind.DeleteSafeTrade:
                Diagnostics.Log(LogFlags.Warning, "AQ_Trijob for Deleting Safe Trade Data Failed!!");
                break;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {TrijobJob.QueryType}]");
        game.DisconnectPlayer(pc, 4);
    }
}
