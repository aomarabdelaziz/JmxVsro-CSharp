using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.TradeJobs;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// Phase 6: the trade, thief and hunter jobs (TrijobMgr, AQ_Trijob, the requests 0x70E1 .. 0x70E6,
// the job state, the special trade keeper, the job suit change).
internal static partial class GameServerTests
{
    public static void Trijob()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        uint dwTick = 1000;
        var (game, services, db) = MessengerGame(() => dwTick);
        long nNow = 1_000_000;
        game.UnixNow = () => nNow;
        List<OverlapJobLocal> timed = [], npcJobs = [];
        game.TimedJobPoster = job => { timed.Add(job); return true; };
        game.NpcJobPoster = job => { npcJobs.Add(job); return true; };
        TradePlayer a = TradeEnter(game, services, 900, "Alice", 1000f, 0);
        PlayerCharacter pc = a.Pc;
        Check(pc.TimedJobMgr.Init(game, pc, new List<InstanceTimedJob>()), "timed jobs");
        static byte[] Error(ushort w) => [2, (byte)w, (byte)(w >> 8)];
        static byte[] Str(string s) => [(byte)s.Length, (byte)(s.Length >> 8), .. System.Text.Encoding.ASCII.GetBytes(s)];
        byte[] id = BitConverter.GetBytes(4242u);

        // The trade scale limits grow by the step.
        TradeScale scale = new();
        scale.Load(services.RefData);
        Check(scale.AmountMax(0) == 0 && scale.AmountMax(1) > 0 && scale.AmountMax(1) < scale.AmountMax(2)
              && scale.AmountMax(2) < scale.AmountMax(3) && scale.AmountMax(3) < scale.AmountMax(4) && scale.MonFactor != 0, "trade scale steps");

        // The requests to an NPC that is not there answer 3.
        TradeSend(game, a, TrijobCommands.Opcodes.JoinReq, [.. id, 2]);
        Check(Only(TradeClient(a), TrijobAnswers.JoinAck, "join").SequenceEqual(Error(3)), "join: 3 without the NPC");
        TradeSend(game, a, TrijobCommands.Opcodes.LeaveReq, id);
        Check(Only(TradeClient(a), TrijobAnswers.LeaveAck, "leave").SequenceEqual(Error(3)), "leave: 3 without the NPC");
        TradeSend(game, a, TrijobCommands.Opcodes.NickNameReq, [.. id, 0, .. Str("Bob")]);
        Check(Only(TradeClient(a), TrijobAnswers.NickNameAck, "nickname").SequenceEqual((byte[])[.. Error(3), 0, .. Str("Bob")]), "nickname: 3, kind, name");
        TradeSend(game, a, TrijobCommands.Opcodes.RankingReq, [.. id, 1, 0]);
        Check(Only(TradeClient(a), TrijobAnswers.RankingAck, "ranking").SequenceEqual((byte[])[.. Error(3), 1, 0]), "ranking: 3, type, kind");
        TradeSend(game, a, TrijobCommands.Opcodes.RewardReq, [.. id, 1]);
        Check(Only(TradeClient(a), TrijobAnswers.RewardAck, "reward").SequenceEqual((byte[])[.. Error(3), 1]), "reward: 3, op");
        TradeSend(game, a, TrijobCommands.Opcodes.OldDataReq, id);
        Check(Only(TradeClient(a), TrijobAnswers.OldDataAck, "old data").SequenceEqual(Error(3)), "old data: 3 without the NPC");
        Check(npcJobs.Count == 0 && timed.Count == 0, "nothing posted");

        // A thief: the statements of the database jobs.
        int nCharID = unchecked((int)pc.CharID);
        Check(pc.InitTrijob(new InstanceCharTrijob { CharID = nCharID, JobType = TrijobType.Thief, Level = 1 }, null), "trijob record");
        TrijobJob job = new(game);
        Check(job.Init(pc, TrijobJobKind.QueryOldInfo, TrijobJobData.OfType(2)) && job.Query == $"{{CALL _QueryOldTrijobInfo ({nCharID}, 2, ?, ?, ?)}}", "old info: " + job.Query);
        Check(job.Init(pc, TrijobJobKind.CanAssignNickName, TrijobJobData.OfName("Bob")) && job.Query == "{?=CALL _CanAssignThisNickName ('Bob')}", "can assign: " + job.Query);
        Check(job.Init(pc, TrijobJobKind.AssignNickName, TrijobJobData.OfName("Bob")) && job.Query == $"{{?=CALL _AssignNickName ({nCharID}, 'Bob')}}", "assign: " + job.Query);
        Check(job.Init(pc, TrijobJobKind.DeleteOldData, default) && job.Query == $"EXEC _DeleteOldTrijobData {nCharID}", "delete old: " + job.Query);
        Check(job.Init(pc, TrijobJobKind.GetOldData, default) && job.Query == $"{{CALL _GetOldTrijobData ({nCharID}, ?, ?, ?, ?, ?, ?, ?)}}", "get old: " + job.Query);
        Check(TrijobAnswers.NameError(-2) == 0x4826 && TrijobAnswers.NameError(-1) == 0x4825 && TrijobAnswers.NameError(0) == 2, "name errors");

