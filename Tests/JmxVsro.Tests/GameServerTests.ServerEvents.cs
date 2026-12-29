using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.ServerEvents;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// Phase 7: the server event middleman (0x34F2, 0x3CF1, the enter game data, the load of tables
// 0x35 / 0x36) and the event daemons (ED_Job, CEventDaemonMgr, CGEventDaemon, CEDA_MessageShower).
internal static partial class GameServerTests
{
    private sealed class FakeServerEventStore : IServerEventStore
    {
        public bool Fail;
        public readonly List<InstanceServerEvent> Events = [];
        public readonly List<InstanceServerEventReward> Rewards = [];
        public bool LoadEvents(List<InstanceServerEvent> list) { list.AddRange(Events); return !Fail; }
        public bool LoadRewards(List<InstanceServerEventReward> list) { list.AddRange(Rewards); return !Fail; }
    }

    private static readonly DateTime s_seNow = new(2026, 6, 1, 12, 0, 0);

    // _RefServerEvent: service, ID, B08, Dw0C, Str10, Begin, End, B4C, B4D, W4E, (skipped), B50 (the target), Dw54, B58.
    private static DBRow SeEventRow(int nID, DateTime begin, int nTarget, int nB58) =>
        DBRow.FromValues(RI(1), RI(nID), RI(1), RI(2), RS("EVENT"), RT(begin), RT(s_seNow.AddDays(10)),
                         RI(3), RI(4), RI(5), RI(99), RI(nTarget), RI(7), RI(nB58));

    // _RefServerEventReward: service, ID, event, Dw10, B14, Type, B16.
    private static DBRow SeRewardRow(int nID, int nEventID, int nDw10, int nB14, int nType, int nB16) =>
        DBRow.FromValues(RI(1), RI(nID), RI(nEventID), RI(nDw10), RI(nB14), RI(nType), RI(nB16));

    // Events 10 (begun, B58 1), 11 (begun, B58 0), 12 (not begun); exp rewards 100 (event 10, 10% / 20%,
    // 60 s, notified) and 101 (event 11, 50% / 90%, 30 s); a plain reward 102 (event 12, skill 7).
    private static ReferenceData ServerEventRefData()
    {
        ReferenceData data = new() { LocalNow = () => s_seNow };
        Check(data.BuildAllTables(RefSlots(
            (RefTableSlot.ServerEvent, RefEntry(RefTableSlot.ServerEvent,
                SeEventRow(10, s_seNow.AddDays(-1), 1, 1), SeEventRow(11, s_seNow.AddDays(-1), 1, 0), SeEventRow(12, s_seNow.AddDays(1), 2, 1))),
            (RefTableSlot.ServerEventReward, RefEntry(RefTableSlot.ServerEventReward,
                SeRewardRow(100, 10, 0, 0, RefServerEventReward.TypeExpUpForPlayers, 1),
                SeRewardRow(101, 11, 0, 0, RefServerEventReward.TypeExpUpForPlayers, 0),
                SeRewardRow(102, 12, 7, 0, RefServerEventReward.TypePlain, 1))),
            (RefTableSlot.ServerEventReward_ExpUPForPlayers, RefEntry(RefTableSlot.ServerEventReward_ExpUPForPlayers,
                DBRow.FromValues(RI(100), RI(60), RI(10), RI(20)),
                DBRow.FromValues(RI(101), RI(30), RI(50), RI(90)))))), "server event reference data");
        return data;
    }

