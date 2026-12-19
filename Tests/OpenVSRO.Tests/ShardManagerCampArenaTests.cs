using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.TrainingCamp;
using OpenVSRO.ServerCommon.Util;
using OpenVSRO.ShardManager;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Schedules;
using OpenVSRO.ShardManager.Temples;
using OpenVSRO.ShardManager.TrainingCamps;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.Tests;

/// <summary>The training camp, battle arena, flag world and temple port of SR_ShardManager (wave 3c).</summary>
internal static partial class ShardManagerCampArenaTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static byte[] Payload(Msg msg) => msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();

    private static string Hex(Msg msg) => Convert.ToHexString(Payload(msg));

    private static string Le32(uint dw) => Convert.ToHexString(BitConverter.GetBytes(dw));

    private static string Le16(ushort w) => Convert.ToHexString(BitConverter.GetBytes(w));

    private static string Str(string text) => Le16((ushort)text.Length) + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(text));

    // The training camp statements without a database: every statement is recorded, the answers
    // come from the delegate (exec result, int return value).
    private sealed class FakeCampSql(ShardServices services) : TrainingCampSql(services)
    {
        public readonly List<string> Statements = [];
        public Func<string, (int Ret, long Value)> Answer = _ => (0, 1);

        public override int ExecDirectWithReturnValue(string sql, bool bReturnValue, out long value)
        {
            Statements.Add(sql);
            (int nRet, long nValue) = Answer(sql);
            value = bReturnValue ? nValue : 0;
            return nRet;
        }
    }

    // The shard objects with the instance tables, a fake camp SQL and the sent messages recorded;
    // the asserts are collected.
    private sealed class CampScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;

        public readonly List<string> Asserts = [];
        public readonly List<(uint Session, Msg Msg)> Sent = [];
        public readonly ShardServices Services;
        public readonly FakeCampSql Sql;

        public CampScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ServerCommonDiagnostics.MessageBoxHandler = _ => { };
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            Check(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, new ReferenceData());
            _ = new ShardMainProcess(Services);
            Sql = new FakeCampSql(Services);
            Camps.Sql = Sql;
            Camps.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
            Camps.LocalNow = () => new DateTime(2026, 12, 19, 10, 20, 30);
            Camps.Board.Now = () => 0x01020304;
        }

        public TrainingCampManager Camps => Services.TrainingCamps;

        public User AddUser(uint dwJID, uint dwCharID, string name, uint dwSession)
        {
            User user = new(Services) { State = UserStates.InGame };
            user.LoginInfo.JID = dwJID;
            user.LoginInfo.CharID = dwCharID;
            user.LoginInfo.CharName = name;
            user.LoginInfo.GameServerSession = dwSession;
            Services.Users.AddUserForTest(user);
            return user;
        }

        // A camp with members {CharID, name, class, joined level, user}; the first leader is the
        // camp's leader.
        public TrainingCamp AddCamp(uint dwCampID, params (uint CharID, string Name, byte Class, byte JoinedLevel, User? User)[] members)
        {
            TrainingCamp camp = new(Camps);
            InstanceTrainingCamp record = Services.Db.GetTable(ShardTableSlot.TrainingCamp)!.CreateRecord<InstanceTrainingCamp>();
            record.ID = (int)dwCampID;
            record.Rank = 3;
            record.GraduateCount = 4;
            camp.Camp = record;
            DBTable memberTable = Services.Db.GetTable(ShardTableSlot.TrainingCampMember)!;
            foreach ((uint dwCharID, string name, byte byClass, byte byJoined, User? user) in members)
            {
                InstanceTrainingCampMember rec = memberTable.CreateRecord<InstanceTrainingCampMember>();
                rec.CampID = (int)dwCampID;
                rec.CharID = (int)dwCharID;
                rec.CharName = name;
                rec.RefObjID = 1907;
                rec.MemberClass = byClass;
                rec.CharJoinedLevel = byJoined;
                rec.CharCurLevel = (byte)(byJoined + 1);
                rec.CharMaxLevel = (byte)(byJoined + 2);
                rec.HonorPoint = 100;
                camp.AddMember(1, rec, user, []);
                if (byClass == TrainingCampClass.Leader && camp.Leader == null)
                    camp.Leader = rec;
                Camps.InsertCharCampMap(dwCharID, camp);
                if (user != null)
                    user.TrainingCampID = dwCampID;
            }
            Camps.Camps.Add(dwCampID, camp);
            return camp;
        }

        public List<string> HexOf(ushort wOpcode)
        {
            List<string> list = [];
            foreach ((uint _, Msg msg) in Sent)
            {
                if (msg.Opcode == wOpcode)
                    list.Add(Hex(msg));
            }
            return list;
        }

        public void Dispose()
        {
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
        }
    }

    private static Msg CampRequest(byte bySubType, uint dwSession = 77) =>
        new Msg(ShardOpcodes.TrainingCampReq) { SessionId = dwSession }.WriteByte(bySubType);

    // ---------------------------------------------------------------------------------------------

    /// <summary>The training camp message builders, statement texts and result mappings.</summary>
    public static void CampMessagesAndSql()
    {
        Check(TrainingCampMessages.Notify(1).Opcode == 0x3C80 && TrainingCampMessages.Ack(1).Opcode == 0xBC80, "camp opcodes");
        Check(TrainingCampOpcodes.ApplyReq == TransactionOpcodes.MentorApply, "the apply opcode is the mentor transaction");
        Check(Hex(TrainingCampMessages.AckError(5, 0x680B)) == "05000000" + "02" + "0B68", "0xBC80 error");
        Check(Hex(TrainingCampMessages.Camp(0, 9)) == "00" + "09000000", "0x3C80 created");
        Check(Hex(TrainingCampMessages.MemberLeft(3, 9, 7, 2)) == "03" + "09000000" + "07000000" + "02", "0x3C80 kicked");
        Check(Hex(TrainingCampMessages.TextUpdated(9, "t", "cc")) == "07" + "09000000" + Str("t") + Str("cc"), "0x3C80 text");
        Check(Hex(TrainingCampMessages.MemberStatus(9, 7, 2, 55)) == "05" + "09000000" + "07000000" + "02" + "37000000", "0x3C80 status");
        Check(Hex(TrainingCampMessages.MemberStats(9, 7, 1, 2, 3, 4, 5)) == "0D" + "09000000" + "07000000" + "01000000" + "0200" + "0300" + "0400" + "0500",
              "0x3C80 stats");
        Check(Hex(TrainingCampMessages.CampText(9, 1, "a", "b")) == "06" + "09000000" + "01" + Str("a") + Str("b"), "0x3C80 camp text");
        Check(Hex(TrainingCampMessages.MentorAnswer(7, 2)) == "14" + "07000000" + "01" + "02", "0x3C80 mentor answer");
        Check(Hex(TrainingCampMessages.MentorError(7, 0x6826)) == "14" + "07000000" + "02" + "2668", "0x3C80 mentor error");

        Check(TrainingCampSql.RefreshMemberStatus(9, 7, 2, 55) == "{CALL _TRAINING_CAMP_REFRESHMEMBERSTATUS (9, 7, 2, 55)}", "refresh SQL");
        Check(TrainingCampSql.DelMember(9, 7, 1) == "{?=CALL _TRAINING_CAMP_DELMEMBER (9, 7, 1)}", "delmember SQL");
        Check(TrainingCampSql.MemberGraduate(9, 7, -3) == "{?=CALL _TRAINING_CAMP_MEMBER_GRADUATE (9, 7, -3)}", "graduate SQL");
        Check(TrainingCampSql.DelCamp(9, 7) == "{?=CALL _TRAINING_CAMP_DELCAMP (9, 7)}", "delcamp SQL");
        Check(TrainingCampSql.CreateCamp(7) == "{?=CALL _TRAINING_CAMP_CREATE (7)}", "create SQL");
        Check(TrainingCampSql.AddMember(9, 7) == "{?=CALL _TRAINING_CAMP_ADDMEMBER (9,7)}", "addmember SQL");

        Check(TrainingCamp.DelMemberResult(-1) == TrainingCampResults.NoMember && TrainingCamp.DelMemberResult(0) == 2 &&
              TrainingCamp.DelMemberResult(-2000) == TrainingCampResults.NoCamp && TrainingCamp.DelMemberResult(-2001) == TrainingCampResults.NotLeader &&
              TrainingCamp.DelMemberResult(-5000) == 2, "delmember results");
        Check(TrainingCamp.GraduateResult(-2002) == TrainingCampResults.NoMember && TrainingCamp.GraduateResult(-2003) == TrainingCampResults.NoMember &&
              TrainingCamp.GraduateResult(-2004) == 2 && TrainingCamp.GraduateResult(-2001) == TrainingCampResults.NotLeader, "graduate results");
        Check(TrainingCamp.CreateCampResult(-7) == TrainingCampResults.Db && TrainingCamp.CreateCampResult(-2005) == TrainingCampResults.DbState &&
              TrainingCamp.CreateCampResult(-2) == TrainingCampResults.Name && TrainingCamp.CreateCampResult(-4) == null, "create results");
        Check(TrainingCamp.AddMemberResult(-11) == TrainingCampResults.MentorFull && TrainingCamp.AddMemberResult(-12) == TrainingCampResults.TraineeFull &&
              TrainingCamp.AddMemberResult(-1001) == TrainingCampResults.NoMember && TrainingCamp.AddMemberResult(-1000) == TrainingCampResults.NoCamp &&
              TrainingCamp.AddMemberResult(-9) == 2, "addmember results");
        // float 0.1 is a little above 0.1: 10 gives 1, 9 gives 0.
        Check(TrainingCamp.MentorHonor(10) == 1 && TrainingCamp.MentorHonor(9) == 0 && TrainingCamp.MentorHonor(39) == 3, "mentor honor");

        using CampScope scope = new();
        scope.Sql.Answer = _ => (0, 42);
        Check(TrainingCamp.DBCreateCamp(scope.Sql, out uint dwCampID, 7) == 1 && dwCampID == 42, "create camp");
        scope.Sql.Answer = _ => (0, -3);
        Check(TrainingCamp.DBCreateCamp(scope.Sql, out _, 7) == TrainingCampResults.DbState, "create camp error");
        scope.Sql.Answer = _ => (-1, 0);
        Check(TrainingCamp.DBCreateCamp(scope.Sql, out _, 7) == TrainingCampResults.Db, "create camp exec failure");
        Check(TrainingCamp.DBAddMember(scope.Sql, 9, 7) == TrainingCampResults.DbState, "add member exec failure");
        Check(!TrainingCamp.DBIsHonorUpdateNeeded(scope.Sql), "honor check failure");
        scope.Sql.Answer = _ => (0, 0);
        Check(TrainingCamp.DBIsHonorUpdateNeeded(scope.Sql), "honor update needed");
        scope.Sql.Answer = _ => (1, 1);
        TrainingCamp.DBUpdateHonorRank(scope.Camps);
        Check(scope.Sent.Count == 1 && Hex(scope.Sent[0].Msg) == "0B" && scope.Sql.Statements[^1] == TrainingCampSql.UpdateHonorRank, "honor rank update");
    }

    /// <summary>The camp members: summary, status, stats, kick, graduation honor and the 0x7C80 / 0x7C81 member requests.</summary>
    public static void CampMembers()
    {
        using CampScope scope = new();
        User leaderUser = scope.AddUser(1, 100, "Leader", 50);
        User traineeUser = scope.AddUser(3, 102, "Trainee", 51);
        TrainingCamp camp = scope.AddCamp(9,
            (100, "Leader", TrainingCampClass.Leader, 60, leaderUser),
            (101, "Mentor", TrainingCampClass.Mentor, 45, null),
            (102, "Trainee", TrainingCampClass.Trainee, 20, traineeUser),
            (103, "Old", TrainingCampClass.Trainee, 33, null));

        Msg summary = new(1);
        camp.WriteSummaryToMsg(summary);
        Check(Hex(summary) == "3D" + "3E" + Le32(1907) + Str("Leader") + "04000000" + "03" + "01000000" + "02000000", "summary");
        Check(scope.Camps.FindCampByChar(102) == camp && scope.Camps.FindTrainingCamp(9) == camp && scope.Camps.FindCampByChar(5) == null, "lookups");

        // 0x7C81 subtype 5: the maximum level through the procedure.
        scope.Camps.OnRequest7C81(new Msg(1).WriteByte(5).WriteUInt32(9).WriteUInt32(101).WriteByte(2).WriteUInt32(50));
        Check(scope.Sql.Statements[^1] == "{CALL _TRAINING_CAMP_REFRESHMEMBERSTATUS (9, 101, 2, 50)}" && camp.FindMember(101)!.Record!.CharMaxLevel == 50,
              "max level");
        Check(Hex(scope.Sent[^1].Msg) == "05" + "09000000" + "65000000" + "02" + "32000000", "status broadcast");
        // Type 3 sets the honor without a statement; an unknown type asserts and still broadcasts.
        int nStatements = scope.Sql.Statements.Count;
        camp.RefreshMemberStatus(101, 3, 77, null);
        Check(camp.FindMember(101)!.Record!.HonorPoint == 77 && scope.Sql.Statements.Count == nStatements, "honor");
        camp.RefreshMemberStatus(101, 9, 1, null);
        Check(scope.Asserts.Count == 1 && scope.Sent[^1].Msg.Opcode == 0x3C80, "unknown status type");
        camp.RefreshMemberStatus(101, 1, 0, leaderUser);
        Check(camp.FindMember(101)!.User == leaderUser, "online");
        camp.RefreshMemberStatus(101, 1, 1, null);
        Check(camp.FindMember(101)!.User == null, "offline");

        // 0x7C81 subtype 13: the stats to every game server but the sender.
        scope.Camps.OnRequest7C81(new Msg(1) { SessionId = 50 }.WriteByte(13).WriteUInt32(9).WriteUInt32(102).WriteUInt32(8)
            .WriteUInt16(1).WriteUInt16(2).WriteUInt16(3).WriteUInt16(4));
        TrainingCampMember trainee = camp.FindMember(102)!;
        Check(trainee.Dw08 == 8 && trainee.Aw0C[3] == 4 && scope.Sent[^1].Msg.Opcode == 0x3C80 && Payload(scope.Sent[^1].Msg)[0] == 13, "stats");

        // 0x7C81 subtype 6: the relay with the camp ID.
        scope.Camps.OnRequest7C81(new Msg(1).WriteByte(6).WriteUInt32(9).WriteByte(4).WriteString("x").WriteString("y"));
        Check(Hex(scope.Sent[^1].Msg) == "06" + "09000000" + "04" + Str("x") + Str("y"), "camp text relay");

        // A kick by the leader is refused while the leader recruits.
        leaderUser.CampRegID = 5;
        Check(scope.Camps.KickMember(2, 9, 101) == TrainingCampResults.LeaderRecruiting, "kick while recruiting");
        leaderUser.CampRegID = 0;
        Check(scope.Camps.KickMember(2, 9, 100) == TrainingCampResults.IsLeader && scope.Camps.KickMember(2, 8, 101) == TrainingCampResults.NoCamp,
              "kick the leader / no camp");
        scope.Sql.Answer = _ => (0, -2001);
        Check(scope.Camps.KickMember(1, 9, 101) == TrainingCampResults.NotLeader && camp.FindMember(101) != null, "kick refused by the DB");
        // Reason 3 (deleted character): no statement.
        nStatements = scope.Sql.Statements.Count;
        Check(scope.Camps.KickMember(3, 9, 103) == 1 && camp.FindMember(103) == null && scope.Camps.FindCampByChar(103) == null &&
              scope.Sql.Statements.Count == nStatements, "kick a deleted character");
        Check(Hex(scope.Sent[^1].Msg) == "03" + "09000000" + "67000000" + "03", "kick broadcast");

        // 0x7C80 subtype 4: the trainee (joined at 20) graduates: the leader gets 20, the mentor 2.
        scope.Sql.Answer = _ => (0, 1);
        scope.Camps.OnRequest7C80(CampRequest(4).WriteUInt32(66).WriteUInt32(9).WriteUInt32(102).WriteByte(1).WriteInt32(15));
        Check(scope.Sql.Statements[^1] == "{?=CALL _TRAINING_CAMP_MEMBER_GRADUATE (9, 102, 15)}", "graduate statement");
        Check(camp.Camp!.GraduateCount == 5 && camp.Camp.EvaluationPoint == 15 && camp.Camp.LatestEvaluationDate.Day == 19 &&
              camp.Camp.LatestEvaluationDate.Minute == 20, "camp evaluation");
        Check(camp.FindMember(100)!.Record!.HonorPoint == 120 && camp.FindMember(101)!.Record!.HonorPoint == 79, "graduate honor");
        Check(camp.FindMember(102) == null && traineeUser.TrainingCampID == 0 && scope.Camps.FindCampByChar(102) == null, "graduate left");
        List<string> notes = scope.HexOf(0x3C80);
        Check(notes[^1] == "04" + "09000000" + "66000000" + "01", "graduate broadcast");
        Check(scope.Sent[^1].Session == 77 && Hex(scope.Sent[^1].Msg) == "42000000" + "01", "graduate answer");

        // 0x7C80 subtype 7: the texts; an empty title is refused.
        scope.Camps.OnRequest7C80(CampRequest(7).WriteUInt32(67).WriteUInt32(9).WriteString(string.Empty).WriteString("c"));
        Check(Hex(scope.Sent[^1].Msg) == "43000000" + "02" + "1768", "text length");
        scope.Sql.Answer = _ => (-1, 0);
        scope.Camps.OnRequest7C80(CampRequest(7).WriteUInt32(68).WriteUInt32(9).WriteString("T").WriteString("C"));
        Check(Hex(scope.Sent[^1].Msg) == "44000000" + "02" + "0200" && camp.Camp.CommentTitle == string.Empty, "text update failed and restored");
        scope.Sql.Answer = _ => (0, 1);
        scope.Camps.OnRequest7C80(CampRequest(7).WriteUInt32(69).WriteUInt32(9).WriteString("T").WriteString("C"));
        Check(camp.Camp.CommentTitle == "T" && scope.Sql.Statements[^1].StartsWith("UPDATE _TRAININGCAMP SET", StringComparison.Ordinal) &&
              Hex(scope.Sent[^1].Msg) == "45000000" + "01", "text update");

        // 0x7C80 subtype 1: only the leader disbands; the members lose the camp.
        scope.Camps.OnRequest7C80(CampRequest(1).WriteUInt32(70).WriteUInt32(9).WriteUInt32(101));
        Check(Hex(scope.Sent[^1].Msg) == "46000000" + "02" + "1668", "disband by a mentor");
        scope.Camps.OnRequest7C80(CampRequest(1).WriteUInt32(71).WriteUInt32(9).WriteUInt32(100));
        Check(scope.Sql.Statements[^1] == "{?=CALL _TRAINING_CAMP_DELCAMP (9, 100)}" && scope.Camps.FindTrainingCamp(9) == null &&
              scope.Camps.FindCampByChar(100) == null && leaderUser.TrainingCampID == 0, "disband");
        Check(scope.HexOf(0x3C80)[^1] == "01" + "09000000" && Hex(scope.Sent[^1].Msg) == "47000000" + "01", "disband messages");
    }

    /// <summary>The recruit board: register, pages, the list page request, the applications and the logout.</summary>
    public static void CampRecruitBoard()
    {
        using CampScope scope = new();
        User leader = scope.AddUser(1, 100, "Leader", 50);
        User applicant = scope.AddUser(2, 200, "Apply", 52);
        User member = scope.AddUser(3, 102, "Trainee", 51);
        TrainingCamp camp = scope.AddCamp(9,
            (100, "Leader", TrainingCampClass.Leader, 60, leader),
            (102, "Trainee", TrainingCampClass.Trainee, 20, member));

        // Subtype 16 {request, JID, ID, camp, flags, text}: the camp ID must be the leader's.
        scope.Camps.OnRequest7C80(CampRequest(16).WriteUInt32(80).WriteUInt32(1).WriteUInt32(0).WriteUInt32(8).WriteByte(1).WriteString("hi"));
        Check(Hex(scope.Sent[^1].Msg) == "50000000" + "02" + "1668", "register for another camp");
        scope.Camps.OnRequest7C80(CampRequest(16).WriteUInt32(81).WriteUInt32(3).WriteUInt32(0).WriteUInt32(9).WriteByte(1).WriteString("hi"));
        Check(Hex(scope.Sent[^1].Msg) == "51000000" + "02" + "1668", "register by a trainee");
        scope.Camps.OnRequest7C80(CampRequest(16).WriteUInt32(82).WriteUInt32(1).WriteUInt32(0).WriteUInt32(9).WriteByte(3).WriteString("hi"));
        Check(Hex(scope.Sent[^1].Msg) == "52000000" + "01" + "01000000" && leader.CampRegID == 1, "register");
        Check(scope.Camps.Board.Pages.Count == 1 && scope.Camps.Board.Pages[0].Count == 1, "one page");
        string entry = "01000000" + "09000000" + "03" + Str("hi") + "04030201";
        string campSummary = "3D" + "3E" + Le32(1907) + Str("Leader") + "04000000" + "03" + "00000000" + "01000000";
        Check(Convert.ToHexString(scope.Camps.Board.Pages[0].Payload) == entry + campSummary, "page entries");
        Check(scope.Camps.IsLeaderRecruiting(9), "the leader recruits");
        scope.Camps.OnRequest7C80(CampRequest(16).WriteUInt32(83).WriteUInt32(1).WriteUInt32(0).WriteUInt32(9).WriteByte(1).WriteString("hi"));
        Check(Hex(scope.Sent[^1].Msg) == "53000000" + "02" + "2568", "registered twice");

        // Subtype 19: the member sees its leader's entry in front of the page.
        scope.Camps.OnRequest7C80(CampRequest(19).WriteUInt32(84).WriteUInt32(3).WriteByte(5));
        Check(Hex(scope.Sent[^1].Msg) == "54000000" + "01" + "01" + "00" + "02" + entry + campSummary + entry + campSummary, "list page with own entry");
        scope.Camps.OnRequest7C80(CampRequest(19).WriteUInt32(85).WriteUInt32(2).WriteByte(0));
        Check(Hex(scope.Sent[^1].Msg) == "55000000" + "01" + "01" + "00" + "01" + entry + campSummary, "list page");

        // Subtype 17: the text and flags of the entry.
        scope.Camps.OnRequest7C80(CampRequest(17).WriteUInt32(86).WriteUInt32(1).WriteUInt32(1).WriteUInt32(9).WriteByte(1).WriteString("yo"));
        Check(Hex(scope.Sent[^1].Msg) == "56000000" + "01" + "01000000" && scope.Camps.Board.Find(1)!.Text == "yo", "update entry");

        // The application of a level 30 character starts a mentor job of 15 s to the leader.
        Msg apply = new Msg(1).WriteUInt32(1).WriteUInt32(0).WriteByte(0).WriteByte(30).WriteUInt32(0).WriteString("please");
        Check(scope.Camps.OnApplyToRecruit(2, TrainingCampOpcodes.ApplyReq, apply) == 1 && scope.Camps.Board.Find(1)!.Pending, "application started");
        Msg again = new Msg(1).WriteUInt32(1).WriteUInt32(0).WriteByte(0).WriteByte(30).WriteUInt32(0).WriteString("please");
        User other = scope.AddUser(4, 201, "Other", 52);
        Check(scope.Camps.OnApplyToRecruit(4, TrainingCampOpcodes.ApplyReq, again) == TrainingCampResults.RegPending, "application pending");
        Check(scope.Camps.OnApplyToRecruit(3, TrainingCampOpcodes.ApplyReq, new Msg(1)) == TrainingCampResults.InCamp, "already in a camp");
        Msg mentor = new Msg(1).WriteUInt32(1).WriteUInt32(0).WriteByte(0).WriteByte(45).WriteUInt32(0).WriteString("m");
        Check(scope.Camps.OnApplyToRecruit(4, TrainingCampOpcodes.ApplyReq, mentor) == TrainingCampResults.RegClass, "mentor not wanted");
        Check(TrainingCampManager.CheckApplication(60, camp, 3) == 3 && TrainingCampManager.CheckApplication(45, camp, 2) == 1, "class check");

        // The leader's answer: a timeout tells the applicant; an acceptance with another entry ID of the
        // leader is refused to both.
        MentorJob job = new(scope.Services);
        job.Init(2, TrainingCampOpcodes.ApplyReq, 1, 15.0f, 0, 0);
        job.Request.RegID = 1;
        scope.Camps.Board.Find(1)!.Pending = true;
        scope.Camps.ProcessMentorJob(job, Transaction.AnswerTimeout);
        Check(!scope.Camps.Board.Find(1)!.Pending && scope.Sent[^1].Session == 52 && Hex(scope.Sent[^1].Msg) == "14" + "02000000" + "01" + "02", "timeout");
        leader.CampRegID = 7;
        scope.Camps.ProcessMentorJob(job, 1);
        Check(scope.Sent[^2].Session == 52 && Hex(scope.Sent[^2].Msg) == "14" + "02000000" + "02" + "2668" &&
              scope.Sent[^1].Session == 50 && Hex(scope.Sent[^1].Msg) == "14" + "01000000" + "02" + "2668", "accepted without the entry");
        leader.CampRegID = 1;
        _ = other;

        // An offline registrant's entry is dropped by the next rebuild; the logout unregisters.
        Check(scope.Camps.Board.Unregister(2, 1) == false, "only the registrant unregisters");
        scope.Camps.UnregisterOnLogout(leader);
        Check(scope.Camps.Board.Find(1) == null && scope.Camps.Board.Pages.Count == 0, "logout unregisters");
        scope.Camps.Board.Register(camp, 99, new TrainingCampRegInfo { Dw04 = 9, Flags = 1 }, out uint dwID);
        Check(dwID == 2, "next serial");
        scope.Camps.Board.RebuildListMsgs();
        Check(scope.Camps.Board.Find(2) == null && scope.Camps.Board.Pages.Count == 0, "offline entry dropped");
    }

    /// <summary>The temple open lists, the schedule parameters, the open times of 0x7CDC and the gate jobs without worlds.</summary>
    public static void TempleOpenTimes()
    {
        Check(ScheduleParams.GetInt("A=1/WORLD_OPEN_TIME= 45 /B=2", "WORLD_OPEN_TIME", out int nValue) && nValue == 45, "get int");
        Check(!ScheduleParams.GetInt("A=1", "WORLD_OPEN_TIME", out _) && !ScheduleParams.GetInt("A", "A", out _), "no key / bad text");
        Check(ScheduleParams.GetWorldOpenMinutes(string.Empty) == 30 && ScheduleParams.GetWorldOpenMinutes("WORLD_OPEN_TIME=20") == 20, "open minutes");

        TempleOpenSchedule open = new();
        Check(ScheduleParams.BuildOpenTimeList("NOTIFY_BEFORE_OPEN=5/WORLD_OPEN_TIME=30/NOTIFY_BEFORE_OPEN=10", open, 1000), "open list");
        Check(open.OpenTime == 2800 && open.Entries.Count == 3 && open.Entries[0] == new TempleOpenTime(2200, false) &&
              open.Entries[1] == new TempleOpenTime(2500, false) && open.Entries[2] == new TempleOpenTime(2800, true), "open list sorted");
        TempleOpenSchedule none = new();
        Check(!ScheduleParams.BuildOpenTimeList("NOTIFY_BEFORE_OPEN=5", none, 1000) && none.Entries.Count == 0, "no opening");
        none.SetDefault(1000);
        Check(none.OpenTime == 2800 && none.Entries.Count == 4 && none.Entries[0].Time == 1000 && none.Entries[3].Open, "default list");

        SchedulePeriod prev = new(1000, 5000, "WORLD_OPEN_TIME=10");
        SchedulePeriod next = new(9000, 12000, string.Empty);
        Check(ShardTempleGate.QueryOpenTime(false, 0, 6000, prev, next, out uint dwPrev, out uint dwNext) && dwPrev == 1600 && dwNext == 10800,
              "closed temple");
        Check(ShardTempleGate.QueryOpenTime(true, 7000, 6000, prev, next, out dwPrev, out dwNext) && dwPrev == 1600 && dwNext == 7000, "before the opening");
        Check(ShardTempleGate.QueryOpenTime(true, 7000, 8000, prev, next, out dwPrev, out dwNext) && dwPrev == 7000 && dwNext == 10800, "after the opening");
        Check(!ShardTempleGate.QueryOpenTime(true, 7000, 8000, null, next, out _, out _) &&
              !ShardTempleGate.QueryOpenTime(true, 7000, 8000, prev, null, out _, out _), "a period missing");

        using CampScope scope = new();
        ShardTempleGate temples = scope.Services.Temples;
        temples.Now = () => 6000;
        // Without the schedules the open times are unknown (0x7CDC answers {1}).
        Check(!temples.QueryAnubisAndIsisNextOpenTime(out _, out _), "no schedule");
        List<string> defines = [];
        temples.PrevPeriod = (define, _) => { defines.Add(define); return prev; };
        temples.NextPeriod = (define, _) => { defines.Add(define); return next; };
        Check(temples.QueryHaroerisAndSethNextOpenTime(out DateTime dtPrev, out DateTime dtNext) &&
              dtPrev == ShardTempleGate.LocalTime(1600) && dtNext == ShardTempleGate.LocalTime(10800) &&
              defines[0] == ShardTempleGate.DefineHaroerisAndSeth, "Haroeris open times");

        // The Anubis gate job: the open state for 0x7CDC, the notices and the opening (no worlds:
        // the reference rows are missing, which asserts), then the end.
        ArenaFakeHost host = new() { Begin = 1000, End = 9000, Define = AnubisAndIsisGateJob.DefineName, Param = "WORLD_OPEN_TIME=30/NOTIFY_BEFORE_OPEN=10" };
        AnubisAndIsisGateJob anubis = new(scope.Services, host);
        host.Running = true;
        Check(!anubis.OnBegin() && !temples.AnubisAndIsisOpen, "another job of the define runs");
        host.Running = false;
        Check(anubis.OnBegin() && temples.AnubisAndIsisOpen && temples.AnubisAndIsisOpenTime == 2800 && host.Notices.Count == 1 &&
              host.Logs[^1] == "Scheduleing :  Anubis And Isis Of Temple Schedule is Start !", "begin");
        temples.Now = () => 2000;
        Check(temples.QueryAnubisAndIsisNextOpenTime(out dtPrev, out dtNext) && dtPrev == ShardTempleGate.LocalTime(1600) &&
              dtNext == ShardTempleGate.LocalTime(2800), "the running temple's opening comes next");
        temples.Now = () => 6000;
        Check(temples.QueryAnubisAndIsisNextOpenTime(out dtPrev, out dtNext) && dtPrev == ShardTempleGate.LocalTime(2800) &&
              dtNext == ShardTempleGate.LocalTime(10800), "the running temple's opening was the last one");
        anubis.OnTick(2200);
        Check(host.Notices.Count == 1 && anubis.Open.Entries.Count == 2, "the time has not passed");
        anubis.OnTick(2201);
        Check(host.Notices.Count == 2 && ArenaHex(host.Notices[^1]) == "02" + "01" + "00" + "0A" && anubis.Open.Entries.Count == 1, "notice");
        anubis.OnTick(2801);
        Check(anubis.Open.Entries.Count == 0 && host.Notices.Count == 2 && scope.Asserts.Count == 1, "opening without worlds");
        anubis.OnEnd(9000);
        Check(!temples.AnubisAndIsisOpen && host.Notices.Count == 2 && scope.Asserts.Count == 2, "end without worlds");

        // The Haroeris gate job without a parameter: notices at 30, 10 and 5 minutes.
        ArenaFakeHost haroerisHost = new() { Begin = 1000, End = 9000, Define = HaroerisGateJob.DefineName };
        HaroerisGateJob haroeris = new(scope.Services, haroerisHost);
        Check(haroeris.OnBegin() && temples.HaroerisAndSethOpen && haroeris.Open.Entries.Count == 4, "Haroeris begin");
        haroeris.OnTick(1001);
        Check(ArenaHex(haroerisHost.Notices[^1]) == "02" + "01" + "01" + "1E", "30 minute notice");
        haroeris.OnEnd(9000);
        Check(!temples.HaroerisAndSethOpen, "Haroeris end");

        // DecideTempleWinner is called by the opening only; the winner rule itself.
        Check(AssociationReputationManager.Winner(new AssociationReputationManager.TemplePoints { Hunter = 3, Robber = 2 }) == AssociationWinners.TraderHunter,
              "winner");
        Msg notice = new(1);
        TempleMessages.WriteOpenedLayer(notice, 0x1234, 7);
        TempleMessages.WriteClosedLayer(notice, 0x22, 7);
        TempleMessages.WriteMonthToMinute(notice, new DateTime(2026, 12, 19, 10, 5, 0));
        Check(Hex(notice) == "34120000" + "0700" + "2200" + "0700" + "0C" + "13" + "0A" + "05", "temple fields");
    }
}