        // The trijob experience: a gain goes to the client, a loss takes it to 0.
        pc.OffsetTrijobExp(game, 1);
        byte[] exp = Only(TradeClient(a), PlayerCharacter.MsgTrijobExp, "trijob exp");
        Check(exp.Length == 6 && exp[0] == TrijobType.Thief && (pc.Trijob!.Exp > 0 || pc.Trijob.Level == 2), "trijob exp gained: " + Convert.ToHexString(exp));
        pc.OffsetTrijobExp(game, -1_000_000_000);
        Check(pc.Trijob!.Exp == 0, "trijob exp lost");
        TradeClient(a);

        // The job state: a change; equal values change nothing.
        Check(pc.JobState == 4, "job state 4 at the start");
        pc.SetJobState(3);
        Check(pc.JobState == 3 && pc.GetJobState() == 3, "job state 3");
        pc.SetJobState(4);

        // Job mode: job 4 is refused with 1; a nickname is needed.
        Check(!pc.CanEnterJobMode(4, out ushort wError) && wError == 1, "job 4 refused with 1");
        Check(!pc.CanEnterJobMode(TrijobType.Thief, out wError) && wError == 0x189F, "no nickname: 0x189F (" + wError.ToString("X") + ")");
        Check(!pc.CanEnterJobMode(TrijobType.Trader, out wError) && wError == 0x189E, "another job: 0x189E");

        // The job suit change waits for the state 0x13 job; a clear drops the move.
        pc.UpdateStateChanges(dwTick, game);
        StorageUpdate update = new() { Operation = StorageOp.InventoryMove, SrcSlot = 13, Slot = 8, PC = pc, PC2 = pc };
        Check(pc.SendJobSuitChange(update) == StorageError.Silent && pc.State13 == 1 && pc.PendingJobEquipMove != null, "suit change waits");
        pc.ClearStateByte13();
        Check(pc.State13 == 0 && pc.PendingJobEquipMove == null, "suit change cleared");
        pc.SendJobSuitChange(update);
        pc.UpdateStateChanges(dwTick + 11000, game);
        Check(pc.State13 == 0 && pc.PendingJobEquipMove == null, "suit change applied after 10 s");
        Check(Only(TradeClient(a), PlayerCharacter.MsgStorageUpdate, "suit move").SequenceEqual(Error(2)), "no item in the source slot: 2");

        // Leaving the thief job: the rejoin penalty, the record reset, {1}.
        TrijobAnswers.LeaveJob(game, pc);
        RunJobs(timed);
        Check(pc.TimedJobMgr.HasJobWithID(TimedJobCategory.Penalty, TrijobAnswers.RejoinJobID), "rejoin penalty job");
        Check(pc.Trijob!.JobType == 0 && pc.Trijob.Level == 1 && pc.Trijob.Exp == 0, "trijob reset");
        Check(Only(TradeClient(a), TrijobAnswers.LeaveAck, "left").SequenceEqual(new byte[] { 1 }), "leave answer {1}");

        // The special trade: job ID 0 is renewed to job ID 1 (ten minutes, 0x320C {7, 600}).
        pc.RenewTradeTimedJob(game);
        Check(!pc.TimedJobMgr.HasJobOfCategory(TimedJobCategory.SpecialTrade), "no renewal without job ID 0");
        Check(pc.TimedJobMgr.AddJob(game, TimedJobCategory.SpecialTrade, 0, 0, 0, 0, 0, 0, 0, 0, 0), "job ID 0");
        RunJobs(timed);
        TimedJob? keep = pc.TimedJobMgr.FindJobWithID(TimedJobCategory.SpecialTrade, 0);
        Check(keep is SpecialTradeKeeper && keep.TimeToKeep == (int)(nNow + SpecialTradeKeeper.LongTime), "job ID 0 time");
        TradeClient(a);
        pc.RenewTradeTimedJob(game);
        RunJobs(timed);
        TimedJob? renewed = pc.TimedJobMgr.FindJobWithID(TimedJobCategory.SpecialTrade, 1);
        Check(renewed is SpecialTradeKeeper && !pc.TimedJobMgr.HasJobWithID(TimedJobCategory.SpecialTrade, 0), "renewed to job ID 1");
        Check(renewed!.TimeToKeep == (int)(nNow + SpecialTradeKeeper.ShortTime), "ten minutes");
        byte[] time = Only(TradeClient(a), SpecialTradeKeeper.MsgSpecialTradeTime, "special trade time");
        Check(time.SequenceEqual((byte[])[7, .. BitConverter.GetBytes(600)]), "0x320C {7, 600}: " + Convert.ToHexString(time));
        Check(renewed.Update(game, 10f), "running");
        nNow += 600;
        Check(!renewed.Update(game, 10f), "ended at its time");

        // The local reference data has no trade scale rows (their defaults are used).
        List<string> asserts = [.. diag.Asserts.Where(t => !t.StartsWith("GameReferenceData_GetConfigInt: no row TRADE", StringComparison.Ordinal))];
        Check(asserts.Count == 0, "no asserts: " + string.Join(" | ", asserts));
    }
}