    private static Msg SeMsg(Action<Msg> fill)
    {
        Msg msg = new(0x34F2);
        fill(msg);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    private static byte[] SePayload(Msg msg) => msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();

    public static void ServerEventMiddleman()
    {
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, ServerEventRefData());
        Game game = services.Game;
        game.LocalNow = () => s_seNow;
        List<Msg> shard = [];
        game.ShardManagerSender = msg => { shard.Add(msg); return true; };
        List<LogWriteJob> logs = [];
        services.Log.ServerEventPoster = job => { logs.Add(job); return true; };
        ServerEventMiddleman se = game.ServerEvents;

        // The load: event 10 (begun, B58 1) is kept with its progress / condition; 11 (B58 0) and 12 (not
        // begun) are not; 77 (no reference) is logged and skipped. The reward times keep 100 only.
        FakeServerEventStore store = new();
        store.Events.Add(new InstanceServerEvent { ID = 10, ProgressCount = 4, AchievementCondition = 9 });
        store.Events.Add(new InstanceServerEvent { ID = 11, ProgressCount = 1, AchievementCondition = 2 });
        store.Events.Add(new InstanceServerEvent { ID = 12, ProgressCount = 1, AchievementCondition = 2 });
        store.Events.Add(new InstanceServerEvent { ID = 77 });
        store.Rewards.Add(new InstanceServerEventReward { ServerEventID = 10, RewardID = 100, RemainRewardTime = 45 });
        store.Rewards.Add(new InstanceServerEventReward { ServerEventID = 10, RewardID = 555, RemainRewardTime = 1 });
        game.ServerEventStore = store;
        Check(se.Initialize(game, store), "initialize");
        Check(string.Join(",", se.EventData.Keys) == "10" && se.FindEventData(10) is { Value0C: 4, Value10: 9 }, "event 10 loaded");
        Check(diag.Logs.Contains("Not found RefServerEvent[77]. Check service and date value. progress next data"), "unknown event logged");
        Check(string.Join(",", se.RemainRewardTimes.Keys) == "100" && se.FindRemainRewardTime(100) is { ServerEventID: 10, RemainTime: 45 }, "reward time 100 loaded");
        store.Fail = true;
        Check(!new ServerEventMiddleman().Initialize(game, store), "a failed select fails the load");
        Check(!game.ServerEventSystemOn && game.InitializeServerEvents(), "without the main process the system is off");

        // Type 7: the bonus rebuilt from the remaining times (reward 100: 10% / 20%); twice does not stack.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(7))) == 1, "type 7");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(7))) == 1, "type 7 again");
        Check(game.Config.ServerEventExpBonus == 0.1f && game.Config.ServerEventSPBonus == 0.2f, "bonus of reward 100");

        // Type 1 of event 11, target 1, notify 3: the state, reward 101 adds 50% / 90% (capped at 1),
        // its time 30 s; not notified (B16 0), so the answer ends after the values. The log row.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(1).WriteUInt32(11).WriteByte(1).WriteByte(3).WriteUInt32(5).WriteUInt32(6))) == 1, "type 1");
        Check(se.FindEventData(11) is { Value0C: 5, Value10: 6 }, "state of event 11");
        Check(game.Config.ServerEventExpBonus == 0.6f && game.Config.ServerEventSPBonus == 1.0f, "bonus added and capped");
        Check(se.FindRemainRewardTime(101) is { ServerEventID: 11, RemainTime: 30 }, "remaining time of 101");
        Check(logs.Count == 1 && logs[0].Entry!.MakeQuery() == "{CALL _AddLogServerEvent (11,4,'ExpUPForPlayers-ApplyTime[30] ExpRatio[0.50] SExpRatio[0.90]')}"
              && logs[0].Entry!.Kind == 5, "server event log row");

        // The same again: a reward with a remaining time is not applied twice (no log).
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(1).WriteUInt32(11).WriteByte(1).WriteByte(0))) == 1, "type 1 again");
        Check(game.Config.ServerEventExpBonus == 0.6f && logs.Count == 1, "applied once");

        // Another target, another notify type: 0, asserted.
        int nAsserts = diag.Asserts.Count;
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(1).WriteUInt32(11).WriteByte(5))) == 0, "target 5");
        Check(diag.Logs.Contains("ProcessingNotifyMsg_CompletionAndReward()!! Not supported RewardTarget[5] ServerEventID[11]"), "target log");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(1).WriteUInt32(11).WriteByte(1).WriteByte(2))) == 0, "notify type 2");
        Check(diag.Asserts.Count > nAsserts, "asserted");

        // Type 1, target 2 (an offline player): the plain reward of event 12 counts as done, no log.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(1).WriteUInt32(12).WriteByte(2).WriteUInt32(900).WriteString("Hero").WriteByte(1).WriteUInt32(3))) == 1, "plain reward, offline");
        Check(se.FindEventData(12) is { Value0C: 3, Value10: uint.MaxValue } && logs.Count == 1, "event 12 state, no log");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(1).WriteUInt32(12).WriteByte(2).WriteUInt32(0).WriteString("Hero").WriteByte(0))) == 0, "JID 0 fails");
        Check(diag.Logs.Contains("Abnormal user jid( zero ). ServerEventID[12]. RewardID[102]"), "JID 0 log");

        // Type 4: the rollback of reward 101 rebuilds the bonus from 100 alone and drops 101.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(4).WriteUInt32(11).WriteUInt32(101))) == 1, "rollback");
        Check(se.FindRemainRewardTime(101) == null && game.Config.ServerEventExpBonus == 0.1f && game.Config.ServerEventSPBonus == 0.2f, "bonus rebuilt");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(4).WriteUInt32(11).WriteUInt32(101))) == 0, "a second rollback fails");
        Check(diag.Logs.Contains("Failed to DeleteRemainServerEventRewardTime[101] ServerEventID[11]"), "rollback log");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(4).WriteUInt32(99).WriteUInt32(101))) == 0
              && diag.Logs.Contains("Abnormal Reference data( ServerEvent or Reward ). ServerEventID[99]. RewardID[101]"), "unknown event");

        // Type 2: two states (notify type 3); type 3: value 10 only; type 5: value 0C becomes 0.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(2).WriteByte(3).WriteByte(0).WriteUInt32(2)
            .WriteUInt32(20).WriteUInt32(1).WriteUInt32(2).WriteUInt32(21).WriteUInt32(3).WriteUInt32(4))) == 1, "type 2");
        Check(se.FindEventData(20) is { Value0C: 1, Value10: 2 } && se.FindEventData(21) is { Value0C: 3, Value10: 4 }, "sync data");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(3).WriteUInt32(20).WriteByte(2).WriteUInt32(8))) == 1
              && se.FindEventData(20) is { Value0C: 1, Value10: 8 }, "type 3");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(3).WriteUInt32(22).WriteByte(1))) == 1
              && se.FindEventData(22) is { Value0C: uint.MaxValue, Value10: uint.MaxValue }, "type 3 without the value");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(5).WriteUInt32(21).WriteByte(1).WriteUInt32(7))) == 1
              && se.FindEventData(21) is { Value0C: 0, Value10: 7 }, "type 5");

        // Type 6: the state goes and the target is finished; its detections are not sent any more.
        se.NotifyDetecting(game, 500, 7);
        se.NotifyDetectingCount(game, 500, 7, 3);
        Check(shard.Count == 2 && shard[0].Opcode == 0x3CF1 && Convert.ToHexString(SePayload(shard[0])) == "F401000001" + "07000000"
              && Convert.ToHexString(SePayload(shard[1])) == "F401000002" + "07000000" + "03000000", "0x3CF1 types 1 and 2");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(6).WriteUInt32(21).WriteByte(0).WriteUInt32(500))) == 1, "type 6");
        Check(se.FindEventData(21) == null && se.IsTargetFinished(500) && se.SetTargetFinished(500) == 0, "deleted, finished");
        se.NotifyDetecting(game, 500, 7);
        Check(shard.Count == 2, "a finished target is not reported");

        // Type 9: the remaining times; types 8 and 0 fail.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(9).WriteUInt32(1).WriteUInt32(10).WriteUInt32(100).WriteUInt32(12))) == 1
              && se.FindRemainRewardTime(100) is { RemainTime: 12 }, "type 9");
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(8))) == 0, "type 8");

        // Clear: everything and the bonus.
        se.Clear(game.Config);
        Check(se.EventData.Count == 0 && se.RemainRewardTimes.Count == 0 && se.FinishedTargets.Count == 0
              && game.Config.ServerEventExpBonus == 0f, "clear");

        ServerEventMiddlemanLocal();
    }

    // The answers to the players and the enter game data (local map data).
    private static void ServerEventMiddlemanLocal()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, _, _) = MessengerGame(() => 1000);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        var (player, _, client) = EnterLocalPlayer(game, 910, "Eventer", 1000f);
        client.Sent.Clear();
        blocks.Sent.Clear();
        ServerEventMiddleman se = game.ServerEvents;

        // Type 3 goes to every player: {3, event, kind, value}.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(3).WriteUInt32(20).WriteByte(2).WriteUInt32(8))) == 1, "type 3");
        var multi = blocks.Sent.Where(s => s.Msg.Opcode == AgentMulticast.MsgMultiClient).Select(s => Multi(s.Msg)).Where(m => m.Opcode == 0x34F2).ToList();
        Check(multi.Count == 1 && Convert.ToHexString(multi[0].Payload) == "03" + "14000000" + "02" + "08000000", "broadcast {3, 20, 2, 8}");
        blocks.Sent.Clear();

        // Type 2 without the broadcast flag: nothing goes out.
        Check(se.OnMsg34F2(game, SeMsg(m => m.WriteByte(2).WriteByte(1).WriteByte(0).WriteUInt32(1).WriteUInt32(21).WriteUInt32(5))) == 1, "type 2");
        Check(!blocks.Sent.Any(s => s.Msg.Opcode == AgentMulticast.MsgMultiClient && Multi(s.Msg).Opcode == 0x34F2), "not broadcast");

        // The enter game data: {2, 3, count, states} (no remaining times: nothing more).
        se.SendServerEventDataForEnterGame(player);
        se.SendServerEventRemainRewardTimeForEnterGame(game, player);
        var sent = client.Sent.Where(s => s.Msg.Opcode == AgentMulticast.MsgSingleClient).Select(s => ClientMsg(s.Msg)).Where(m => m.Opcode == 0x34F2).ToList();
        Check(sent.Count == 1 && Convert.ToHexString(sent[0].Payload) ==
              "0203" + "02000000" + "14000000" + "FFFFFFFF" + "08000000" + "15000000" + "05000000" + "FFFFFFFF", "enter game states");
    }

    public static void EventDaemons()
    {
        using DiagScope diag = new();

        // ED_Job: a round trip of a job of show messages; another version skips the packet.
        EventDaemonJob job = new() { Name = "SNOW", By20 = 1, Dw24 = 0, Dw28 = 2, Dw2C = 3 };
        EventDaemonShowMsgData show = new() { By08 = 1 };
        show.Texts.AddRange(["A", "B"]);
        job.Actions.Add(show);
        Msg msg = new(0x7010);
        Check(job.Write(msg), "write");
        msg.ReadPos = Msg.HeaderSize;
        EventDaemonJob read = new();
        Check(read.Read(msg) && msg.ReadPos == msg.WritePos, "read all");
        Check(read.Name == "SNOW" && read.By20 == 1 && read.Dw28 == 2 && read.Dw2C == 3 && read.Actions.Count == 1, "job fields");
        Check(read.Actions[0] is EventDaemonShowMsgData { By08: 1 } s && string.Join(",", s.Texts) == "A,B", "show message");

        // A spawn action as the client writes it (Dw270 a DWORD) reads back.
        Msg spawnMsg = new(0x7010);
        spawnMsg.WriteUInt32(100).WriteString("MOB").WriteByte(1).WriteUInt32(0).WriteUInt32(5).WriteUInt32(4).WriteByte(1).WriteByte(0);
        new EventDaemonPos { Region = 25000, X = 1f, Y = 2f, Z = 3f }.Write(spawnMsg);
        spawnMsg.WriteByte(0).WriteByte(4).WriteUInt32(1).WriteByte(2).WriteUInt32(1954).WriteUInt32(1955)
                .WriteByte(1).WriteByte(7).WriteUInt16(100).WriteUInt32(1).WriteByte(0).WriteUInt32(0);
        spawnMsg.ReadPos = Msg.HeaderSize;
        EventDaemonJob spawnJob = new();
        Check(spawnJob.Read(spawnMsg) && spawnMsg.ReadPos == spawnMsg.WritePos, "spawn job read");
        Check(spawnJob.Actions[0] is EventDaemonSpawnData { Kind: 0, By19: 4, Mode: 1, Count: 2, PosMode: 1, By26C: 7, W26E: 100, Dw270: 1 } sp
              && sp.RefObjIDs.SequenceEqual(new uint[] { 1954, 1955 }) && sp.Pos.Region == 25000 && sp.Pos.Z == 3f, "spawn data");
        EventDaemonSpawnData spawn = (EventDaemonSpawnData)spawnJob.Actions[0];
        // Dw270 goes out as the DWORD that Read takes (GS-872): the server's own stream reads back.
        Msg rewritten = new(0x7010);
        Check(spawnJob.Write(rewritten), "spawn job write");
        rewritten.ReadPos = Msg.HeaderSize;
        EventDaemonJob reread = new();
        Check(reread.Read(rewritten) && rewritten.ReadPos == rewritten.WritePos && reread.Actions[0] is EventDaemonSpawnData { Dw270: 1, W26E: 100 },
              "Dw270 written as a DWORD");
        job.Actions.Add(spawn);

        Msg bad = new(0x7010);
        bad.WriteUInt32(99).WriteString("X");
        bad.ReadPos = Msg.HeaderSize;
        Check(!new EventDaemonJob().Read(bad) && bad.ReadPos == bad.WritePos, "another version");

        Msg many = new(0x7010);
        many.WriteUInt32(100).WriteString("M").WriteByte(0).WriteUInt32(0).WriteUInt32(1).WriteUInt32(1).WriteByte(1).WriteByte(0);
        new EventDaemonPos().Write(many);
        many.WriteByte(0).WriteByte(1).WriteUInt32(1).WriteByte(141);
        many.ReadPos = Msg.HeaderSize;
        int nAsserts = diag.Asserts.Count;
        EventDaemonJob tooMany = new();
        Check(!tooMany.Read(many) && tooMany.Actions.Count == 0 && tooMany.Name.Length == 0 && diag.Asserts.Count > nAsserts, "more than 140 references");

        // The packed times: 2026-06-01 12:00:00 .. 12:01:00, a period of 10 s: 6 ticks.
        static uint Pack(int y, int mo, int d, int h, int mi, int sec) =>
            (uint)((y - 2000) | (mo << 6) | (d << 10) | (h << 15) | (mi << 20) | (sec << 26));
        Check(EventDaemonJob.UnpackTime(Pack(2026, 6, 1, 12, 0, 30)) == new DateTime(2026, 6, 1, 12, 0, 30), "unpack");
        EventDaemon timed = new();
        Check(timed.InitTickCount(new EventDaemonJob { Dw24 = Pack(2026, 6, 1, 12, 0, 0), Dw2C = Pack(2026, 6, 1, 12, 1, 0), Dw28 = 10 }) == 6, "6 ticks");
        Check(timed.InitTickCount(new EventDaemonJob { Dw24 = Pack(2026, 6, 1, 12, 0, 0), Dw2C = Pack(2026, 6, 1, 12, 0, 5), Dw28 = 10 }) == 0, "span shorter than the period");

        // The manager: the actions must be all show messages or none.
        EventDaemonManager mgr = new();
        Check(!mgr.CheckEventJobValidity(job), "mixed actions refused");
        EventDaemonJob shows = new() { Name = "MSG", By20 = 1, Dw28 = 1, Dw2C = 3 };
        shows.Actions.Add(show);
        shows.Actions.Add(new EventDaemonShowMsgData());
        Check(mgr.CheckEventJobValidityWrap(shows, 0x00010001), "show messages only");
        EventDaemonJob spawns = new() { Name = "MOB" };
        spawns.Actions.Add(spawn);
        spawns.Actions.Add(new EventDaemonSpawnData());
        Check(mgr.CheckEventJobValidity(spawns) && mgr.CheckEventJobValidity(new EventDaemonJob()), "spawns only, empty");

        // A daemon of 3 ticks every second: the first tick at once, then one a second; past the count it dies.
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData());
        Game game = services.Game;
        EventDaemonJob running = new() { Name = "MSG", By20 = 1, Dw28 = 1, Dw2C = 3 };
        running.Actions.Add(show);
        EventDaemon daemon = new();
        Check(daemon.Initialize(running) && daemon.TickCount == 3 && daemon.Actions.Count == 1
              && daemon.Actions[0] is EventDaemonMessageShower, "daemon initialised");
        mgr.Add(daemon);
        Check(mgr.FindFirstActionByName("MSG") == daemon.Actions[0] && mgr.FindFirstActionByName("msg") == null, "find by name (case-sensitive)");
        mgr.Update(game, 300);
        Check(daemon.Tick == 1, "first tick at once");
        mgr.Update(game, 700);
        Check(daemon.Tick == 2, "a tick after 1000 ms");
        mgr.Update(game, 1000);
        Check(daemon.Tick == 3 && daemon.LifeState == 0, "third tick");
        mgr.Update(game, 1000);
        Check(mgr.Daemons.Count == 0 && daemon.Job == null && daemon.Actions.Count == 0, "past the count: dead and released");

        EventDaemon zero = new();
        Check(!zero.Initialize(new EventDaemonJob { Name = "Z", By20 = 1, Dw28 = 1, Dw2C = 0 }), "no ticks: not initialised");
        EventDaemon killed = new();
        Check(killed.Initialize(new EventDaemonJob { Name = "K", By20 = 1, Dw28 = 1, Dw2C = 5 }), "K");
        mgr.Add(killed);
        mgr.KillByName("K");
        Check(killed.LifeState == 3, "killed by name");
        mgr.Update(game, 0);
        Check(mgr.Daemons.Count == 0, "removed");

        EventDaemonJob unknown = new() { Name = "U", By20 = 1, Dw28 = 1, Dw2C = 1 };
        unknown.Actions.Add(new UnknownAction());
        EventDaemon withUnknown = new();
        Check(withUnknown.Initialize(unknown) && withUnknown.Actions.Count == 0
              && diag.Logs.Contains("CGEventDaemon::Create() - unsupported action type[5]"), "unknown action type skipped");

        EventDaemonLocal(show);
    }

    private sealed class UnknownAction : EventDaemonActionData
    {
        public override int Type => 5;
        public override bool Read(Msg msg) => true;
        public override bool Write(Msg msg) => true;
    }

    // The message shower's broadcast (local map data): the texts in turn as 0x300C {0x0C0B, text}.
    private static void EventDaemonLocal(EventDaemonShowMsgData show)
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, _, _) = MessengerGame(() => 1000);
        RecordingLink blocks = new();
        game.Map.UseAgentLink(blocks);
        EnterLocalPlayer(game, 911, "Watcher", 1000f);
        blocks.Sent.Clear();
        EventDaemonMessageShower shower = new();
        shower.Init(new EventDaemon(), show);
        shower.OnTick(game, 1, 3);
        shower.OnTick(game, 2, 3);
        shower.OnTick(game, 3, 3);
        var notices = blocks.Sent.Where(s => s.Msg.Opcode == AgentMulticast.MsgMultiClient).Select(s => Multi(s.Msg)).Where(m => m.Opcode == 0x300C).Select(m => Convert.ToHexString(m.Payload)).ToList();
        Check(notices.SequenceEqual(new[] { "0B0C" + "0100" + "41", "0B0C" + "0100" + "42", "0B0C" + "0100" + "41" }), "texts in turn: " + string.Join(";", notices));
    }
}
