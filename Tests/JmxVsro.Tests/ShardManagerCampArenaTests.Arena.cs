using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;
using JmxVsro.ShardManager;
using JmxVsro.ShardManager.Arena;
using JmxVsro.ShardManager.Protocol;
using JmxVsro.ShardManager.Schedules;
using JmxVsro.ShardManager.Users;

namespace JmxVsro.Tests;

/// <summary>The battle arena and flag world port of SR_ShardManager (wave 3c).</summary>
internal static partial class ShardManagerCampArenaTests
{
    private static void ArenaCheck(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static string ArenaHex(Msg msg) =>
        Convert.ToHexString(msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize));

    private static string ArenaLe32(uint dw) => Convert.ToHexString(BitConverter.GetBytes(dw));

    // The shard objects with the instance tables, the sent messages of both managers recorded and
    // the asserts collected; rand() gives 0.
    private sealed class ArenaScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;

        public readonly List<string> Asserts = [];
        public readonly List<(uint Session, Msg Msg)> Sent = [];
        public readonly ShardServices Services;

        public ArenaScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ServerCommonDiagnostics.MessageBoxHandler = _ => { };
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            ArenaCheck(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, new ReferenceData());
            _ = new ShardMainProcess(Services);
            Arena.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
            Arena.Now = () => 0x01020304;
            Arena.Rand = () => 0;
            FlagWorld.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
            FlagWorld.Now = () => 0x01020304;
            FlagWorld.Rand = () => 0;
        }

        public BattleArenaManager Arena => Services.BattleArenas;
        public FlagWorldManager FlagWorld => Services.FlagWorlds;

        public User AddUser(uint dwJID, uint dwCharID, uint dwSession)
        {
            User user = new(Services) { State = UserStates.InGame };
            user.LoginInfo.JID = dwJID;
            user.LoginInfo.CharID = dwCharID;
            user.LoginInfo.CharName = "Char" + dwCharID;
            user.LoginInfo.GameServerSession = dwSession;
            Services.Users.AddUserForTest(user);
            return user;
        }

        public List<string> HexOf(ushort wOpcode)
        {
            List<string> list = [];
            foreach ((uint _, Msg msg) in Sent)
            {
                if (msg.Opcode == wOpcode)
                    list.Add(ArenaHex(msg));
            }
            return list;
        }

        public void Dispose()
        {
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
        }
    }

    // The schedule job of wave 3d without the executor: the notices are 0x34FE {state} (1 or 2),
    // the broadcasts and the logged texts are recorded.
    private sealed class ArenaFakeHost : IShardScheduleJobHost
    {
        public uint Begin { get; set; }
        public uint End { get; set; }
        public string Define { get; set; } = string.Empty;
        public string Param { get; set; } = string.Empty;
        public bool Running;
        public readonly List<Msg> Notices = [];
        public readonly List<string?> Logs = [];

        public bool IsDefineRunning() => Running;
        public Msg BeginNotify(bool bTick) => new Msg(0x34FE).WriteByte(bTick ? (byte)2 : (byte)1);
        public void BroadcastNotify(Msg msg) => Notices.Add(msg);
        public void LogSchedule(string? text) => Logs.Add(text);
    }

    private static Msg ArenaRequest(byte byType) => new Msg(ArenaOpcodes.BattleArenaCheck).WriteByte(byType);

    // ---------------------------------------------------------------------------------------------

    /// <summary>The message builders, the level brackets, the level sort and the arena world names.</summary>
    public static void ArenaMessages()
    {
        ArenaCheck(BattleArenaMessages.Notice(2).Opcode == 0x34D2 && FlagWorldMessages.Notice(2).Opcode == 0x34B1, "notice opcodes");
        ArenaCheck(BattleArenaMessages.RegisterAckOk(1, 7, 2, 1).Opcode == 0xB4D0 && FlagWorldMessages.RegisterAck(1, 7, 0).Opcode == 0xB4B0, "ack opcodes");
        ArenaCheck(BattleArenaMessages.Check(1, 2, 7).Opcode == 0x74D1, "check opcode");
        ArenaCheck(ArenaHex(BattleArenaMessages.RegisterAckOk(1, 7, 2, 1)) == "01" + "07000000" + "00" + "02" + "01", "0xB4D0 ok");
        ArenaCheck(ArenaHex(BattleArenaMessages.RegisterAckError(2, 7, 3)) == "02" + "07000000" + "03", "0xB4D0 error");
        ArenaCheck(ArenaHex(BattleArenaMessages.Kick(7, 5)) == "FF" + "07000000" + "05", "0x34D2 kick");
        ArenaCheck(ArenaHex(BattleArenaMessages.TeamMember(7, 0x0102, 3, 9)) == "07" + "0201" + "0300" + "09000000", "0x34D2 member added");
        ArenaCheck(ArenaHex(BattleArenaMessages.WriteParticipationBegin(BattleArenaMessages.Notice(9).WriteByte(0), 1, 0x11223344, 0x30)) ==
                   "09" + "00" + "02" + "01" + "44332211" + "3000", "participation begin");
        ArenaCheck(ArenaHex(BattleArenaMessages.ParticipationTime(7, 1200000)) == "08" + "07000000" + ArenaLe32(1200000), "0x34D2 participation time");
        ArenaCheck(ArenaHex(BattleArenaMessages.GameStarted(3, 2)) == "040302", "0x34D2 game started");
        ArenaCheck(ArenaHex(BattleArenaMessages.LayerOpened(5, 6, 1, 2)) == "06" + "0500" + "0600" + "0102", "0x34D2 layer opened");
        ArenaCheck(ArenaHex(BattleArenaMessages.MemberEntered(7, 5, 6, 1)) == "01" + "07000000" + "0500" + "0600" + "01", "0x34D2 member entered");
        ArenaCheck(ArenaHex(BattleArenaMessages.TeamReady(5, 6, 3)) == "10" + "0500" + "0600" + "03", "0x34D2 team ready");
        ArenaCheck(ArenaHex(BattleArenaMessages.Check(1, 2, 7)) == "0102" + "07000000", "0x74D1");
        ArenaCheck(ArenaHex(FlagWorldMessages.RegisterAck(2, 7, 3)) == "02" + "07000000" + "03", "0xB4B0");
        ArenaCheck(ArenaHex(FlagWorldMessages.Result(7, 20)) == "FF" + "07000000" + "14", "0x34B1 result");
        ArenaCheck(ArenaHex(FlagWorldMessages.Join(7, 5, 6, 1, 3)) == "01" + "07000000" + "0500" + "0600" + "01" + "03", "0x34B1 join");
        ArenaCheck(ArenaHex(FlagWorldMessages.TeamLayer(5, 6)) == "06" + "0500" + "0600", "0x34B1 team layer");
        ArenaCheck(ArenaHex(FlagWorldMessages.WriteParticipationBegin(new Msg(1), 0x11223344)) == "02" + "44332211", "0x34B1 begin");

        byte[] levels = [0, 19, 20, 35, 36, 50, 51, 65, 66, 80, 81, 90, 91, 140];
        byte[] brackets = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6];
        for (int i = 0; i < levels.Length; ++i)
            ArenaCheck(ArenaLevels.GetLevelBracket(levels[i]) == brackets[i], $"bracket of level {levels[i]}");

        // The higher level first; equal levels keep their order; only the low byte counts.
        List<ArenaLevelEntry> entries = [new(1, 30), new(2, 50), new(3, 30), new(4, 0x150), new(5, 60)];
        ArenaLevels.SortByLevelDescending(entries);
        // 0x150 counts as 0x50 (80).
        ArenaCheck(entries[0].ID == 4 && entries[1].ID == 5 && entries[2].ID == 2 && entries[3].ID == 1 && entries[4].ID == 3, "level sort");

        ArenaCheck(BattleArenaManager.GetArenaWorldCodeName(0, 1) == "INS_ARENA_OCCUPY_8" &&
                   BattleArenaManager.GetArenaWorldCodeName(1, 2) == "INS_ARENA_SCORE_16" &&
                   BattleArenaManager.GetArenaWorldCodeName(2, 3) == "INS_ARENA_FLAG_32" &&
                   BattleArenaManager.GetArenaWorldCodeName(3, 1) == null && BattleArenaManager.GetArenaWorldCodeName(0, 0) == null &&
                   BattleArenaManager.GetArenaWorldCodeName(0, 4) == null, "arena world names");
        ArenaCheck(BattleArenaDefines.ParticipationOf(2) == "SCHEDULE_DEF_BATTLE_ARENA_GUILD_PARTICIPATION" &&
                   BattleArenaDefines.GameOf(3) == "SCHEDULE_DEF_BATTLE_ARENA_JOB", "arena defines");
    }

    /// <summary>The 0x74D0 registrations of the battle arena.</summary>
    public static void ArenaRegistration()
    {
        using ArenaScope scope = new();
        BattleArenaManager arena = scope.Arena;
        scope.Services.Main.ShardInfo.ArenaMatchOccupy = 1;

        // Not open: error 4; a bad kind: error 1.
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(10).WriteByte(0).WriteByte(0).WriteByte(33));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "04", "register before the participation");
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(10).WriteByte(4).WriteByte(0));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "01", "register a bad kind");

        // GM: the participation of every kind begins (0x34D2 {2, kind, time, flags}).
        arena.SetMatchActive(0, 1);
        for (byte byKind = 0; byKind < 4; ++byKind)
            arena.OnMsg_74D0(ArenaRequest(3).WriteByte(1).WriteByte(byKind));
        ArenaCheck(arena.ParticipationTime == 1200000 && arena.Participation[3] == 1, "participation begun");
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "02" + "03" + "04030201" + "1000", "participation notice");

        // Random: registered, then error 2; 0x74D0 type 3 event 6 registers too.
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(10).WriteByte(0).WriteByte(0).WriteByte(33));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "00" + "00" + "00" && arena.Random[0][10] == 33, "register random");
        arena.OnMsg_74D0(ArenaRequest(3).WriteByte(6).WriteUInt32(10).WriteByte(0).WriteByte(0).WriteByte(33));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "02", "register random twice");

        // A match type switched off in Server.cfg: error 1; a match type not running: error 4.
        arena.SetMatchActive(1, 1);
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(11).WriteByte(0).WriteByte(1).WriteByte(33));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0B000000" + "01", "register a match off in Server.cfg");
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(11).WriteByte(0).WriteByte(2).WriteByte(33));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0B000000" + "04", "register a match not running");

        // Party: an unknown party is error 1.
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(12).WriteByte(1).WriteByte(0).WriteUInt32(99));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0C000000" + "01", "register an unknown party");

        // Guild: less than 40 bytes of members is error 15; 20 members keep 16.
        Msg shortGuild = ArenaRequest(1).WriteUInt32(13).WriteByte(2).WriteByte(0).WriteUInt32(500);
        for (uint i = 0; i < 9; ++i)
            shortGuild.WriteUInt32(1000 + i);
        arena.OnMsg_74D0(shortGuild);
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0D000000" + "0F" && shortGuild.UnreadSize == 0, "register a guild list too short");
        Msg guild = ArenaRequest(1).WriteUInt32(13).WriteByte(2).WriteByte(0).WriteUInt32(500);
        for (uint i = 0; i < 20; ++i)
            guild.WriteUInt32(1000 + i);
        arena.OnMsg_74D0(guild);
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0D000000" + "00" + "02" + "00" && guild.UnreadSize == 0, "register a guild");
        ArenaCheck(arena.Guild[0][13] == 500 && arena.GuildMemberList[0][500].Count == 16 && arena.GuildMemberList[0][500][15] == 1015, "guild member list");

        // Job: jobs 1 and 3 into B, the others into A.
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(14).WriteByte(3).WriteByte(0).WriteByte(40).WriteByte(3));
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(15).WriteByte(3).WriteByte(0).WriteByte(41).WriteByte(2));
        ArenaCheck(arena.JobB[0][14] == 40 && arena.JobA[0][15] == 41, "register jobs");
        arena.OnMsg_74D0(ArenaRequest(1).WriteUInt32(15).WriteByte(3).WriteByte(0).WriteByte(41).WriteByte(1));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0F000000" + "02", "register a job twice");

        // Unregister: the guild list goes; an unknown registration is error 3.
        arena.OnMsg_74D0(ArenaRequest(2).WriteUInt32(13).WriteByte(2).WriteByte(0));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "02" + "0D000000" + "00" + "02" + "00" && !arena.GuildMemberList[0].ContainsKey(500), "unregister a guild");
        arena.OnMsg_74D0(ArenaRequest(2).WriteUInt32(15).WriteByte(3).WriteByte(0));
        ArenaCheck(!arena.JobA[0].ContainsKey(15) && ArenaHex(scope.Sent[^1].Msg) == "02" + "0F000000" + "00" + "03" + "00", "unregister a job");
        arena.OnMsg_74D0(ArenaRequest(3).WriteByte(7).WriteUInt32(77).WriteByte(0).WriteByte(0));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "02" + "4D000000" + "03", "unregister unknown");

        // Type 8: the participation time; GM event 5 ends the game and drops the random registrations.
        arena.OnMsg_74D0(ArenaRequest(8).WriteUInt32(10));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "08" + "0A000000" + ArenaLe32(1200000), "participation time");
        arena.OnMsg_74D0(ArenaRequest(3).WriteByte(5).WriteByte(0));
        ArenaCheck(arena.Random[0].Count == 0 && arena.Participation[0] == 0 && ArenaHex(scope.Sent[^1].Msg) == "0500", "game ended");
        ArenaCheck(arena.GetActiveMatchFlags() == 0x30, "active match flags");
        ArenaCheck(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    /// <summary>The check of the registered players (0x74D1 / 0xB4D1) and the start without arena worlds.</summary>
    public static void ArenaCheckAndTeams()
    {
        using ArenaScope scope = new();
        BattleArenaManager arena = scope.Arena;

        // Random match 0: 101 players on session 70, two on 71, one offline, one without a character.
        for (uint i = 0; i < 101; ++i)
        {
            scope.AddUser(100 + i, 5000 + i, 70);
            arena.Random[0].Add(100 + i, 40);
        }
        scope.AddUser(300, 6000, 71);
        scope.AddUser(301, 6001, 71);
        scope.AddUser(302, 0, 71);
        arena.Random[0].Add(300, 10);
        arena.Random[0].Add(301, 50);
        arena.Random[0].Add(302, 50);
        arena.Random[0].Add(303, 50);

        arena.CheckAndGo(0);
        ArenaCheck(arena.CheckCount[0, 0] == 103 && !arena.Random[0].ContainsKey(302) && !arena.Random[0].ContainsKey(303), "check count and dropped players");
        List<(uint Session, Msg Msg)> checks = scope.Sent.FindAll(s => s.Msg.Opcode == ArenaOpcodes.BattleArenaCheck);
        // Session 70: a message of 100 JIDs as soon as the payload grows over 0x190, the last one at the end.
        ArenaCheck(checks.Count == 3 && checks[0].Session == 70 && checks[0].Msg.PayloadSize == 2 + 4 * 100 &&
                   checks[1].Session == 70 && ArenaHex(checks[1].Msg) == "0000" + ArenaLe32(200) &&
                   checks[2].Session == 71 && ArenaHex(checks[2].Msg) == "0000" + ArenaLe32(300) + ArenaLe32(301), "check messages");

        // The answers: an unknown JID is only logged, a result kicks, a level is stored.
        Msg ack = new Msg(0xB4D1).WriteByte(0).WriteByte(0);
        ack.WriteUInt32(999).WriteByte(0).WriteByte(1);
        ack.WriteUInt32(300).WriteByte(0).WriteByte(15);
        ack.WriteUInt32(301).WriteByte(9).WriteByte(50);
        int nSent = scope.Sent.Count;
        arena.OnCheckAndGoAck(ack);
        ArenaCheck(arena.CheckCount[0, 0] == 101 && arena.Random[0][300] == 15 && !arena.Random[0].ContainsKey(301), "confirm");
        ArenaCheck(scope.Sent.Count == nSent + 1 && ArenaHex(scope.Sent[^1].Msg) == "FF" + ArenaLe32(301) + "09", "kick of a result");

        // The last answers start the game: no arena world, so the players are kicked (7), the
        // level 15 player has no bracket (5); then {4, 0, 0}.
        Msg last = new Msg(0xB4D1).WriteByte(0).WriteByte(0);
        for (uint i = 0; i < 101; ++i)
            last.WriteUInt32(100 + i).WriteByte(0).WriteByte(40);
        nSent = scope.Sent.Count;
        arena.OnCheckAndGoAck(last);
        ArenaCheck(arena.CheckCount[0, 0] == 0 && arena.Closed[0] == 0, "game started");
        List<string> after = [];
        for (int i = nSent; i < scope.Sent.Count; ++i)
            after.Add(ArenaHex(scope.Sent[i].Msg));
        ArenaCheck(after.Count == 103 && after[0] == "FF" + ArenaLe32(100) + "07" && after[100] == "FF" + ArenaLe32(200) + "07" &&
                   after[101] == "FF" + ArenaLe32(300) + "05" && after[102] == "040000", "kicks of the start");
        ArenaCheck(scope.Asserts.Count == 101 && scope.Asserts[0].Contains("OpenArenaLayer"), "no arena world asserts");

        // An answer with a bad kind is ignored (the original reads past the tables).
        nSent = scope.Sent.Count;
        arena.OnCheckAndGoAck(new Msg(0xB4D1).WriteByte(4).WriteByte(0));
        ArenaCheck(scope.Sent.Count == nSent, "bad kind answer");

        // Guild: the listed members online are checked; group confirm kicks offline members (3).
        scope.Asserts.Clear();
        scope.AddUser(400, 7000, 72);
        scope.AddUser(401, 7001, 72);
        arena.Guild[1].Add(400, 900);
        arena.GuildMemberList[1].Add(900, [7000, 7001, 7002]);
        nSent = scope.Sent.Count;
        arena.CheckAndGo(2);
        ArenaCheck(arena.CheckCount[2, 1] == 2 && arena.GuildMember[1][900].Count == 2 && arena.GuildMemberList[1].Count == 0 &&
                   arena.GuildOfUser[1][401] == 900, "guild check");
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "0201" + ArenaLe32(400) + ArenaLe32(401), "guild check message");
        Msg guildAck = new Msg(0xB4D1).WriteByte(2).WriteByte(1);
        guildAck.WriteUInt32(400).WriteByte(0).WriteByte(60);
        guildAck.WriteUInt32(555).WriteByte(0).WriteByte(60);
        arena.OnCheckAndGoAck(guildAck);
        ArenaCheck(arena.GuildLevel[1][900] == 60 && arena.GuildMember[1][900][400] == 60 && arena.CheckCount[2, 1] == 1, "guild confirm");
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "FF" + ArenaLe32(555) + "03", "kick of an unknown guild member");

        // PopMember takes the last member added (the lowest level), as the original (head->_Prev).
        BattleArenaTeam arenaTeam = new();
        foreach (uint dwJID in new uint[] { 11, 12, 13 })
            arenaTeam.AddMember(arena, dwJID);
        ArenaCheck(arenaTeam.PopMember(arena) == 13 && arenaTeam.Count == 2 && arenaTeam.Members is [11, 12], "arena PopMember: the last member");
        FlagWorldTeam flagTeam = new();
        foreach (uint dwJID in new uint[] { 21, 22, 23 })
            flagTeam.AddMember(scope.FlagWorld, dwJID);
        ArenaCheck(flagTeam.PopMember(scope.FlagWorld) == 23 && flagTeam.Count == 2 && flagTeam.Members is [21, 22], "flag world PopMember: the last member");
    }

    /// <summary>The flag world registrations, the level request and its answers.</summary>
    public static void FlagWorldParticipants()
    {
        using ArenaScope scope = new();
        FlagWorldManager flag = scope.FlagWorld;

        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(1).WriteUInt32(10).WriteByte(5));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "04", "register outside the phase");

        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(3).WriteUInt32(1));
        ArenaCheck(flag.State == 1 && ArenaHex(scope.Sent[^1].Msg) == "02" + "04030201", "GM begin");
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(1).WriteUInt32(10).WriteByte(40));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "00", "register");
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(1).WriteUInt32(10).WriteByte(40));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "01" + "0A000000" + "02", "register twice");
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(2).WriteUInt32(11));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "02" + "0B000000" + "03", "unregister unknown");
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(1).WriteUInt32(11).WriteByte(15));
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(1).WriteUInt32(12).WriteByte(50));
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(1).WriteUInt32(13).WriteByte(50));
        flag.OnMsg_74B0(new Msg(0x74B0).WriteByte(9));
        ArenaCheck(ArenaHex(scope.Sent[^1].Msg) == "09", "type 9 relayed");

        // 10 and 11 on session 80, 12 on 81, 13 offline.
        scope.AddUser(10, 1010, 80);
        scope.AddUser(11, 1011, 80);
        scope.AddUser(12, 1012, 81);
        int nSent = scope.Sent.Count;
        flag.RequestParticipantLevels();
        ArenaCheck(scope.Sent.Count == nSent + 2 && scope.Sent[nSent].Session == 80 && scope.Sent[nSent + 1].Session == 81 &&
                   ArenaHex(scope.Sent[nSent].Msg) == ArenaLe32(10) + ArenaLe32(11) + ArenaLe32(12) && scope.Sent[nSent].Msg.Opcode == 0x74B7, "level request");
        ArenaCheck(flag.Pending.Count == 3 && flag.Pending[10] == 2, "pending counts");

        // Session 80 answers: 11 has left (level 0, result 20); not every server answered yet.
        nSent = scope.Sent.Count;
        flag.OnParticipantLevels(new Msg(0xB4B7).WriteUInt32(10).WriteByte(40).WriteUInt32(11).WriteByte(0).WriteUInt32(12).WriteByte(50));
        ArenaCheck(flag.Pending.Count == 2 && flag.Pending[10] == 1 && scope.Sent.Count == nSent + 1 &&
                   ArenaHex(scope.Sent[^1].Msg) == "FF" + ArenaLe32(11) + "14", "first answers");

        // Session 81 answers: everyone answered, the participants keep their registration values
        // and the game starts: 10 and 12 have no layer (7, no world reference), then {4}.
        nSent = scope.Sent.Count;
        flag.OnParticipantLevels(new Msg(0xB4B7).WriteUInt32(10).WriteByte(40).WriteUInt32(12).WriteByte(50));
        ArenaCheck(flag.Pending.Count == 0 && flag.Participants.Count == 2 && flag.Participants[10] == 40 && flag.Participants[12] == 50, "participants after the check");
        List<string> after = [];
        for (int i = nSent; i < scope.Sent.Count; ++i)
            after.Add(ArenaHex(scope.Sent[i].Msg));
        ArenaCheck(after.Count == 3 && after[0] == "FF" + ArenaLe32(10) + "07" && after[1] == "FF" + ArenaLe32(12) + "07" && after[2] == "04", "start without a layer");

        // GM end of the game: the participation ends, the participants go.
        flag.ForceState(4);
        ArenaCheck(flag.State == 0 && flag.Participants.Count == 0 && ArenaHex(scope.Sent[^1].Msg) == "05" && ArenaHex(scope.Sent[^2].Msg) == "03", "GM end");
    }

    /// <summary>The schedule job bodies of the battle arena and the flag world with a fake host.</summary>
    public static void ArenaScheduleJobs()
    {
        using ArenaScope scope = new();
        ArenaFakeHost host = new() { Begin = 1000, End = 4000 };

        // Participation: begins, "let's participate" after 10 minutes, ends.
        BattleArenaParticipationJob participation = new(scope.Services, host, 2);
        uint dwTick = 50;
        participation.TickCount = () => dwTick;
        host.Running = true;
        ArenaCheck(!participation.OnBegin() && host.Notices.Count == 0, "participation refused while running");
        host.Running = false;
        scope.Services.BattleArenas.SetMatchActive(2, 1);
        ArenaCheck(participation.OnBegin() && ArenaHex(host.Notices[^1]) == "01" + "02" + "02" + "04030201" + "4000" &&
                   host.Logs[^1] == "Scheduleing : BattleArena(2) Request is Start ......!", "participation begin");
        dwTick = 50 + 600000;
        participation.OnTick(0);
        ArenaCheck(host.Notices.Count == 1, "no notice before 10 minutes");
        dwTick = 51 + 600000;
        participation.OnTick(0);
        ArenaCheck(ArenaHex(host.Notices[^1]) == "02" + "0F02", "let's participate");
        participation.OnEnd(0);
        ArenaCheck(ArenaHex(host.Notices[^1]) == "01" + "0302" && scope.Services.BattleArenas.Participation[2] == 0 && participation.Running == 0, "participation end");

        // Game: 5 minute notice, 1 minute notice, the check at the game start, the end of the play.
        BattleArenaGameJob game = new(scope.Services, host, 0);
        game.TickCount = () => dwTick;
        ArenaCheck(game.OnBegin() && ArenaHex(host.Notices[^1]) == "01" + "0D00" && game.GameStart == 1300, "game begin");
        game.OnTick(1240);
        ArenaCheck(game.Stage == 0, "no 1 minute notice yet");
        game.OnTick(1241);
        ArenaCheck(game.Stage == 1 && ArenaHex(host.Notices[^1]) == "02" + "0E00", "1 minute notice");
        game.OnTick(1301);
        ArenaCheck(game.Stage == 2 && game.Running == 1 && scope.Services.BattleArenas.ParticipationTime == 1000 * 2700, "game start");
        int nNotices = host.Notices.Count;
        dwTick += 60001;
        game.OnTick(3980);
        ArenaCheck(host.Notices.Count == nNotices + 1 && ArenaHex(host.Notices[^1]) == "02" + "1200" && game.CheckInterval == 1000, "stop resurrect");
        game.OnTick(3990);
        ArenaCheck(ArenaHex(host.Notices[^1]) == "02" + "0900" && game.EndPlaySent, "end play");
        game.OnEnd(4000);
        ArenaCheck(ArenaHex(host.Notices[^1]) == "01" + "0500" && game.Running == 0, "game end");

        // Match type: switched on and off.
        BattleArenaMatchJob match = new(scope.Services, host, BattleArenaMatchJob.MatchFlag);
        ArenaCheck(match.OnBegin() && scope.Services.BattleArenas.MatchActive[2] == 1 && host.Logs[^1] == null, "match on");
        match.OnEnd(0);
        ArenaCheck(scope.Services.BattleArenas.MatchActive[2] == 0, "match off");

        // Flag world.
        FlagWorldParticipationJob flagParticipation = new(scope.Services, host);
        ArenaCheck(flagParticipation.OnBegin() && ArenaHex(host.Notices[^1]) == "01" + "02" + "04030201" && scope.Services.FlagWorlds.State == 1, "flag world participation begin");
        flagParticipation.OnEnd(0);
        ArenaCheck(ArenaHex(host.Notices[^1]) == "01" + "03" && scope.Services.FlagWorlds.State == 0, "flag world participation end");
        FlagWorldGameJob flagGame = new(scope.Services, host);
        ArenaCheck(flagGame.OnBegin() && ArenaHex(host.Notices[^1]) == "01" + "0D", "flag world 5 minutes");
        flagGame.OnTick(1241);
        ArenaCheck(flagGame.Stage == 1 && ArenaHex(host.Notices[^1]) == "02" + "0E", "flag world 1 minute");
        flagGame.OnTick(1301);
        ArenaCheck(flagGame.Stage == 2, "flag world start");
        flagGame.OnEnd(0);
        ArenaCheck(ArenaHex(host.Notices[^1]) == "01" + "05" && host.Logs[^1] == "Scheduleing : FlagWorld is End ......!", "flag world end");
        ArenaCheck(FlagWorldGameJob.DefineName == "SCHEDULE_DEF_FLAG_WORLD" && FlagWorldGameJob.WorkingStateWhenServiceStart == 1 &&
                   FlagWorldParticipationJob.WorkingStateWhenServiceStart == 0 && BattleArenaGameJob.WorkingStateWhenServiceStart == 1, "job flags");
    }
}
