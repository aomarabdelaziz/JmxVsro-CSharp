using JmxVsro.BSLib.Util;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerCommon.Util;
using JmxVsro.ServerFramework;
using JmxVsro.ShardManager;
using JmxVsro.ShardManager.Admin;
using JmxVsro.ShardManager.Characters;
using JmxVsro.ShardManager.Jobs;
using JmxVsro.ShardManager.Protocol;
using JmxVsro.ShardManager.Servers;
using JmxVsro.ShardManager.Transactions;
using JmxVsro.ShardManager.Users;
using JmxVsro.ShardManager.Util;
using JmxVsro.ShardManager.Worlds;

namespace JmxVsro.Tests;

internal static class ShardManagerTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    // The shard objects without database; the main process' state observer is restored and the
    // asserts are collected.
    private sealed class ShardScope : IDisposable
    {
        private readonly ServerBodyStateObserver? _oldObserver = ServerArch.StateObserver;
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;

        public readonly List<string> Asserts = [];
        public readonly ShardServices Services;
        public readonly ShardMainProcess Main;

        public ShardScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ServerCommonDiagnostics.MessageBoxHandler = _ => { };
            Services = new ShardServices(new ShardDb(true), new ReferenceData());
            Main = new ShardMainProcess(Services);
        }

        public void Dispose()
        {
            ServerArch.StateObserver = _oldObserver;
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
        }
    }

    private static byte[] Payload(Msg msg) => msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();

    // -------------------------------------------------------------------------------------------

    public static void LoginMessages()
    {
        // 0x2209 header and the lobby answers
        Msg ack = ShardMainProcess.BuildCharLobbyAck(0x11223344, 3, ShardResults.Ok);
        Check(ack.Opcode == ShardOpcodes.RelayToClient, "0x2209");
        Check(Payload(ack).SequenceEqual(new byte[] { 0x44, 0x33, 0x22, 0x11, 0x07, 0xB0, 3, 1 }), "B007 ok");
        ack = ShardMainProcess.BuildCharLobbyAck(5, 1, ShardResults.TooManyChars);
        Check(Payload(ack).SequenceEqual(new byte[] { 5, 0, 0, 0, 0x07, 0xB0, 1, 2, 0x05, 0x04 }), "B007 error");

        // the trailing JID of a client packet
        Msg request = new Msg(ShardOpcodes.CharLobbyReq).WriteByte(2).WriteUInt32(0xCAFE);
        request.ReadPos = Msg.HeaderSize;
        Check(request.PopTrailingUInt32() == 0xCAFE, "trailing JID");
        Check(request.ReadByte() == 2 && request.UnreadSize == 0, "the rest before it");

        // the create request
        Msg create = new Msg(ShardOpcodes.CharLobbyReq).WriteString("Hero").WriteUInt32(1907).WriteByte(34)
            .WriteUInt32(3637).WriteUInt32(3638).WriteUInt32(3639).WriteUInt32(3633);
        create.ReadPos = Msg.HeaderSize;
        CharCreateData data = CharCreateData.Read(create);
        Check(data.Name == "Hero" && data.RefObjID == 1907 && data.Scale == 34 && data.Weapon == 3633 && data.Items[0] == 3637, "create data");

        // the login info of 0x7802
        UserLoginInfo info = new() { JID = 1, CharID = 2, AgentBodyID = 3, ClientSessionID = 4, B014 = 5, GMLevel = 6, B016 = 7, Dw018 = 8 };
        info.SetPunishmentSlot(4, Enumerable.Range(1, 16).Select(i => (byte)i).ToArray());
        Msg enter = new(ShardOpcodes.EnterGameReq);
        info.Write(enter);
        byte[] bytes = Payload(enter);
        Check(bytes.Length == 4 + 4 + 2 + 4 + 3 + UserLoginInfo.PunishmentBlockSize + 4, "login info size");
        Check(bytes[14] == 5 && bytes[15] == 6 && bytes[16] == 7, "login info bytes");
        Check(bytes[17 + 17] == 1 && bytes[17 + 18] == 1 && bytes[17 + 33] == 16, "punishment slot 4");
        Check(BitConverter.ToUInt32(bytes, bytes.Length - 4) == 8, "dw018 last");
        info.ClearPunishmentSlot(4);
        Check(info.Punishments[17] == 0, "slot cleared");

        // bind the game server
        Check(!info.BindServerBody(0, _ => 1), "body 0");
        info.GameServerSession = 77;
        Check(info.BindServerBody(9, _ => 88) && info.PrevGameServerSession == 77 && info.GameServerSession == 88, "bind body");

        // the time, the kick and the authorize request
        Msg time = ShardMainProcess.BuildShardTime(new DateTime(2026, 12, 19, 13, 14, 15));
        Check(Payload(time).SequenceEqual(new byte[] { 0xEA, 0x07, 12, 0, 19, 0, 13, 0, 14, 0, 15, 0 }), "0x3C03");
        Msg kick = ClientManager.BuildKick([10u, 20u, 30u], 1, 2);
        Check(Payload(kick).SequenceEqual(new byte[] { 2, 0, 20, 0, 0, 0, 30, 0, 0, 0 }), "0x2206");
        Msg auth = Transaction.BuildAuthorizeReq(0x7302, 5, 6, 7);
        Check(auth.Opcode == 0x7C00 && Payload(auth).Length == 14 && Payload(auth)[0] == 0x02 && Payload(auth)[1] == 0x73, "0x7C00");
        Msg intro = SiegeDataUpdaterQuery.BuildIntroPermission(3, 1);
        Check(Payload(intro).SequenceEqual(new byte[] { 1, 3, 0, 0, 0, 1 }), "0x3542");

        // the statements
        Check(ShardDbQueries.BuildAddNewUser(5, "o'brien") == "{?=CALL _AddNewUser (5,'o''brien')}", "_AddNewUser quotes doubled");
        Check(ShardDbQueries.BuildAddLogChar(7, 1, "Hero", 2, 9) == "{CALL _AddLogChar (7,2,1,9,'','Hero')}", "_AddLogChar name");
        Check(ShardDbQueries.BuildAddLogChar(7, 0, null, 6, 9) == "{CALL _AddLogChar (7,6,0,9,'','')}", "_AddLogChar no name");
        Check(ShardMainProcess.MentorBuffAmount(1000, 0.2f) == 200 && ShardMainProcess.MentorBuffAmount(1000, 0.8f) == 800, "mentor buff");
    }

    public static void CharNameValidation()
    {
        using ShardScope scope = new();
        // the filter file: the allowed characters a..z, 0..9 and '_', a forbidden word, a forbidden part
        string filter = "// comment\r\n#allow_id_table\t97\t122\r\n#allow_id_table\t48\t57\r\n#allow_id_table\t95\t95\r\n"
                        + "gm\t2\t0\t0\t0\r\nbadword\t1\t0\t0\t0\r\n/* block\r\nignored\t2\t0\t0\t0\r\n*/\r\n";
        byte[] utf16 = [.. new byte[] { 0xFF, 0xFE }, .. Encoding.Unicode.GetBytes(filter)];
        StringCheck check = scope.Main.StringCheck;
        check.LoadFromUtf16(utf16);
        Check(check.IsAllowedName("Hero_01"), "allowed (upper case folded)");
        Check(!check.IsAllowedName("Hero-01"), "'-' not in the table");
        Check(!check.IsAllowedName("TheGMx"), "forbidden part");
        Check(!check.IsAllowedName("badword"), "forbidden word");
        Check(check.IsAllowedName("badwords"), "a word is matched whole");
        Check(check.IsAllowedName("ignoredx"), "a part inside a comment block is not loaded");

        Check(scope.Main.CheckCharNameFormat("A") == ShardResults.NameLength, "too short");
        Check(scope.Main.CheckCharNameFormat("abcdefghijklm") == ShardResults.NameLength, "too long");
        Check(scope.Main.CheckCharNameFormat("abcdefghijkl") == ShardResults.Ok, "12 bytes");
        Check(scope.Main.CheckCharNameFormat("ab") == ShardResults.Ok, "2 bytes");
        Check(scope.Main.CheckCharNameFormat("ab cd") == ShardResults.NameNotAllowed, "space");
        Check(scope.Main.CheckCharNameFormat("ab_char") == ShardResults.NameNotAllowed, "injection token");
        Check(ShardText.ContainsAtSign("Hero@1") && !ShardText.ContainsAtSign("Hero"), "integration mark");
        Check(ShardMainProcess.FilterLanguageOf((int)ShardLocale.Vietnam) == 5 && ShardMainProcess.FilterLanguageOf((int)ShardLocale.English) == 4
              && ShardMainProcess.FilterLanguageOf((int)ShardLocale.None) == -1, "filter languages");
    }

    public static void TimerScheduler()
    {
        ScheduledCallbacker timers = new();
        List<string> calls = [];
        timers.Add(1000, () => calls.Add("a"));
        timers.Add(300, () => calls.Add("b"));
        timers.Tick(0);
        Check(calls.Count == 0, "no elapsed time");
        timers.Tick(500);
        Check(string.Join("", calls) == "b", "b due");
        timers.Tick(500);
        Check(string.Join("", calls) == "bab", "in order, once per tick");
        timers.Tick(2500);
        Check(string.Join("", calls) == "babab", "once per tick with the remainder kept");
        Check(timers.Count == 2, "count");
    }

    public static void GameServerIndexMapping()
    {
        GameServerIndex index = new();
        index.Collect([(30, "SR_GameServer"), (12, "AgentServer"), (10, "sr_gameserver"), (20, "SR_GameServer")]);
        Check(index.Count == 3, "three game servers");
        Check(index.GetIdByIndex(1) == 10 && index.GetIdByIndex(2) == 20 && index.GetIdByIndex(3) == 30, "positions in ID order");
        Check(index.GetIdByIndex(0) == 0xFFFF && index.GetIdByIndex(4) == 0xFFFF, "no such position");
    }

    public static void PackedDateTimes()
    {
        uint dw = PackedDateTime.Pack(new DateTime(2026, 12, 19, 13, 14, 15));
        Check((dw & 0x3F) == ((2026 & 0xFF) - 16 & 0x3F), "year");
        Check(((dw >> 6) & 0xF) == 12 && ((dw >> 10) & 0x1F) == 19 && ((dw >> 15) & 0x1F) == 13 && ((dw >> 20) & 0x3F) == 14 && (dw >> 26) == 15, "fields");
        DBTimestampCheck(dw);
        uint later = PackedDateTime.Pack(new DateTime(2026, 12, 19, 13, 14, 16));
        Check(PackedDateTime.Compare(later, dw) == -1 && PackedDateTime.Compare(dw, later) == 1 && PackedDateTime.Compare(dw, dw) == 0, "compare");
        Check(PackedDateTime.Compare(PackedDateTime.Pack(new DateTime(2026, 11, 30, 23, 0, 0)), dw) == 1, "month first");
        Check(SmallDateTime.From(new DateTime(1900, 1, 2, 0, 3, 0)) == 0x00010003, "small date time");
    }

    // The packing of a layer's create time equals that of its _CharInstanceWorldData time.
    private static void DBTimestampCheck(uint dw)
    {
        uint packed = GameWorldContext.PackTime(0, JmxVsro.BSLib.DB.DBTimestamp.FromDateTime(new DateTime(2026, 12, 19, 13, 14, 15)));
        Check(packed == dw, "same packing as the world data");
    }

    public static void UsersAndTransactions()
    {
        using ShardScope scope = new();
        Check(User.GetStateTimeoutMs(UserStates.Lobby) == -1 && User.GetStateTimeoutMs(UserStates.StepPrepare) == 180000
              && User.GetStateTimeoutMs(UserStates.StepEnter) == 420000 && User.GetStateTimeoutMs(UserStates.StepSwitch) == 60000
              && User.GetStateTimeoutMs(UserStates.StepLogout) == 180000 && User.GetStateTimeoutMs(UserStates.StepRestore) == 180000
              && User.GetStateTimeoutMs(UserStates.StepRename) == -1 && User.GetStateTimeoutMs(UserStates.InGame) == -1, "state timeouts");
        Check(User.GetStateTimeoutMs(UserStates.Make(4, 0)) == 0 && scope.Asserts.Count == 1, "unknown state asserts");
        Check(User.GetMeterRateLevel(3600 * 3, 3, 5) == 0 && User.GetMeterRateLevel(3600 * 3 + 1, 3, 5) == 1
              && User.GetMeterRateLevel(3600 * 5 + 1, 3, 5) == 2, "meter rate levels");

        PendingJobList pending = new();
        Check(pending.Add(5, 0x7302) && !pending.Add(5, 0x7302) && pending.Add(6, 0x7302), "pending pairs");
        Check(pending.HasOpcode(0x7302) && !pending.HasOpcode(0x706D), "pending opcode");
        pending.Remove(5, 0x7302);
        Check(pending.Entries.Count == 1 && pending.Entries[0].JID == 6, "pending removed");
        pending.Current = 0;
        Check(!pending.Add(7, 0x7302), "no add while current");

        // a transaction: the answer bit, the participants, the timeout
        uint now = 1000;
        TransactionManager manager = new(() => now);
        CallUserJob job = new(scope.Services);
        job.Init(1, TransactionOpcodes.CallUserOne, 2, 20.0f, 0, 0);
        job.AddParticipantJID(2);
        Msg answer = new Msg(ShardOpcodes.AuthorizeAck).WriteUInt32(3).WriteUInt16(0xB51A);
        answer.ReadPos = Msg.HeaderSize;
        Check(!TransactionManager.ValidateAck(answer, job, out _), "not a participant");
        answer = new Msg(ShardOpcodes.AuthorizeAck).WriteUInt32(2).WriteUInt16(0xB51A);
        answer.ReadPos = Msg.HeaderSize;
        Check(TransactionManager.ValidateAck(answer, job, out uint dwJID) && dwJID == 2 && job.Participants.Count == 0, "answer of the participant");
        Check(job.JobID != 0 && new MessengerJob(scope.Services).JobID != job.JobID, "job IDs");
        job.Release();
        Check(!job.InUse && job.Opcode == 0, "released and reset");
        Check(manager.Jobs.Count == 0, "no job registered");
        now += 5000;
        manager.Tick();
        Check(manager.LastTick == 6000, "tick");
    }

    public static void ClimatesAndWorlds()
    {
        using ShardScope scope = new();
        // a climate that rolls rain
        int[] rolls = [10, 4, 0, 0];
        int nRoll = 0;
        ClimateManager climates = new(() => rolls[nRoll++ % rolls.Length]);
        RefClimate refClimate = new() { ID = 7, InitialWeather = Weather.Clear, InitialAmount = 150, ChangeWeather = 1, Division = 60,
                                        Duration = 60000, DurationVariance = 0, ProbRain = 50, Rainfall = 100, RainfallVariance = 10 };
        climates.AddClimate(refClimate);
        Climate climate = climates.Climates[7];
        Check(climate.ChangeCycle == 210000 && climate.Amount == 150 && climate.WeatherKind == Weather.Clear, "init");
        List<Climate> changed = [];
        Check(climates.UpdateAll(changed, false, 1000) == 0, "nothing changes before the cycle");
        changed.Clear();
        Check(climates.UpdateAll(changed, false, 300000) == 1, "rolled and stepped");
        Check(climate.TargetWeather == Weather.Rain && climate.TargetAmount == 104 && climate.WeatherKind == Weather.Clear && climate.Amount < 150,
              "rain targeted, the clear sky fades first");
        Msg weather = ShardMainProcess.BuildWeatherMessages(Enumerable.Repeat(climate, 300).ToList())[1];
        Check(Payload(weather)[0] == 45 && Payload(weather).Length == 1 + 45 * 6, "0x3809 chunks of 255");

        // a world with layers
        RefGameWorld refWorld = new() { ID = 9, Type = 1, WorldMaxCount = 2, WorldMaxUserCount = 1 };
        uint dwNow = 5000;
        GameWorldManager worlds = new(scope.Services) { Now = () => dwNow };
        GameWorld world = new(worlds, refWorld);
        world.Init(scope.Services.RefData);
        Check(world.Layers.Count == 3, "slots");
        GameWorldCreateParam param = new() { Duration = 60000, EmptyRemainTime = 1000 };
        byte byResult = 1;
        GameWorldLayer? first = world.CreateLayer(param, 1, ref byResult);
        GameWorldLayer? second = world.CreateLayer(param, 2, ref byResult);
        Check(first?.LayerID == 1 && second?.LayerID == 2 && byResult == 1, "layers 1 and 2");
        Check(world.CreateLayer(param, 3, ref byResult) == null && byResult == 7, "every slot taken");
        Check(first!.CloseTick == 65000 && first.InstanceID == 1, "close tick");
        Check(world.SetLayerCloseTime(1, 100) == 1 && first.CloseTick == 5100, "close time");
        Check(world.CheckLayerCapacity(0, null) == 1 && world.CheckLayerCapacity(1, null) == 2, "capacity without layer or user");
        worlds.RegisterInstance(9 | (2u << 16), 2);
        Check(world.CloseLayer(2) == 1 && world.LayerAt(2) == null && world.FreeLayers.Count == 1 && worlds.Instances.Count == 0, "closed");
        Check(world.CloseLayer(5) == 3 && world.CloseLayer(0) == 3, "bad layer IDs");
        Msg list = new(ShardOpcodes.GameWorldListAck);
        world.WriteLayerList(list);
        Check(Payload(list)[0] == 9 && Payload(list)[2] == 1, "one open layer listed");
    }

    public static void SuspectedUsersAndStart()
    {
        Check(string.Join(",", ShardMainProcess.ParseSuspectedUsers("10\r\n20\r\n30\r\n")) == "10,20,30", "JID list");
        Check(string.Join(",", ShardMainProcess.ParseSuspectedUsers("10\r\nx\r\n30")) == "10,10", "a bad line repeats the last value and ends");
        Check(ShardMainProcess.ParseSuspectedUsers("").Count == 0, "empty file");
        Check(ShardMainProcess.UniqueSpawnSpots.Length == 40 && ShardMainProcess.UniqueSpawnSpots[0].RegionID == 24225, "unique spots");
        Check(CharacterCreation.IsTypeIDGroup1_3_1_6(0x3000 | 0x300 | 0x20 | 0xC) && !CharacterCreation.IsTypeIDGroup1_3_1_6(0x3000 | 0x280 | 0x20 | 0xC), "ranged type");
        Check(CharacterCreation.StartSpots.Length == 6 && CharacterCreation.StartSpots[3].RegionID == 0x6B4F, "start spots");
        Check(JmxVsro.ShardManager.Maintenance.ShardMaintainer.GetRemainUntilPermanentDelete(new DateTime(2026, 1, 8), new DateTime(2026, 1, 1)) == TimeSpan.Zero
              && JmxVsro.ShardManager.Maintenance.ShardMaintainer.GetRemainUntilPermanentDelete(new DateTime(2026, 1, 2), new DateTime(2026, 1, 1)) == TimeSpan.FromDays(6),
              "permanent delete");

        using ShardScope scope = new();
        Dictionary<string, string> cfg = new()
        {
            ["LOCALE"] = "locale_vietnam",
            ["HourForMeterRateLevelFirst"] = "22",
            ["HourForMeterRateLevelSecond"] = "23",
            ["BattleArenaParty"] = "1",
            ["SERVER_EVENT_SYSTEM"] = "on",
            ["FlagEvent"] = "2",
        };
        ShardMainProcess main = new(scope.Services) { ConfigValue = cfg.GetValueOrDefault };
        main.LoadLocaleConfig();
        Check(main.ShardInfo.Locale == (int)ShardLocale.Vietnam, "locale");
        Check(scope.Services.MeterRate.FirstHour == 22 && scope.Services.MeterRate.SecondHour == 23, "meter rate");
        Check(main.ShardInfo.BattleArenaFlags == 2 && main.ShardInfo.ServerEventSystem == 1 && main.ShardInfo.FlagEvent == 1, "flags");
        Check(main.ShardInfo.OsTimeChangeState == 1, "OS time change default");
        cfg["HourForMeterRateLevelFirst"] = "23";
        main.LoadLocaleConfig();
        Check(scope.Services.MeterRate.FirstHour == 3 && main.ShardInfo.MeterRateSecondHour == 5, "meter rate defaults");
    }
}
