using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerCommon.Util;
using JmxVsro.ServerFramework;
using JmxVsro.ShardManager;
using JmxVsro.ShardManager.Admin;
using JmxVsro.ShardManager.Guilds;
using JmxVsro.ShardManager.Maintenance;
using JmxVsro.ShardManager.Protocol;
using JmxVsro.ShardManager.Siege;
using JmxVsro.ShardManager.Temples;
using JmxVsro.ShardManager.Util;

namespace JmxVsro.Tests;

/// <summary>The guild, alliance, guild war, crest, siege and association reputation port of SR_ShardManager (wave 3a).</summary>
internal static class ShardManagerGuildTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static byte[] Payload(Msg msg) => msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    // The guild statements without a database: every statement is recorded; the answer of a
    // statement is (ODBC result, return value) of Answer.
    private sealed class FakeGuildSql(ShardServices services) : GuildSql(services)
    {
        public readonly List<string> Statements = [];
        public Func<string, (int Ret, long Value)> Answer = _ => (0, 1);
        public Func<string, IList<DBParam>, int> ParamAnswer = (_, _) => -1;

        public override int ExecDirectWithReturnValue(string sql, bool bReturnValue, out long value)
        {
            Statements.Add(sql);
            (int nRet, long nValue) = Answer(sql);
            value = nValue;
            return nRet;
        }

        public override int ExecDirectWithParams(string sql, IList<DBParam> parameters)
        {
            Statements.Add(sql);
            return ParamAnswer(sql, parameters);
        }
    }

    // The shard objects with the instance tables registered from their declarations, a fake SQL
    // executor and the sent guild messages recorded; the asserts are collected.
    private sealed class GuildScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;
        private readonly ServerBodyStateObserver? _oldObserver = ServerArch.StateObserver;

        public readonly List<string> Asserts = [];
        public readonly List<(uint Session, Msg Msg)> Sent = [];
        public readonly ShardServices Services;
        public readonly ShardMainProcess Main;
        public readonly FakeGuildSql Sql;

        public GuildScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ServerCommonDiagnostics.MessageBoxHandler = _ => { };
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            Check(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, new ReferenceData());
            Main = new ShardMainProcess(Services);
            Sql = new FakeGuildSql(Services);
            Services.Guilds.Sql = Sql;
            Services.Guilds.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
        }

        public GuildManager Guilds => Services.Guilds;

        public T Create<T>(ShardTableSlot slot) where T : DBRecord => Services.Db.GetTable(slot)!.CreateRecord<T>();

        // A guild with its members (CharID, name, class); class 0 is the master.
        public Guild AddGuild(int nID, string name, byte byLevel, int nSP, params (int CharID, string Name, byte Class)[] members)
        {
            InstanceGuild record = Create<InstanceGuild>(ShardTableSlot.Guild);
            record.ID = nID;
            record.Name = name;
            record.Lvl = byLevel;
            record.GatheredSP = nSP;
            record.ClearAllDirty();
            Guild guild = new(Services) { Record = record };
            foreach ((int nCharID, string charName, byte byClass) in members)
            {
                InstanceGuildMember member = Create<InstanceGuildMember>(ShardTableSlot.GuildMember);
                member.GuildID = nID;
                member.CharID = nCharID;
                member.CharName = charName;
                member.MemberClass = byClass;
                member.CharLevel = 50;
                member.SiegeAuthority = byClass == 0 ? (byte)1 : (byte)0;
                member.ClearAllDirty();
                guild.AddMember(1, member, null);
                if (byClass == 0)
                    guild.MasterRecord = member;
            }
            Guilds.Guilds.Add((uint)nID, guild);
            return guild;
        }

        public ShardAlliance AddAlliance(int nID, params int[] guildIDs)
        {
            InstanceAlliedClan record = Create<InstanceAlliedClan>(ShardTableSlot.AlliedClan);
            record.ID = nID;
            for (int i = 0; i < guildIDs.Length; ++i)
                record.SetAlly(i, guildIDs[i]);
            record.ClearAllDirty();
            foreach (int nGuildID in guildIDs)
            {
                Guilds.FindGuildT((uint)nGuildID)!.Record!.Alliance = nID;
                Guilds.FindGuildT((uint)nGuildID)!.Record!.ClearAllDirty();
            }
            return (ShardAlliance)Guilds.AddAlliance(record);
        }

        // A guild request 0x78F7 from session 77.
        public static Msg Request(byte bySubType) => new Msg(GuildOpcodes.Request) { SessionId = 77 }.WriteByte(bySubType);

        public void Dispose()
        {
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
            ServerArch.StateObserver = _oldObserver;
        }
    }

    // ---------------------------------------------------------------------------------------------

    public static void MessageBuilders()
    {
        Check(Hex(Payload(GuildMessages.AckResult(0x11223344, GuildResults.Ok))) == "4433221101", "ack ok");
        Check(Hex(Payload(GuildMessages.AckResult(1, GuildResults.GuildNotFound))) == "01000000020D4C", "ack error");
        Check(GuildMessages.AckResult(1, 1).Opcode == 0xB8F7 && GuildMessages.Notify(0).Opcode == 0x38F5, "opcodes");
        Check(Hex(Payload(GuildMessages.Left(5, 6, 3))) == "03" + "05000000" + "06000000" + "03", "leave");
        Check(Hex(Payload(GuildMessages.MemberStatus(5, 6, 2, 1))) == "06" + "05000000" + "06000000" + "02" + "01000000", "member status");
        Check(Hex(Payload(GuildMessages.LevelUp(5, 3, 100))) == "09" + "05000000" + "0C" + "03" + "64000000", "level up");
        Check(Hex(Payload(GuildMessages.Notice(5, "T", "N"))) == "0A" + "05000000" + "10" + "010054" + "01004E", "notice");
        Check(Hex(Payload(GuildMessages.UnionGuildRemoved(7, 5, 2))) == "12" + "02" + "07000000" + "05000000", "union removed");
        Check(Hex(Payload(GuildMessages.UnionDisbanded(7))) == "12" + "03" + "07000000", "union disbanded");
        Check(Payload(GuildMessages.GuildCrest(5, 3))[0] == 38 && Payload(GuildMessages.GuildCrest(5, 0))[0] == 39, "guild crest subtypes");
        Check(Payload(GuildMessages.UnionCrest(5, 3))[0] == 40 && Payload(GuildMessages.UnionCrest(5, 0))[0] == 41, "union crest subtypes");
        Check(Hex(Payload(GuildMessages.Permissions([(6, 8), (7, 0xFFFFFFFF)], 5))) ==
              "14" + "05000000" + "02" + "06000000" + "08000000" + "07000000" + "FFFFFFFF", "permissions");
        Check(Hex(Payload(GuildMessages.GuildWarCombatResult(9, 10, 5, 6, "A", 8, 7, "B"))) ==
              "1D" + "09000000" + "0A000000" + "05000000" + "06000000" + "010041" + "08000000" + "07000000" + "010042", "combat result");
        Check(Hex(Payload(GuildMessages.SiegeAuthority(5, 6, 0x20))) == "2E" + "05000000" + "06000000" + "20", "siege authority");
        Check(Hex(Payload(GuildMessages.SiegeAuthorityReset(5))) == "2F" + "05000000", "siege authority reset");
        Check(Hex(Payload(GuildMessages.GPHistoryPopped(5, 4))) == "36" + "05000000" + "04", "GP history popped");

        byte[] crest = new byte[GuildMessages.CrestSize];
        crest[0] = 0xAB;
        crest[255] = 0xCD;
        Msg upload = GuildMessages.CrestUploadRequest(1, 2, 1, 3, 4, crest);
        byte[] uploadPayload = Payload(upload);
        Check(upload.Opcode == 0x380E && uploadPayload.Length == 2 + 16 + 256 && uploadPayload[0] == 5 && uploadPayload[18] == 0xAB &&
              uploadPayload[^1] == 0xCD, "crest upload (guild)");
        Check(Payload(GuildMessages.CrestUploadRequest(1, 2, 2, 3, 4, crest))[0] == 6, "crest upload (alliance)");
        Check(Hex(Payload(GuildMessages.CrestUploadAnswer(6, 1, 2, 3, 4, 1))) ==
              "0600" + "01000000" + "02000000" + "03000000" + "04000000" + "01", "crest answer");
        Msg crestMsg = new Msg(1).WriteUInt32(0);
        crestMsg.WriteBytes(crest);
        crestMsg.ReadUInt32();
        Check(GuildMessages.ReadCrest(crestMsg)[255] == 0xCD && crestMsg.UnreadSize == 0, "read crest");
        Check(CrestUploader.BuildFileName(5, 64, 1234, 7) == "G64_1234_7.crb" &&
              CrestUploader.BuildFileName(6, 64, 99, 1) == "A64_99_1.crb", "crest file names");
    }

    public static void NamesAndSqlTexts()
    {
        Check(GuildManager.CheckGuildNameLength("A") == GuildResults.NameLength, "1 byte");
        Check(GuildManager.CheckGuildNameLength("AB") == GuildResults.Ok, "2 bytes");
        Check(GuildManager.CheckGuildNameLength("ABCDEFGHIJKL") == GuildResults.Ok, "12 bytes");
        Check(GuildManager.CheckGuildNameLength("ABCDEFGHIJKLM") == GuildResults.NameLength, "13 bytes");
        Check(GuildManager.CheckGuildNameLength("") == GuildResults.NameLength, "empty");

        Check(GuildSql.DeleteMember(5, 6) == "{?=CALL _GUILD_DELMEMBER (5, 6)}", "delmember");
        Check(GuildSql.DeleteGuild(5, 6) == "{?=CALL _GUILD_DELETEGUILD (5, 6)}", "deleteguild");
        Check(GuildSql.RefreshMemberStatus(5, 6, 77) == "{CALL _GUILD_REFRESHMEMBERSTATUS (5, 6, 1, 77)}", "refresh");
        Check(GuildSql.DelegateMaster(5, 6, 7) == "{?=CALL _Guild_Delegate_Master (5, 6, 7, 0, 10, 1, 0)}", "delegate");
        Check(GuildSql.IsMasterCandidate(6) == "{?=CALL _Guild_Is_Master_Candidators(6)}", "candidate");
        Check(GuildSql.CreateGuild("Name", 6) == "{?=CALL _Guild_Create ('Name',6)}", "create");
        Check(GuildSql.AddMember(5, 6) == "{?=CALL _Guild_AddMember (5,6,10,0)}", "add member");
        Check(GuildSql.IsExistingGuildName("Name") == "{?=CALL _Guild_IsExistingGuildName ('Name')}", "exists");
        Check(GuildSql.AllianceCreate(5, 6) == "{?=CALL _AllianceCreate (5, 6)}", "alliance create");
        Check(GuildSql.AllianceRemove(7) == "{?=CALL _AllianceRemove (7)}", "alliance remove");
        Check(GuildSql.GuildWarBeginNoEnd(0, 2, 1000, 5, 6, 50, 60) == "{?=CALL _GuildWar_Begin (0, 2, 1000,NULL, 5, 6, 50, 60)}", "war begin");
        Check(GuildSql.GuildWarBegin(0, 2, 1000, new DBTimestamp(2026, 3, 4, 5, 6, 7, 0), 5, 6, 50, 60) ==
              "{?=CALL _GuildWar_Begin (0, 2, 1000,'2026-3-4 5:6:7', 5, 6, 50, 60)}", "war begin with end");
        Check(GuildSql.GuildWarEnd(9, 5, 1000) == "{?=CALL _GuildWar_EndOfWar (9,5,1000)}", "war end");
        Check(GuildSql.GuildWarCombatResult(9, 1, 10, 6, 61, 5, 51) == "{?=CALL _GuildWar_AccountCombatResult (9,1,10,6,61,5,51)}", "combat");
        Check(GuildSql.AddGPHistory(5, 6, -100, 5) == "{CALL _AddGPHistory ( ?, ?, 5, 6, -100, 5 )}", "GP history");
        Check(GuildSql.DeleteGPHistory(5) == "{?=CALL _DeleteGPHistory (5)}", "delete GP history");
        Check(GuildSql.ResetSiegeAuthority(5) == "{?=CALL _Guild_ResetSiegeAuthority (5)}", "reset siege authority");
        Check(GuildSql.SelectGPHistory(5) ==
              "SELECT TOP 100 * FROM _GPHistory WHERE GuildID = 5 AND UsedTime >= ( GETDATE() - 30 ) ORDER BY ID DESC", "GP history select");
        Check(GuildSql.WhereGuildAndChar(5, 6) == "WHERE GuildID = 5 AND CharID = 6", "member clause");
        Check(AssociationReputationQuery.BuildQuery(1, 2, 3, 4) == "exec _UpdateAssociationReputation 1, 2, 3, 4", "reputation update");
        Check(AssociationReputationManager.BuildSelectClause("TEMPLE_ANUBIS", "Robber") ==
              "WHERE AssociationCodeName = 'Robber' and AssociationTypeName = 'TEMPLE_ANUBIS'", "reputation select");

        using GuildScope scope = new();
        scope.Sql.Answer = sql => sql.Contains("_Guild_IsExistingGuildName", StringComparison.Ordinal) ? (0, 1) : (0, 0);
        Check(scope.Guilds.IsValidGuildName("X") == GuildResults.NameLength, "short name: no statement");
        Check(scope.Sql.Statements.Count == 0, "no statement for a short name");
        Check(scope.Guilds.IsValidGuildName("Guild") == (scope.Main.IsValidCharName("Guild") ? GuildResults.NameInUse : GuildResults.NameInvalid),
              "name in use");
        scope.Sql.Answer = _ => (0, 0);
        Check(scope.Guilds.IsValidGuildName("Guild") == (scope.Main.IsValidCharName("Guild") ? GuildResults.Ok : GuildResults.NameInvalid),
              "free name");
        Check(scope.Guilds.IsValidGuildName("Gu'ild") == GuildResults.NameInvalid, "an injection is no valid name");
        scope.Sql.Answer = _ => (-1, 0);
        Check(!scope.Guilds.DBIsExistingGuildName("Guild"), "a failed statement: not existing");
        scope.Sql.Answer = _ => (0, -1000);
        Check(scope.Guilds.DBCreateGuild(6, out _, "Guild") == GuildResults.NameInUse, "create -1000");
        scope.Sql.Answer = _ => (0, 42);
        Check(scope.Guilds.DBCreateGuild(6, out uint dwNewID, "Guild") == GuildResults.Ok && dwNewID == 42, "create ok");
        scope.Sql.Answer = _ => (0, -2);
        Check(scope.Guilds.DBAddMember(5, 6) == GuildResults.AlreadyInGuild, "add member -2");
    }

    public static void WarRecordsAndCosts()
    {
        using GuildScope scope = new();
        InstanceGuildWar war = scope.Create<InstanceGuildWar>(ShardTableSlot.GuildWar);
        // 1 day, 2 hours, 3 minutes, 4 seconds.
        uint dwDuration = (1u << 15) | (2u << 10) | (3u << 20) | (4u << 26);
        Check(GuildWarRecords.DurationToSpan(dwDuration) == new TimeSpan(1, 2, 3, 4), "duration span");
        GuildWarRequest request = new() { VictoryPointIndex = 2, Duration = dwDuration, LodgedGold = 500 };
        GuildWarRecords.Update(war, 5, request, 6, new DateTime(2026, 1, 31, 23, 0, 0));
        Check(war.VictoryPointIndex == 2 && war.LodgedGold == 1000 && war.GetGuild(0) == 5 && war.GetGuild(1) == 6, "war fields");
        DBTimestamp end = war.WarEndTime;
        Check(end.Year == 2026 && end.Month == 2 && end.Day == 2 && end.Hour == 1 && end.Minute == 3 && end.Second == 4, "end time");
        Check(war.IsDirty(2) && war.IsDirty(3) && !war.IsDirty(4), "dirty groups (Data1 / Data2 unchanged)");
        Check(GuildWarRecords.PackEndTime(war) == GameWorldContext.PackTime(0, end) && GuildWarRecords.PackEndTime(war) != 0, "packed end");
        GuildWarRecords.Update(war, 5, request with { Duration = GuildWarRecords.NoEndDuration }, 6, DateTime.Now);
        Check(!GuildWarRecords.HasEndTime(war.WarEndTime) && GuildWarRecords.PackEndTime(war) == 0, "no end time");

        war.ID = 9;
        war.SetPointGain(0, 30);
        war.SetPointGain(1, 20);
        Check(GuildManager.WinnerByPoints(war) == 5, "more points win");
        war.SetPointGain(1, 30);
        Check(GuildManager.WinnerByPoints(war) == 6, "a draw goes to the second guild");
        Msg msg = new(1);
        GuildMessages.WriteGuildWar(msg, war);
        Check(Hex(Payload(msg)) == "09000000" + "00000000" + "02" + "E8030000" + "05000000" + "06000000" + "1E000000" + "1E000000", "war on the wire");

        Guild.GetMercenaryAbilityCost(0, out uint dwGP, out uint dwGold);
        Check(dwGP == 10000 && dwGold == 500000, "reset cost");
        Guild.GetMercenaryAbilityCost(16, out dwGP, out dwGold);
        Check(dwGP == 50000 && dwGold == 500000, "ability cost");
        Guild.GetMercenaryAbilityCost(3, out dwGP, out dwGold);
        Check(dwGP == 100000000 && dwGold == 100000000, "combined abilities");
        Check(Guild.LevelUpGP[1] == 5400 && Guild.LevelUpGP[4] == 378000, "level-up GP");

        Check(Guild.CheckSiegeAuthorityChange(1, 0, 0) == GuildResults.SiegeAuthCommander, "commander cannot be removed");
        Check(Guild.CheckSiegeAuthorityChange(0, 0, 0) == GuildResults.SiegeAuthHasNone, "nothing to remove");
        Check(Guild.CheckSiegeAuthorityChange(2, 0, 0) == GuildResults.Ok, "remove a deputy");
        Check(Guild.CheckSiegeAuthorityChange(2, 0x20, 0) == GuildResults.SiegeAuthHasOne, "one authority per member");
        Check(Guild.CheckSiegeAuthorityChange(0, 1, 0) == GuildResults.SiegeAuthCommander, "commander cannot be given");
        Check(Guild.CheckSiegeAuthorityChange(0, 2, 3) == GuildResults.Ok && Guild.CheckSiegeAuthorityChange(0, 2, 4) == GuildResults.SiegeAuthFull,
              "4 deputies");
        Check(Guild.CheckSiegeAuthorityChange(0, 0x20, 9) == GuildResults.Ok && Guild.CheckSiegeAuthorityChange(0, 0x20, 10) == GuildResults.SiegeAuthFull,
              "10 soldiers");
    }

    public static void MemberRequests()
    {
        using GuildScope scope = new();
        Guild guild = scope.AddGuild(5, "Alpha", 2, 1000, (50, "Master", 0), (51, "Member", 10));
        InstanceGuildMember member = guild.FindMember(51)!.Record!;

        // Donation: the guild's GP and the member's donation are saved, then subtype 8.
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.DonateSP).WriteUInt32(5).WriteUInt32(51).WriteInt32(200));
        Check(guild.Record!.GatheredSP == 1200 && member.GP_Donation == 200, "donation values");
        Check(scope.Sql.Statements.Count == 2 && scope.Sql.Statements[0].StartsWith("UPDATE _GUILD SET GatheredSP=1200", StringComparison.Ordinal) &&
              scope.Sql.Statements[1].StartsWith("UPDATE _GUILDMEMBER SET GP_Donation=200", StringComparison.Ordinal), "donation statements");
        Check(scope.Sent.Count == 1 && Payload(scope.Sent[0].Msg)[0] == GuildNotifyTypes.DonatedSP, "donation notify");

        // A failed member update restores both values (and saves the guild again).
        scope.Sql.Statements.Clear();
        scope.Sent.Clear();
        scope.Sql.Answer = sql => sql.StartsWith("UPDATE _GUILDMEMBER", StringComparison.Ordinal) ? (-1, 0) : (0, 1);
        Check(guild.DonateGP(100, 51) == GuildResults.Failed, "failed donation");
        Check(guild.Record.GatheredSP == 1200 && member.GP_Donation == 200 && scope.Sql.Statements.Count == 3, "donation restored");
        scope.Sql.Answer = _ => (0, 1);

        // Level-up: level 3 for 50400 GP; the master's GP history needs the database (logged), then the answer.
        guild.Record.GatheredSP = 60000;
        guild.Record.ClearAllDirty();
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.LevelUp).WriteUInt32(0x99).WriteUInt32(5));
        Check(guild.Record.Lvl == 3 && guild.Record.GatheredSP == 9600, "level-up values");
        Check(scope.Sent.Count == 2 && Hex(Payload(scope.Sent[0].Msg)) == "09" + "05000000" + "0C03" + "80250000", "level-up notify");
        Check(scope.Sent[1].Session == 77 && Hex(Payload(scope.Sent[1].Msg)) == "9900000001", "level-up answer");

        // Notice: too long a title.
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UpdateNotice).WriteUInt32(1).WriteUInt32(5)
            .WriteString(new string('t', 129)).WriteString("n"));
        Check(scope.Sent.Count == 1 && Hex(Payload(scope.Sent[0].Msg)) == "0100000002224C", "notice title too long");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UpdateNotice).WriteUInt32(1).WriteUInt32(5).WriteString("T").WriteString("N"));
        Check(guild.Record.MasterCommentTitle == "T" && scope.Sent.Count == 2 && Payload(scope.Sent[0].Msg)[0] == GuildNotifyTypes.Notice, "notice");

        // Permissions: an unknown member fails before anything is written.
        scope.Sent.Clear();
        scope.Sql.Statements.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UpdatePermissions).WriteUInt32(2).WriteUInt32(5).WriteByte(2)
            .WriteUInt32(51).WriteUInt32(8).WriteUInt32(999).WriteUInt32(8));
        Check(scope.Sql.Statements.Count == 0 && Hex(Payload(scope.Sent[0].Msg)) == "02000000021D4C", "permissions: unknown member");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UpdatePermissions).WriteUInt32(2).WriteUInt32(5).WriteByte(1)
            .WriteUInt32(51).WriteUInt32(8));
        Check(member.Permission == 8 && scope.Sent.Count == 2 && Payload(scope.Sent[0].Msg)[0] == GuildNotifyTypes.Permissions, "permissions");

        // The guild lock: level 3, member 51 has permission 8.
        Check(guild.SetMemberOnline(51, 1) == GuildResults.Ok && guild.LockCharID == 51, "lock taken");
        Check(guild.SetMemberOnline(50, 1) == GuildResults.LockHeldByOther && guild.SetMemberOnline(51, 1) == GuildResults.LockHeldBySelf, "lock held");
        Check(guild.SetMemberOnline(50, 2) == GuildResults.LockNotHeld && guild.SetMemberOnline(51, 2) == GuildResults.Ok, "lock released");

        // A logged-out lock holder releases the lock (subtype 36 state 2), then subtype 6.
        guild.SetMemberOnline(51, 1);
        scope.Sent.Clear();
        guild.RefreshMemberStatus(51, 2, 1, null);
        Check(guild.LockMember == null && scope.Sent.Count == 2 && Hex(Payload(scope.Sent[0].Msg)) == "24" + "05000000" + "33000000" + "02" &&
              Hex(Payload(scope.Sent[1].Msg)) == "06" + "05000000" + "33000000" + "02" + "01000000", "logout releases the lock");
        scope.Sql.Statements.Clear();
        guild.RefreshMemberStatus(51, 1, 77, null);
        Check(member.CharLevel == 77 && scope.Sql.Statements[0] == "{CALL _GUILD_REFRESHMEMBERSTATUS (5, 51, 1, 77)}", "level refresh");

        // Nickname, then a failed nickname update restores it.
        Check(guild.DBUpdateMember(51, "Nick") == GuildResults.Ok && member.Nickname == "Nick", "nickname");
        scope.Sql.Answer = _ => (-1, 0);
        Check(guild.DBUpdateMember(51, "Other") == GuildResults.Failed && member.Nickname == "Nick" && !member.IsDirty(9), "nickname restored");
        scope.Sql.Answer = _ => (0, 1);

        // Mercenary abilities: 50000 GP needed.
        guild.Record.GatheredSP = 60000;
        Check(guild.SetMercenaryAttr(4, out uint dwGold, out uint dwGP) == GuildResults.Ok && dwGold == 500000 && dwGP == 50000 &&
              guild.Record.MercenaryAttr == 4 && guild.Record.GatheredSP == 10000, "ability");
        Check(guild.SetMercenaryAttr(4, out _, out _) == GuildResults.NotEnoughGP, "not enough GP");

        // OffsetGP below 0 fails (logged).
        Check(guild.OffsetGP(-20000, true) == GuildResults.Failed && guild.OffsetGP(-5000, false) == GuildResults.Ok &&
              guild.Record.GatheredSP == 5000, "GP offset");

        // Leaving: the master cannot; reason 3 has no statement; the user's guild is cleared.
        Check(scope.Guilds.RemoveMember(5, 50, 1) == GuildResults.MasterCannotLeave, "master cannot leave");
        scope.Sql.Statements.Clear();
        scope.Sent.Clear();
        Check(scope.Guilds.RemoveMember(5, 51, 3) == GuildResults.Ok && guild.FindMember(51) == null && scope.Sql.Statements.Count == 0 &&
              Hex(Payload(scope.Sent[0].Msg)) == "03" + "05000000" + "33000000" + "03", "deleted character leaves");

        // Delegation and disbanding.
        Guild beta = scope.AddGuild(6, "Beta", 1, 0, (60, "BetaMaster", 0), (61, "BetaMember", 10));
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.DelegateMaster).WriteUInt32(3).WriteUInt32(6).WriteUInt32(61));
        Check(beta.MasterRecord!.CharID == 61 && beta.FindMember(60)!.Record!.MemberClass == 10 && beta.FindMember(61)!.Record!.Permission == -1,
              "delegated");
        Check(Hex(Payload(scope.Sent[0].Msg)) == "13" + "06000000" + "3D000000" + "3C000000", "delegate notify");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.DisbandGuild).WriteUInt32(4).WriteUInt32(6).WriteUInt32(60));
        Check(Hex(Payload(scope.Sent[0].Msg)) == "040000" + "00021E4C", "only the master disbands");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.DisbandGuild).WriteUInt32(4).WriteUInt32(6).WriteUInt32(61));
        Check(scope.Guilds.FindGuild(6) == null && Payload(scope.Sent[0].Msg)[0] == GuildNotifyTypes.Disbanded &&
              Hex(Payload(scope.Sent[1].Msg)) == "0400000001", "disbanded");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    public static void AllianceRequests()
    {
        using GuildScope scope = new();
        scope.AddGuild(5, "Alpha", 1, 0, (50, "A", 0));
        scope.AddGuild(6, "Beta", 1, 0, (60, "B", 0));
        scope.AddGuild(7, "Gamma", 1, 0, (70, "C", 0));
        scope.AddGuild(8, "Delta", 1, 0, (80, "D", 0));
        ShardAlliance alliance = scope.AddAlliance(100, 5, 6, 7);
        Check(alliance.FindEmptySlot() == 3 && alliance.CountGuilds() == 3, "alliance slots");

        // The master guild adds a guild to the free slot.
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UnionInvite).WriteUInt32(1).WriteUInt32(5).WriteUInt32(8).WriteUInt32(80));
        Check(alliance.GetSlot(3) == 8 && scope.Guilds.FindGuildT(8)!.GetAllianceID() == 100, "invited");
        Check(Hex(Payload(scope.Sent[0].Msg)) == "0D" + "64000000" + "08000000" + "03", "invite notify");
        Check(scope.Sql.Statements.Count == 2 && scope.Sql.Statements[0].StartsWith("UPDATE _ALLIEDCLANS SET", StringComparison.Ordinal) &&
              scope.Sql.Statements[1].StartsWith("UPDATE _GUILD SET Alliance=100", StringComparison.Ordinal), "invite statements");

        // Only the master guild kicks.
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UnionKick).WriteUInt32(2).WriteUInt32(6).WriteUInt32(60).WriteUInt32(7));
        Check(Hex(Payload(scope.Sent[0].Msg)) == "02000000021E4C", "kick by a member guild");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UnionKick).WriteUInt32(2).WriteUInt32(5).WriteUInt32(50).WriteUInt32(7));
        Check(alliance.GetSlot(2) == 0 && scope.Guilds.FindGuildT(7)!.GetAllianceID() == 0, "kicked");
        Check(Hex(Payload(scope.Sent[0].Msg)) == "12" + "02" + "64000000" + "07000000" && Hex(Payload(scope.Sent[1].Msg)) == "0200000001",
              "kick notify, then the answer");

        // A member guild leaves.
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UnionLeave).WriteUInt32(3).WriteUInt32(8).WriteUInt32(80));
        Check(alliance.GetSlot(3) == 0 && alliance.CountGuilds() == 2 && scope.Sent.Count == 2, "left");

        // The master guild leaves: the union is disbanded (the answer goes before the disbanding notice).
        scope.Sent.Clear();
        scope.Sql.Statements.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.UnionLeave).WriteUInt32(4).WriteUInt32(5).WriteUInt32(50));
        Check(scope.Guilds.FindAlliance(100) == null && scope.Guilds.FindGuildT(6)!.GetAllianceID() == 0 && scope.Guilds.FindGuildT(5)!.GetAllianceID() == 0,
              "disbanded");
        Check(scope.Sql.Statements.Contains("{?=CALL _AllianceRemove (100)}"), "_AllianceRemove");
        Check(scope.Sent.Count == 3 && Payload(scope.Sent[0].Msg)[1] == 1 && Hex(Payload(scope.Sent[1].Msg)) == "0400000001" &&
              Hex(Payload(scope.Sent[2].Msg)) == "12" + "03" + "64000000", "leave, answer, disbanded");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    public static void WarRequests()
    {
        using GuildScope scope = new();
        Guild alpha = scope.AddGuild(5, "Alpha", 1, 0, (50, "A", 0), (51, "A2", 10));
        Guild beta = scope.AddGuild(6, "Beta", 1, 0, (60, "B", 0));
        scope.Sql.Answer = sql => sql.Contains("_GuildWar_Begin", StringComparison.Ordinal) ? (0, 900) : (0, 1);

        // Victory point index 1 (5000 points), no end time, 500 gold each.
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.GuildWarBegin).WriteUInt32(1).WriteUInt32(5).WriteUInt32(6)
            .WriteByte(0).WriteUInt32(GuildWarRecords.NoEndDuration).WriteByte(1).WriteUInt32(500));
        InstanceGuildWar? war = scope.Guilds.FindGuildWar(900);
        Check(war != null && war.LodgedGold == 1000 && alpha.IsHostileGuild(6) && beta.IsHostileGuild(5), "war begun");
        Check(scope.Sql.Statements[0] == "{?=CALL _GuildWar_Begin (0, 1, 1000,NULL, 5, 6, 50, 60)}", "war statement");
        Check(Payload(scope.Sent[0].Msg)[0] == GuildNotifyTypes.GuildWarBegun && Hex(Payload(scope.Sent[1].Msg)) == "0100000001", "war notify, answer");
        Check(scope.Guilds.DBBeginGuildWar(5, 6, new GuildWarRequest(), out _) == GuildResults.AlreadyAtWar, "already at war");

        // Kills until the victory points end the war.
        scope.Sent.Clear();
        scope.Sql.Statements.Clear();
        scope.Guilds.OnGuildNotify(new Msg(GuildOpcodes.GsNotify).WriteByte(GuildGsNotifyTypes.GuildWarCombatResult).WriteUInt32(900)
            .WriteUInt32(5).WriteUInt32(51).WriteString("A2").WriteUInt32(6).WriteUInt32(60).WriteString("B").WriteInt32(3000));
        Check(war!.GetPointGain(0) == 3000 && alpha.FindMember(51)!.Record!.GuildWarKill == 1 && beta.FindMember(60)!.Record!.GuildWarKilled == 1,
              "kill counted");
        Check(scope.Sql.Statements[0] == "{?=CALL _GuildWar_AccountCombatResult (900,0,3000,5,51,6,60)}" && scope.Sent.Count == 1, "kill statement");
        scope.Guilds.OnGuildNotify(new Msg(GuildOpcodes.GsNotify).WriteByte(GuildGsNotifyTypes.GuildWarCombatResult).WriteUInt32(900)
            .WriteUInt32(5).WriteUInt32(51).WriteString("A2").WriteUInt32(6).WriteUInt32(60).WriteString("B").WriteInt32(2000));
        Check(scope.Guilds.FindGuildWar(900) == null && !alpha.IsHostileGuild(6) && alpha.Record!.Booty == 1000, "war won");
        Check(scope.Sql.Statements.Contains("{?=CALL _GuildWar_EndOfWar (900,5,1000)}"), "end statement");
        Check(scope.Sent.Count == 3 && Hex(Payload(scope.Sent[2].Msg)) == "1C" + "84030000" + "05000000", "war ended notify");

        // The booty paid out: the answer before subtype 30 with the old booty.
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.GuildWarRecordUpdate).WriteUInt32(7).WriteUInt32(5).WriteInt32(999));
        Check(Hex(Payload(scope.Sent[0].Msg)) == "070000000202" + "00" && alpha.Record!.Booty == 1000, "booty changed meanwhile");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.GuildWarRecordUpdate).WriteUInt32(7).WriteUInt32(5).WriteInt32(1000));
        Check(alpha.Record!.Booty == 0 && Hex(Payload(scope.Sent[0].Msg)) == "0700000001" &&
              Hex(Payload(scope.Sent[1].Msg)) == "1E" + "05000000" + "E8030000", "booty cleared");

        // A hostile request that timed out: the requester's guild wins.
        scope.Sql.Answer = sql => sql.Contains("_GuildWar_Begin", StringComparison.Ordinal) ? (0, 901) : (0, 1);
        Check(scope.Guilds.DBBeginGuildWar(6, 5, new GuildWarRequest { Duration = GuildWarRecords.NoEndDuration }, out _) == GuildResults.Ok, "second war");
        scope.Sent.Clear();
        scope.Guilds.OnUnjoinHostileGuild(901, 6);
        Check(scope.Guilds.FindGuildWar(901) == null && Hex(Payload(scope.Sent[0].Msg)) == "1C" + "85030000" + "06000000", "unjoined");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    public static void CrestsAndSiegeAuthority()
    {
        using GuildScope scope = new();
        Guild alpha = scope.AddGuild(5, "Alpha", 3, 0, (50, "A", 0), (51, "A2", 10), (52, "A3", 10));
        alpha.Record!.CurCrestRev = 4;
        alpha.Record.LastCrestRev = 4;
        alpha.Record.ClearAllDirty();

        // The crest is removed: the answer before subtype 39.
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.GuildCrestRemove).WriteUInt32(1).WriteUInt32(5));
        Check(alpha.Record.CurCrestRev == 0 && alpha.Record.LastCrestRev == 4, "crest removed");
        Check(Hex(Payload(scope.Sent[0].Msg)) == "0100000001" && Hex(Payload(scope.Sent[1].Msg)) == "27" + "05000000" + "00000000", "removed notify");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.GuildCrestRemove).WriteUInt32(1).WriteUInt32(5));
        Check(Hex(Payload(scope.Sent[0].Msg)) == "01000000024F4C", "no crest to remove");

        // The uploader's answer: the new revision.
        scope.Sent.Clear();
        scope.Guilds.OnCrestRevUpdate(1, 2, 88, 5, 5);
        Check(alpha.Record.CurCrestRev == 5 && alpha.Record.LastCrestRev == 5 && scope.Sent[0].Session == 88 &&
              Hex(Payload(scope.Sent[1].Msg)) == "26" + "05000000" + "05000000", "crest revision");
        scope.Sent.Clear();
        scope.Guilds.OnCrestRevUpdate(2, 2, 88, 999, 5);
        scope.Guilds.SendCrestError(3, 88);
        Check(Hex(Payload(scope.Sent[0].Msg)) == "0200000002504C" && Hex(Payload(scope.Sent[1].Msg)) == "0300000002504C", "crest errors");

        // Siege authorities: a deputy, then the reset of a fortress owner change (385F type 8 kind 2).
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.SetSiegeAuthority).WriteUInt32(4).WriteUInt32(5).WriteUInt32(51).WriteByte(0x20));
        Check(alpha.GetMemberSiegeAuthority(51) == 0x20 && Hex(Payload(scope.Sent[0].Msg)) == "0400000001" &&
              Hex(Payload(scope.Sent[1].Msg)) == "2E" + "05000000" + "33000000" + "20", "authority set");
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.SetSiegeAuthority).WriteUInt32(4).WriteUInt32(5).WriteUInt32(50).WriteByte(0));
        Check(Hex(Payload(scope.Sent[0].Msg)) == "0400000002584C", "the commander stays");

        List<Msg> relays = [];
        scope.Services.SiegeFortresses.RelaySink = relays.Add;
        scope.Sent.Clear();
        scope.Sql.Statements.Clear();
        scope.Services.SiegeFortresses.OnMsg_385F(new Msg(ShardOpcodes.SiegeNotify).WriteByte(8).WriteUInt32(3).WriteByte(2).WriteUInt32(9)
            .WriteUInt32(5));
        Check(alpha.GetMemberSiegeAuthority(51) == 0 && !alpha.FindMember(51)!.Record!.IsDirty(10), "authorities reset (not marked)");
        Check(scope.Sql.Statements[0] == "{?=CALL _Guild_ResetSiegeAuthority (5)}" && Hex(Payload(scope.Sent[0].Msg)) == "2F" + "05000000",
              "reset notify");
        Check(relays.Count == 1 && relays[0].Opcode == 0x385F && Hex(Payload(relays[0])) == "08" + "03000000" + "09000000", "owner change relay");
        scope.Services.SiegeFortresses.OnMsg_385F(new Msg(ShardOpcodes.SiegeNotify).WriteByte(7).WriteUInt32(1).WriteUInt16(2));
        scope.Services.SiegeFortresses.OnMsg_385F(new Msg(ShardOpcodes.SiegeNotify).WriteByte(12).WriteUInt32(1).WriteUInt32(2).WriteByte(3));
        Msg passThrough = new Msg(ShardOpcodes.SiegeNotify).WriteByte(25).WriteUInt32(0xAABBCCDD).WriteByte(9);
        scope.Services.SiegeFortresses.OnMsg_385F(passThrough);
        Check(relays.Count == 4 && Hex(Payload(relays[1])) == "07" + "01000000" + "0200" &&
              Hex(Payload(relays[2])) == "0C" + "01000000" + "02000000" + "03" && Hex(Payload(relays[3])) == "19" + "DDCCBBAA" + "09" &&
              passThrough.UnreadSize == 0, "relays");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));

        // The local crest copy.
        string folder = Path.Combine(Path.GetTempPath(), "JmxVsro.Tests.Crest." + Environment.ProcessId);
        try
        {
            byte[] crest = new byte[GuildMessages.CrestSize];
            crest[7] = 7;
            Check(CrestUploader.SaveLocalCopy("G1_2_3.crb", crest, folder), "crest saved");
            byte[] stored = File.ReadAllBytes(Path.Combine(folder, "G1_2_3.crb"));
            Check(stored.Length == 256 && stored[7] == 7, "crest file");
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    public static void AssociationReputation()
    {
        using GuildScope scope = new();
        AssociationReputationManager reputation = scope.Services.Reputation;
        List<AssociationReputationQuery> posted = [];
        reputation.PostJob = job =>
        {
            posted.Add(job);
            return true;
        };
        Check(AssociationReputationManager.TempleIndexFromCode("TEMPLE_ANUBIS") == 0 &&
              AssociationReputationManager.TempleIndexFromCode("TEMPLE_HAROERIS") == 1 &&
              AssociationReputationManager.TempleIndexFromCode("temple_anubis") == -1, "temple codes");
        reputation.AddHunterPoint("TEMPLE_ANUBIS", 10);
        reputation.AddRobberPoint("TEMPLE_ANUBIS", 4);
        reputation.AddRobberPoint("TEMPLE_HAROERIS", 7);
        reputation.AddHunterPoint("OTHER", 99);
        Check(reputation.GetHunterPoint("TEMPLE_ANUBIS") == 10 && reputation.GetRobberPoint("TEMPLE_ANUBIS") == 4 &&
              reputation.GetRobberPoint("TEMPLE_HAROERIS") == 7 && reputation.GetHunterPoint("OTHER") == 0, "points");

        // Not loaded yet: no flush.
        reputation.FlushIfChanged();
        Check(posted.Count == 0, "no flush before the load");
        reputation.Loaded = true;
        reputation.FlushIfChanged();
        Check(posted.Count == 1 && posted[0].Query == "exec _UpdateAssociationReputation 10, 4, 0, 7" && !reputation.IsChanged(), "flushed");
        reputation.FlushIfChanged();
        Check(posted.Count == 1, "no change, no flush");

        Check(reputation.DecideTempleWinner(0) && reputation.GetAnubisWinner() == AssociationWinners.TraderHunter, "Anubis: hunters");
        Check(reputation.Anubis.Hunter == 0 && reputation.Anubis.Robber == 0 && posted.Count == 2 &&
              posted[1].Query == "exec _UpdateAssociationReputation 0, 0, 0, 7", "Anubis points reset and saved");
        Check(reputation.DecideTempleWinner(1) && reputation.GetHaroerisWinner() == AssociationWinners.Robber, "Haroeris: robbers");
        Check(AssociationReputationManager.Winner(new AssociationReputationManager.TemplePoints { Hunter = 3, Robber = 3 }) == AssociationWinners.Draw,
              "draw");
        // A Haroeris draw (0 : 0 after the reset) is 0, as in the original (the game servers take 3 for Haroeris only on teenage shards).
        Check(reputation.DecideTempleWinner(1) && reputation.GetHaroerisWinner() == AssociationWinners.None, "Haroeris draw: 0");
        reputation.AddHunterPoint("TEMPLE_ANUBIS", 2);
        reputation.AddRobberPoint("TEMPLE_ANUBIS", 2);
        Check(reputation.DecideTempleWinner(0) && reputation.GetAnubisWinner() == AssociationWinners.Draw, "Anubis draw: 3");
        int nPosted = posted.Count;
        Check(reputation.DecideTempleWinner(5) && posted.Count == nPosted, "another temple does nothing");

        scope.Main.ShardInfo.Teenage = 1;
        reputation.AddHunterPoint("TEMPLE_ANUBIS", 5);
        Check(reputation.DecideTempleWinner(0) && reputation.GetAnubisWinner() == AssociationWinners.Draw && reputation.Anubis.Hunter == 5,
              "teenage: a draw, the points kept");

        reputation.Anubis.Hunter = -1;
        reputation.FlushIfChanged();
        Check(posted.Count == nPosted, "negative points are not saved");
    }

    // The bytes of a massive response.
    private static MassiveMsg ReadResponse(MassiveMsg response)
    {
        response.BeginRead();
        return response;
    }

    private static string ReadText(MassiveMsg msg)
    {
        int nLen = msg.ReadUInt16();
        return Ansi.Encoding.GetString(msg.ReadBytes(nLen));
    }

    public static void SiegeAdminJobs()
    {
        using GuildScope scope = new();
        static Msg Request(uint dwRequestID, string op) => new Msg(1) { SessionId = 5 }.WriteUInt32(dwRequestID).WriteString(op);

        // AQ_Base: no session / relay.
        SiegeDataSelectorQuery data = AdminQueryJob.Create<SiegeDataSelectorQuery>(scope.Services);
        Check(!data.ReadRequest(new Msg(1), 9) && data.Result == AdminQueryResults.NoSession, "no session");
        Check(!data.ReadRequest(Request(1, "op"), 0) && data.Result == AdminQueryResults.NoRelay, "no relay");
        MassiveMsg? response = null;
        data.ResponseSink = r => response = r;
        data.OnInitFailed(0x8010);
        MassiveMsg failed = ReadResponse(response!);
        Check(failed.Opcode == 0x8010 && ReadText(failed) == "Failed to Init" && failed.ReadByte() == 2 && failed.ReadByte() == AdminQueryResults.NoRelay,
              "failed to init");

        data = AdminQueryJob.Create<SiegeDataSelectorQuery>(scope.Services);
        Check(data.ReadRequest(Request(7, "GM").WriteByte(1).WriteUInt32(3), 9) && data.RequestID == 7 && data.Operator == "GM" &&
              data.FortressID == 3 && data.Desc == "Siege Data (Fortress)" && data.SessionID == 5 && data.RelayID == 9, "data request");
        data = AdminQueryJob.Create<SiegeDataSelectorQuery>(scope.Services);
        Check(!data.ReadRequest(Request(7, "GM").WriteByte(1), 9) && data.Result == AdminQueryResults.Injection, "short data request");
        data = AdminQueryJob.Create<SiegeDataSelectorQuery>(scope.Services);
        Check(data.ReadRequest(Request(7, "GM").WriteByte(2), 9) && data.Desc == "Siege Data (INVALID!!!)", "other target");
        data.ResponseSink = r => response = r;
        Check(!data.Execute() && data.Result == AdminQueryResults.UnknownTarget, "unknown target");
        data.OnFail();
        MassiveMsg unknown = ReadResponse(response!);
        Check(ReadText(unknown) == "Siege Data (INVALID!!!)" && unknown.ReadByte() == 2 && unknown.ReadByte() == 11, "unknown target answer");

        SiegeLogSelectorQuery log = AdminQueryJob.Create<SiegeLogSelectorQuery>(scope.Services);
        Check(log.ReadRequest(Request(8, "GM").WriteUInt32(3).WriteByte(4).WriteString("2026-01-01").WriteString("2026-02-01"), 9) &&
              log.Desc == " [SiegeFortress] (Request)" && log.From == "2026-01-01", "log request");
        Check(SiegeLogSelectorQuery.BuildDescription(250) == " [SiegeFortress] (All)" && SiegeLogSelectorQuery.BuildDescription(8) == " [SiegeFortress] (INVALID!!!)",
              "log descriptions");
        Check(SiegeLogSelectorQuery.BuildEventFilter(12) == "AND EVENTID IN(26,27) ORDER BY EVENTTIME" &&
              SiegeLogSelectorQuery.BuildEventFilter(250) == " ORDER BY EVENTTIME", "log filters");
        Check(SiegeLogSelectorQuery.BuildQuery(3, "a'b", "c", 1) ==
              "SELECT TOP 50 FortressID, EventTime, EventID, CharID, Data1, Data2, strDesc FROM _LOGEVENTSIEGEFORTRESS WITH (NOLOCK) " +
              "\t\t\t\t\t\t\t\t  WHERE FortressID = 3 AND EventTime >= 'a''b' AND EventTime <= 'c' AND EventID = 3 ORDER BY EVENTTIME", "log query");

        SiegeDataUpdaterQuery updater = AdminQueryJob.Create<SiegeDataUpdaterQuery>(scope.Services);
        Check(!updater.ReadRequest(Request(9, "GM").WriteByte(0).WriteUInt32(3).WriteString("Hi'"), 9), "introduction injection");
        updater = AdminQueryJob.Create<SiegeDataUpdaterQuery>(scope.Services);
        Check(updater.ReadRequest(Request(9, "GM").WriteByte(0).WriteUInt32(3).WriteString("Hello"), 9) &&
              updater.Fortress.FortressID == 3 && updater.Fortress.Introduction == "Hello" && updater.Fortress.IsDirty(7) &&
              updater.Desc == "Siege Data (Introduction)", "introduction request");
        updater = AdminQueryJob.Create<SiegeDataUpdaterQuery>(scope.Services);
        Check(updater.ReadRequest(Request(9, "GM").WriteByte(1).WriteUInt32(3).WriteByte(1), 9) && updater.Fortress.IsDirty(10) &&
              updater.Desc == "Siege Data (Introduction Modification Permission)", "permission request");

        // The fortress data on the wire.
        scope.AddGuild(5, "Owner", 1, 0, (50, "A", 0));
        scope.AddGuild(6, "Asker", 1, 0, (60, "B", 0));
        SiegeDataSelectorQuery.FortressData fortress = new();
        InstanceSiegeFortress f = scope.Create<InstanceSiegeFortress>(ShardTableSlot.SiegeFortress);
        f.FortressID = 3;
        f.GuildID = 5;
        f.TaxRatio = 20;
        f.Tax = 0x100000002;
        f.Introduction = "Intro";
        f.IntroductionModificationPermission = 1;
        f.NPCHired = 1;
        fortress.Fortresses.Add(f);
        InstanceGuildMember m1 = scope.Create<InstanceGuildMember>(ShardTableSlot.GuildMember);
        m1.CharName = "A";
        m1.SiegeAuthority = 1;
        InstanceGuildMember m2 = scope.Create<InstanceGuildMember>(ShardTableSlot.GuildMember);
        m2.CharName = "Z";
        fortress.Members.Add(m1);
        fortress.Members.Add(m2);
        InstanceSiegeFortressRequest r1 = scope.Create<InstanceSiegeFortressRequest>(ShardTableSlot.SiegeFortressRequest);
        r1.GuildID = 6;
        r1.RequestType = 2;
        InstanceSiegeFortressRequest r2 = scope.Create<InstanceSiegeFortressRequest>(ShardTableSlot.SiegeFortressRequest);
        r2.GuildID = 77;
        fortress.Requests.Add(r1);
        fortress.Requests.Add(r2);
        MassiveMsg written = new(MassiveMode.Write);
        SiegeDataSelectorQuery.WriteFortressData(fortress, scope.Guilds, written);
        written.BeginRead();
        Check(ReadText(written) == "Owner" && written.ReadUInt16() == 20 && written.ReadUInt32() == 2 && written.ReadUInt32() == 1 &&
              ReadText(written) == "Intro" && written.ReadByte() == 1, "fortress");
        Check(written.ReadUInt32() == 1 && ReadText(written) == "A" && written.ReadByte() == 1, "members with an authority");
        Check(written.ReadUInt32() == 0 && written.ReadByte() == 1, "no structures, NPC hired");
        Check(written.ReadUInt32() == 1 && written.ReadByte() == 2 && ReadText(written) == "Asker" && written.UnreadSize == 0, "requests of known guilds");

        InstanceLogSiegeFortress row = new() { FortressID = 3, EventTime = new DBTimestamp(2026, 1, 2, 3, 4, 5, 6000000), EventID = 9, CharID = 1, strDesc = "x" };
        MassiveMsg rows = new(MassiveMode.Write);
        SiegeLogSelectorQuery.WriteLogRows(rows, [row]);
        rows.BeginRead();
        Check(rows.ReadUInt32() == 3 && rows.ReadUInt16() == 2026 && rows.ReadUInt16() == 1 && rows.ReadBytes(8).Length == 8 &&
              rows.ReadUInt32() == 6000000 && rows.ReadByte() == 9 && rows.ReadUInt32() == 1 && rows.ReadUInt32() == 0 && rows.ReadUInt32() == 0 &&
              ReadText(rows) == "x" && ReadText(rows) == "2026-1-2 3:4:5.6" && rows.UnreadSize == 0, "log rows");
        Check(AdminQueryText.EscapeSqlQuotes("it's") == "it''s", "quotes doubled");
    }

    public static void GPHistoryAndLoads()
    {
        using GuildScope scope = new();
        Guild guild = scope.AddGuild(5, "Alpha", 1, 0, (50, "A", 0));
        for (int i = 0; i < 3; ++i)
        {
            InstanceGPHistory history = scope.Create<InstanceGPHistory>(ShardTableSlot.GPHistory);
            history.ID = 10 - i;
            guild.AddGPHistory(history, 0);
        }
        guild.PopGPHistory(2);
        Check(guild.GPHistory.Count == 1 && guild.GPHistory.First!.Value.ID == 10, "oldest popped");
        guild.PopGPHistory(2);
        Check(scope.Asserts.Count == 1 && guild.GPHistory.Count == 1, "too many asserts");

        scope.Sql.Answer = _ => (0, 1);
        Check(scope.Guilds.DBDeleteGPHistory(guild) == 1 && guild.GPHistory.Count == 0, "deleted rows popped");
        scope.Sql.Answer = _ => (0, 300);
        Check(scope.Guilds.DBDeleteGPHistory(guild) == 0 && scope.Asserts.Count == 2, "result above 255 asserts");

        // A failing _AddGPHistory is logged and gives 0x4C08.
        scope.Sql.ParamAnswer = (_, _) => -1;
        Check(scope.Guilds.AddGPHistoryForCharacter(guild, 50, 10, 5) == GuildResults.GPHistoryFailed, "history statement failed");
        scope.Sql.ParamAnswer = (_, p) =>
        {
            p[0].Value = 0;
            return 0;
        };
        Check(scope.Guilds.AddGPHistoryForCharacter(guild, 50, 10, 5) == GuildResults.GPHistoryFailed && scope.Asserts.Count == 3, "history result 0");
        Check(scope.Guilds.DBAddGPHistory(5, 1, 10, 9) == GuildResults.GPHistoryReason, "reason 9");

        // A master vote without candidates (the only member is the offline master; the candidate
        // procedure answers 300) fails with 2 and the vote is removed again (wave 3b ported the votes).
        scope.Sent.Clear();
        scope.Guilds.OnGuildRequest(GuildScope.Request(GuildRequestTypes.MasterVoteStart).WriteUInt32(1).WriteUInt32(5));
        Check(Hex(Payload(scope.Sent[0].Msg)) == "01000000020200" && scope.Services.Votes.Votes.Count == 0 && guild.Candidates.Count == 0,
              "vote without candidates");

        // Clear releases the records and empties the manager.
        InstanceGuild record = guild.Record!;
        scope.Guilds.Clear();
        Check(scope.Guilds.Guilds.Count == 0 && guild.Record == null && guild.Members.Count == 0 && record.Owner == null, "cleared");

        // Unknown subtypes assert.
        int nAsserts = scope.Asserts.Count;
        scope.Guilds.OnGuildRequest(GuildScope.Request(99));
        scope.Guilds.OnGuildNotify(new Msg(GuildOpcodes.GsNotify).WriteByte(99));
        Check(scope.Asserts.Count == nAsserts + 2, "unknown subtypes");
    }
}
