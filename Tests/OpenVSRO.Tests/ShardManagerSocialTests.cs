using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;
using OpenVSRO.ShardManager;
using OpenVSRO.ShardManager.Guilds;
using OpenVSRO.ShardManager.Messenger;
using OpenVSRO.ShardManager.Parties;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Votes;

namespace OpenVSRO.Tests;

/// <summary>The party, messenger and vote port of SR_ShardManager (wave 3b).</summary>
internal static class ShardManagerSocialTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static byte[] Payload(Msg msg) => msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();

    private static string Hex(Msg msg) => Convert.ToHexString(Payload(msg));

    // The messenger statements without a database: every statement is recorded; the answers come
    // from the delegates; the selects hand out the rows of Rows (CharID, FriendCharID).
    private sealed class FakeMessengerSql(ShardServices services) : MessengerSql(services)
    {
        public readonly List<string> Statements = [];
        public Func<string, (int Ret, long Value)> Answer = _ => (0, 1);
        public Func<string, IList<DBParam>, int> ParamAnswer = (_, p) => { p[0].Value = 1; return 0; };
        public readonly List<(int CharID, int FriendCharID, string Name, int RefObjID)> Rows = [];

        public override int ExecDirectWithReturnValue(string sql, out long value)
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

        public override int SelectFriends(DBTable table, string clause, int nTemplate, List<InstanceFriend> rows)
        {
            Statements.Add(clause);
            foreach ((int nCharID, int nFriendCharID, string name, int nRefObjID) in Rows)
            {
                bool bMatch = clause == WhereCharID((uint)nCharID) || clause == WhereCharAndFriend((uint)nCharID, (uint)nFriendCharID);
                if (!bMatch)
                    continue;
                InstanceFriend row = table.CreateRecord<InstanceFriend>();
                row.CharID = nCharID;
                row.FriendCharID = nFriendCharID;
                row.FriendCharName = name;
                row.RefObjID = nRefObjID;
                rows.Add(row);
            }
            return 1;
        }
    }

    // The guild statements without a database (for the vote that delegates the master).
    private sealed class FakeGuildSql(ShardServices services) : GuildSql(services)
    {
        public readonly List<string> Statements = [];

        public override int ExecDirectWithReturnValue(string sql, bool bReturnValue, out long value)
        {
            Statements.Add(sql);
            value = 1;
            return 0;
        }

        public override int ExecDirectWithParams(string sql, IList<DBParam> parameters)
        {
            Statements.Add(sql);
            return -1;
        }
    }

    // The shard objects with the instance tables registered from their declarations, fake SQL
    // executors and the sent messages recorded; the asserts are collected.
    private sealed class SocialScope : IDisposable
    {
        private readonly Action<string>? _oldAssert = ServerCommonDiagnostics.AssertHandler;
        private readonly Action<string>? _oldBox = ServerCommonDiagnostics.MessageBoxHandler;

        public readonly List<string> Asserts = [];
        public readonly List<(uint Session, Msg Msg)> Sent = [];
        public readonly ShardServices Services;
        public readonly FakeMessengerSql MessengerSql;
        public readonly FakeGuildSql GuildSql;
        public uint Now = 1_000_000;
        public uint Tick = 5000;

        public SocialScope()
        {
            ServerCommonDiagnostics.AssertHandler = Asserts.Add;
            ServerCommonDiagnostics.MessageBoxHandler = _ => { };
            ShardDb db = new(bDescribeFromDeclaration: true) { Mode = ShardDb.ConnectMode };
            Check(db.RegisterInstanceTables(), "register the instance tables");
            Services = new ShardServices(db, new ReferenceData());
            _ = new ShardMainProcess(Services);
            MessengerSql = new FakeMessengerSql(Services);
            GuildSql = new FakeGuildSql(Services);
            Services.Messenger.Sql = MessengerSql;
            Services.Guilds.Sql = GuildSql;
            Services.Parties.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
            Services.Parties.Now = () => Now;
            Services.Messenger.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
            Services.Messenger.PackedNow = () => 0x12345678;
            Services.Votes.SentMessages = msg => Sent.Add((0, msg));
            Services.Votes.TickCount = () => Tick;
            Services.Guilds.SentMessages = (dwSession, msg) => Sent.Add((dwSession, msg));
        }

        public PartyManager Parties => Services.Parties;

        // A user in the game: JID, CharID, name, session (the game server).
        public User AddUser(uint dwJID, uint dwCharID, string name, uint dwSession, byte byPartyType = 1)
        {
            User user = new(Services) { State = UserStates.InGame, RefObjID = 1907, Country = 0 };
            user.LoginInfo.JID = dwJID;
            user.LoginInfo.CharID = dwCharID;
            user.LoginInfo.CharName = name;
            user.LoginInfo.GameServerSession = dwSession;
            user.PartyMember.ID = dwJID;
            user.PartyMember.Name = name;
            user.PartyMember.PartyType = byPartyType;
            Services.Users.AddUserForTest(user);
            return user;
        }

        public (uint Session, Msg Msg) Last => Sent[^1];

        public void Dispose()
        {
            ServerCommonDiagnostics.AssertHandler = _oldAssert;
            ServerCommonDiagnostics.MessageBoxHandler = _oldBox;
        }
    }

    // A member info of the user for a request (ID, name, level, party type).
    private static void WriteMember(Msg msg, uint dwJID, string name, byte byLevel, byte byPartyType)
    {
        PartyMemberInfo info = new() { ID = dwJID, Name = name, RefObjID = 1907, Level = byLevel, PartyType = byPartyType };
        info.Write(msg, PartyMemberFields.ID | PartyMemberFields.Name | PartyMemberFields.Level | PartyMemberFields.PartyType);
    }

    private static Msg PartyRequest(byte bySubType, uint dwSession = 77) =>
        new Msg(PartyOpcodes.Request) { SessionId = dwSession }.WriteByte(bySubType);

    // ---------------------------------------------------------------------------------------------

    /// <summary>The message builders and readers of the three subsystems.</summary>
    public static void MessageBuilders()
    {
        Check(PartyMessages.Notify(8).Opcode == 0x3864 && PartyMessages.Reply(1).Opcode == 0xB866, "party opcodes");
        Check(Hex(PartyMessages.MatchJoinResult(0x11223344, 2, 0x2C0F)) == "11" + "44332211" + "02" + "0F2C", "0x3864 subtype 17");
        Check(Hex(PartyMessages.Disbanded(5, PartyResults.Disbanded)) == "01" + "05000000" + "0B2C", "0x3864 subtype 1");
        Check(Hex(PartyMessages.MemberLeft(5, 9, 1)) == "03" + "05000000" + "09000000" + "01", "0x3864 subtype 3");
        Check(Hex(PartyMessages.MatchMasterChanged(5, 9, 3)) == "12" + "05000000" + "09000000" + "03000000", "0x3864 subtype 18");
        Check(Hex(PartyMessages.Relay(5, "a", "bc")) == "07" + "05000000" + "010061" + "02006263", "0x3864 subtype 7");
        Check(PartyMessages.MatchExpired(7).Opcode == 0x386F && Hex(PartyMessages.MatchExpired(7)) == "07000000", "0x386F");
        Check(Hex(PartyMessages.ReplyError(4, 0x2C0D)) == "04000000" + "02" + "0D2C", "0xB866 error");
        Check(Hex(PartyMessages.ReplyOk(4, 9)) == "04000000" + "01" + "09000000", "0xB866 ok");

        // PartyMatchJoinRequest_ReadFromMsg: entry, two DWORDs, the setting byte, the member.
        Msg join = new Msg(1).WriteUInt32(12).WriteUInt32(1).WriteUInt32(2).WriteByte(3);
        WriteMember(join, 40, "Joiner", 33, 3);
        PartyInfo info = new();
        PartyMemberFields mask = PartyMessages.ReadMatchJoinRequest(join, info);
        Check(info.PartyID == 12 && info.Dw04 == 1 && info.Dw08 == 2 && info.Setting == 3 && info.Member.ID == 40 &&
              info.Member.Name == "Joiner" && info.Member.Level == 33 && info.Member.PartyType == 3 && join.UnreadSize == 0 &&
              mask == (PartyMemberFields.ID | PartyMemberFields.Name | PartyMemberFields.Level | PartyMemberFields.PartyType),
              "read a matching join");

        Check(MessengerMessages.Notify(1).Opcode == 0x3B07 && MessengerMessages.Reply(1).Opcode == 0xBB06, "messenger opcodes");
        Check(Hex(MessengerMessages.LoggedIn(3)) == "01" + "03000000", "0x3B07 subtype 1");
        Check(Hex(MessengerMessages.FriendAdded(3, 4, "ab", 5)) == "02" + "03000000" + "04000000" + "02006162" + "05000000", "0x3B07 subtype 2");
        Check(Hex(MessengerMessages.FriendRemoved(3, 4)) == "03" + "03000000" + "04000000", "0x3B07 subtype 3");
        Check(Hex(MessengerMessages.FriendStatus(3, 4, 1)) == "04" + "03000000" + "04000000" + "01", "0x3B07 subtype 4");
        Check(Hex(MessengerMessages.FriendRefused(3, "x", 2)) == "05" + "03000000" + "010078" + "02", "0x3B07 subtype 5");
        Check(Hex(MessengerMessages.NewMemo(3, 0x0102030405060708, "s", 9, "t", 0x0A0B0C0D)) ==
              "08" + "03000000" + "0807060504030201" + "010073" + "09000000" + "010074" + "0D0C0B0A", "0x3B07 subtype 8");
        Check(Hex(MessengerMessages.MemoFailed()) == "10", "0x3B07 subtype 16");

        Check(VoteMessages.Notify(1).Opcode == 0x3908, "vote opcode");
        Check(Hex(VoteMessages.BallotCast(6, 7, 1)) == "02" + "06000000" + "07000000" + "01", "0x3908 subtype 2");
        Check(Hex(VoteMessages.Result(6, 1, 9)) == "03" + "06000000" + "01" + "09000000", "0x3908 subtype 3 decided");
        Check(Hex(VoteMessages.Result(6, 2, 9)) == "03" + "06000000" + "02", "0x3908 subtype 3 expired");
        Check(Hex(VoteMessages.Progress(6, 1000)) == "05" + "06000000" + "E8030000", "0x3908 subtype 5");
    }

    /// <summary>The SQL texts and parameters of the messenger.</summary>
    public static void SqlTexts()
    {
        Check(MessengerSql.WhereCharID(5) == "WHERE CharID = 5", "friend select");
        Check(MessengerSql.WhereCharAndFriend(5, 6) == "WHERE CharID = 5 and FriendCharID = 6", "friend row select");
        Check(MessengerSql.FriendAdd(5, "Me", 6, "You") == "{?=CALL _Friend_Add (5,'Me',6,'You')}", "_Friend_Add");
        Check(MessengerSql.FriendRemove(5, 6) == "{?=CALL _Friend_Remove (5,6)}", "_Friend_Remove");
        Check(MessengerSql.MemoAdd == "{?=CALL _Memo_Add (?, ?, ?, ?)}", "_Memo_Add");
        List<DBParam> parameters = MessengerSql.MemoAddParams("To", "From", new string('x', 1200));
        Check(parameters.Count == 5 && parameters[0].Type == DBParamType.Integer && parameters[0].IOType == DBParamIO.Output &&
              parameters[1].Text == "To" && parameters[1].CbValue == 2 && parameters[2].Text == "From" && parameters[2].CbValue == 4 &&
              parameters[3].CbValue == 0x3E8 && parameters[3].Type == DBParamType.VarChar &&
              parameters[4].Type == DBParamType.Integer && parameters[4].Value == 20 && parameters[4].IOType == DBParamIO.Input,
              "_Memo_Add parameters");
    }

    /// <summary>Party types, creation, joining, leaving and disbanding.</summary>
    public static void Parties()
    {
        Check(Party.IsCompatibleType(1, 3) && Party.IsCompatibleType(3, 1) && Party.IsCompatibleType(2, 2) && !Party.IsCompatibleType(2, 4) &&
              Party.IsCompatibleType(4, 4) && !Party.IsCompatibleType(0, 0) && !Party.IsCompatibleType(1, 2), "compatible types");
        Check(PartyMatch.IsJoinAllowed(1, 2) && !PartyMatch.IsJoinAllowed(1, 3) && PartyMatch.IsJoinAllowed(2, 3) &&
              PartyMatch.IsJoinAllowed(4, 1) && !PartyMatch.IsJoinAllowed(4, 2), "join allowed");

        using SocialScope scope = new();
        User a = scope.AddUser(10, 100, "Alpha", 501);
        User b = scope.AddUser(11, 101, "Bravo", 502);
        User c = scope.AddUser(12, 102, "Charlie", 503);
        User d = scope.AddUser(13, 103, "Delta", 504, 2);

        // Create: {request, type, master, invitee}.
        Msg create = PartyRequest(PartyRequestTypes.Create).WriteUInt32(7).WriteByte(1);
        WriteMember(create, 10, "Alpha", 50, 1);
        WriteMember(create, 11, "Bravo", 51, 3);
        scope.Parties.OnPartyRequest(create);
        Check(scope.Sent.Count == 2 && scope.Sent[0].Session == 77 && Hex(scope.Sent[0].Msg) == "07000000" + "01" + "01000000", "create answer");
        Party party = scope.Parties.FindParty(1)!;
        Check(party.MasterJID == 10 && party.Members.Count == 2 && a.PartyMember.PartyID == 1 && b.PartyMember.PartyID == 1 &&
              a.PartyMember.Level == 50, "created party");
        byte[] created = Payload(scope.Sent[1].Msg);
        Check(scope.Sent[1].Msg.Opcode == 0x3864 && created[0] == 8 && BitConverter.ToUInt32(created, 1) == 1 && created[9] == 1 && created[10] == 2,
              "0x3864 subtype 8");

        // A user in a party cannot create another one.
        create = PartyRequest(PartyRequestTypes.Create).WriteUInt32(8).WriteByte(1);
        WriteMember(create, 10, "Alpha", 50, 1);
        WriteMember(create, 12, "Charlie", 51, 1);
        scope.Parties.OnPartyRequest(create);
        Check(Hex(scope.Last.Msg) == "08000000" + "02" + "092C", "already in a party");

        // Join: {request, party, member}; a type 2 user is refused.
        Msg join = PartyRequest(PartyRequestTypes.Join).WriteUInt32(9).WriteUInt32(1);
        WriteMember(join, 13, "Delta", 20, 2);
        scope.Parties.OnPartyRequest(join);
        Check(Hex(scope.Last.Msg) == "09000000" + "02" + "232C", "incompatible join");
        join = PartyRequest(PartyRequestTypes.Join).WriteUInt32(9).WriteUInt32(1);
        WriteMember(join, 12, "Charlie", 20, 1);
        scope.Sent.Clear();
        scope.Parties.OnPartyRequest(join);
        Check(scope.Sent.Count == 2 && Hex(scope.Sent[0].Msg) == "09000000" + "01" && party.Members.Count == 3 && c.PartyMember.PartyID == 1 &&
              Payload(scope.Sent[1].Msg)[0] == 2, "join");
        join = PartyRequest(PartyRequestTypes.Join).WriteUInt32(9).WriteUInt32(99);
        WriteMember(join, 13, "Delta", 20, 2);
        scope.Parties.OnPartyRequest(join);
        Check(Hex(scope.Last.Msg) == "09000000" + "02" + "0D2C" && join.UnreadSize == 0, "join of no party");

        // Member info 0x3864 subtype 6: {party, JID, member}.
        Msg infoMsg = new Msg(PartyOpcodes.Notify).WriteByte(6).WriteUInt32(1).WriteUInt32(12);
        new PartyMemberInfo { Level = 77 }.Write(infoMsg, PartyMemberFields.Level);
        scope.Parties.OnPartyNotify(infoMsg);
        Check(c.PartyMember.Level == 77 && Hex(scope.Last.Msg) == "06" + "01000000" + "0C000000" + "02" + "4D", "member info");

        // The master leaves a party of three: 0x3864 subtype 3, Bravo becomes master.
        scope.Sent.Clear();
        scope.Parties.OnPartyNotify(new Msg(PartyOpcodes.Notify).WriteByte(3).WriteUInt32(1).WriteUInt32(10).WriteByte(0));
        Check(scope.Sent.Count == 1 && Hex(scope.Sent[0].Msg) == "03" + "01000000" + "0A000000" + "00" && party.MasterJID == 11 &&
              party.Members.Count == 2 && a.PartyMember.PartyID == 0, "leave");

        // A party of two is disbanded.
        scope.Sent.Clear();
        scope.Parties.RemoveMember(1, 12, 1);
        Check(scope.Sent.Count == 1 && Hex(scope.Sent[0].Msg) == "01" + "01000000" + "0B2C" && scope.Parties.FindParty(1) == null &&
              b.PartyMember.PartyID == 0 && c.PartyMember.PartyID == 0, "disband");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    /// <summary>The matching board: register, modify, list pages, expiry, logout.</summary>
    public static void MatchingBoard()
    {
        using SocialScope scope = new();
        PartyManager parties = scope.Parties;
        User a = scope.AddUser(10, 100, "Alpha", 501);

        // Register without party: {request, JID, settings, name}.
        PartyRegData settings = new() { PartyType = 1, Purpose = 2, MinLevel = 10, MaxLevel = 40, Title = "Hunt" };
        Msg register = PartyRequest(PartyRequestTypes.RegisterMatch).WriteUInt32(3).WriteUInt32(10);
        settings.WriteToMsg(register);
        register.WriteString("AlphaMatch");
        parties.OnPartyRequest(register);
        Check(Hex(scope.Last.Msg) == "03000000" + "01" + "01000000" && a.MatchEntryID == 1 && a.MatchName == "AlphaMatch", "register");
        PartyRegData entry = parties.FindMatchEntry(1)!;
        Check(entry.RegTime == scope.Now && entry.MasterJID == 10 && entry.Party == null && parties.MatchListPages.Count == 1 &&
              parties.MatchListPages[0].Count == 1, "registered entry");

        // A second registration answers 0x2C1B.
        register = PartyRequest(PartyRequestTypes.RegisterMatch).WriteUInt32(4).WriteUInt32(10);
        settings.WriteToMsg(register);
        register.WriteString("x");
        parties.OnPartyRequest(register);
        Check(Hex(scope.Last.Msg) == "04000000" + "02" + "1B2C" && register.UnreadSize == 0, "entry exists");

        // Modify: another party type gives 5.
        Msg modify = PartyRequest(PartyRequestTypes.ModifyMatch).WriteUInt32(5).WriteUInt32(10);
        new PartyRegData { ID = 1, PartyType = 2, Purpose = 2 }.WriteToMsg(modify);
        parties.OnPartyRequest(modify);
        Check(Hex(scope.Last.Msg) == "05000000" + "02" + "0500", "modify type");
        scope.Now += 30;
        modify = PartyRequest(PartyRequestTypes.ModifyMatch).WriteUInt32(5).WriteUInt32(10);
        new PartyRegData { ID = 1, PartyType = 1, Purpose = 2, MinLevel = 1, MaxLevel = 99, Title = "New" }.WriteToMsg(modify);
        parties.OnPartyRequest(modify);
        Check(Hex(scope.Last.Msg) == "05000000" + "01" + "01000000" && entry.Title == "New" && entry.RegTime == scope.Now, "modify");

        // The list: {request, 1, pages, page, count, own entry, the page}.
        parties.OnPartyRequest(PartyRequest(PartyRequestTypes.MatchList).WriteUInt32(6).WriteUInt32(10).WriteByte(0));
        Msg own = new();
        entry.WriteToMsg(own, scope.Services.Users);
        string ownHex = Hex(own);
        Check(ownHex == "01000000" + Convert.ToHexString(BitConverter.GetBytes(scope.Now)) + "0A00" + Convert.ToHexString("AlphaMatch"u8) + "00" + "01" + "01" + "02" + "01" + "63" + "0300" + Convert.ToHexString("New"u8),
              "entry layout (purpose 2 shows the matching name)");
        Check(Hex(scope.Last.Msg) == "06000000" + "01" + "01" + "00" + "02" + ownHex + ownHex, "list with own entry");

        // 24 more users: 25 entries make two pages (23 + 2).
        for (uint i = 0; i < 24; ++i)
        {
            User u = scope.AddUser(100 + i, 1000 + i, "U" + i, 600);
            Check(parties.AddMatchEntry(out _, new PartyRegData { PartyType = 4, Purpose = 0 }, u, "") == PartyResults.Ok, "add entry");
        }
        parties.RebuildMatchListCache();
        Check(parties.MatchListPages.Count == 2 && parties.MatchListPages[0].Count == 23 && parties.MatchListPages[1].Count == 2, "pages");
        User outsider = scope.AddUser(300, 3000, "Out", 700);
        parties.OnPartyRequest(PartyRequest(PartyRequestTypes.MatchList).WriteUInt32(8).WriteUInt32(300).WriteByte(5));
        Check(Payload(scope.Last.Msg)[5] == 2 && Payload(scope.Last.Msg)[6] == 0 && Payload(scope.Last.Msg)[7] == 23, "page past the end shows page 0");

        // A stale entry (its master points elsewhere) is dropped by the rebuild.
        User u0 = scope.Services.Users.FindUserByJID(100)!;
        u0.MatchEntryID = 0;
        parties.RebuildMatchListCache();
        Check(parties.MatchEntries.Count == 24 && parties.MatchListPages[0].Count == 23 && parties.MatchListPages[1].Count == 1, "stale entry");

        // Expiry: more than 60 whole minutes; a pending entry stays.
        Check(!PartyManager.IsMatchEntryExpired(entry, entry.RegTime + 3659) && PartyManager.IsMatchEntryExpired(entry, entry.RegTime + 3660),
              "expiry minutes");
        parties.FindMatchEntry(3)!.JoinPending = true;
        scope.Sent.Clear();
        scope.Now += 3660;
        parties.ExpireMatchEntries();
        Check(parties.MatchEntries.Count == 1 && parties.FindMatchEntry(3) != null && a.MatchEntryID == 0 &&
              scope.Sent.Count == 23 && scope.Sent[0].Msg.Opcode == 0x386F && scope.Sent[0].Session == 501, "expired entries");

        // Delete and logout.
        User u1 = scope.Services.Users.FindUserByJID(101)!;
        parties.OnPartyRequest(PartyRequest(PartyRequestTypes.DeleteMatch).WriteUInt32(9).WriteUInt32(100).WriteUInt32(3));
        Check(Hex(scope.Last.Msg) == "09000000" + "02" + "1D2C", "delete of another's entry");
        parties.OnCharLogout(u1, 3);
        Check(parties.MatchEntries.Count == 0 && u1.MatchEntryID == 0 && parties.MatchListPages.Count == 0, "logout");
        parties.OnPartyRequest(PartyRequest(PartyRequestTypes.MatchList).WriteUInt32(8).WriteUInt32(300).WriteByte(0));
        Check(Hex(scope.Last.Msg) == "08000000" + "01000000", "empty list");
        Check(outsider.MatchEntryID == 0 && scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    /// <summary>The matching join transaction (0x706D) and its answers.</summary>
    public static void MatchJoin()
    {
        using SocialScope scope = new();
        PartyManager parties = scope.Parties;
        User master = scope.AddUser(10, 100, "Alpha", 501);
        User joiner = scope.AddUser(11, 101, "Bravo", 502);
        Check(parties.AddMatchEntry(out uint dwEntryID, new PartyRegData { PartyType = 1, Purpose = 2, MinLevel = 10, MaxLevel = 40 }, master, "AM") ==
              PartyResults.Ok, "entry");

        static Msg JoinRequest(uint dwEntryID, byte bySetting, byte byLevel)
        {
            Msg msg = new Msg(1).WriteUInt32(dwEntryID).WriteUInt32(0).WriteUInt32(0).WriteByte(bySetting);
            WriteMember(msg, 11, "Bravo", byLevel, bySetting);
            return msg;
        }

        Check(parties.OnPartyMatchJoinRequest(11, PartyOpcodes.MatchJoinReq, JoinRequest(dwEntryID, 1, 50)) == PartyResults.Level, "level");
        Check(parties.OnPartyMatchJoinRequest(11, PartyOpcodes.MatchJoinReq, JoinRequest(dwEntryID, 2, 20)) == PartyResults.Type, "purpose");
        Check(parties.OnPartyMatchJoinRequest(11, PartyOpcodes.MatchJoinReq, JoinRequest(99, 1, 20)) == PartyResults.NoMatchEntry, "no entry");
        Check(parties.OnPartyMatchJoinRequest(99, PartyOpcodes.MatchJoinReq, JoinRequest(dwEntryID, 1, 20)) == PartyResults.Failed, "no requester");
        Check(parties.OnPartyMatchJoinRequest(11, PartyOpcodes.MatchJoinReq, JoinRequest(dwEntryID, 1, 20)) == PartyResults.Ok, "started");
        PartyRegData entry = parties.FindMatchEntry(dwEntryID)!;
        Check(entry.JoinPending, "pending");
        Check(parties.OnPartyMatchJoinRequest(11, PartyOpcodes.MatchJoinReq, JoinRequest(dwEntryID, 1, 20)) == PartyResults.JoinPending, "pending twice");
        PartyJob job = (PartyJob)scope.Services.Transactions.Jobs.Values.First();
        Check(job.TargetJID == 10 && job.TargetSessionID == 501 && job.Timeout == 15.0f && job.Info.PartyID == dwEntryID, "job");

        // A refusal: the requester learns it.
        scope.Sent.Clear();
        parties.OnPartyMatchJoinAnswer(job, 0);
        Check(!entry.JoinPending && scope.Sent.Count == 1 && scope.Sent[0].Session == 502 && Hex(scope.Sent[0].Msg) == "11" + "0B000000" + "01" + "0000",
              "refusal");

        // An acceptance without party creates one of the two (subtype 15).
        job.Master.CopyFrom(master.PartyMember);
        scope.Sent.Clear();
        parties.OnPartyMatchJoinAnswer(job, 1);
        Party party = parties.FindParty(master.PartyMember.PartyID)!;
        Check(party.Members.Count == 2 && entry.Party == party && entry.PartyID == party.ID && joiner.PartyMember.PartyID == party.ID &&
              joiner.PartyMember.Level == 20, "created by the join");
        Check(scope.Sent.Count == 3 && Hex(scope.Sent[0].Msg) == "11" + "0B000000" + "01" + "0100" && scope.Sent[1].Session == 501 &&
              Payload(scope.Sent[2].Msg)[0] == 15, "join results");

        // The summon 0x7D1B: only the master; the other members are the participants.
        Msg summon = new Msg(1).WriteUInt32(0x00020001).WriteSingle(20.0f);
        Check(parties.OnPartyMatchJoinRequest(11, PartyOpcodes.MatchInviteReq, summon) == PartyResults.NoMaster, "summon of a member");
        summon = new Msg(1).WriteUInt32(0x00020001).WriteSingle(20.0f);
        Check(parties.OnPartyMatchJoinRequest(10, PartyOpcodes.MatchInviteReq, summon) == PartyResults.Ok, "summon");
        PartyJob summonJob = (PartyJob)scope.Services.Transactions.Jobs.Values.First(j => j.Opcode == PartyOpcodes.MatchInviteReq);
        Check(summonJob.Participants.Count == 1 && summonJob.Participants[0] == 11 && summonJob.Summon.WorldLayer == 0x00020001 &&
              summonJob.Timeout == 20.0f, "summon job");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    /// <summary>The messenger: login, friend list, friend requests, removal and memos.</summary>
    public static void Messenger()
    {
        using SocialScope scope = new();
        MessengerManager messenger = scope.Services.Messenger;
        FakeMessengerSql sql = scope.MessengerSql;
        User a = scope.AddUser(10, 100, "Alpha", 501);
        User b = scope.AddUser(11, 101, "Bravo", 502);
        User c = scope.AddUser(12, 102, "Charlie", 503);
        sql.Rows.Add((100, 101, "Bravo", 1907));
        sql.Rows.Add((101, 100, "Alpha", 1907));

        Check(messenger.OnCharLogin(a) && messenger.OnCharLogin(b) && messenger.OnCharLogin(c), "logins");
        Check(!messenger.OnCharLogin(a) && scope.Asserts.Count == 1, "second login asserts");
        scope.Asserts.Clear();
        CharMessenger ma = messenger.FindMessenger(10)!;
        Check(ma.Friends.Count == 1 && ma.Friends[101].State == Friend.StateOffline && sql.Statements.Contains("WHERE CharID = 100"), "loaded friends");

        // The friend list of Bravo: Alpha is online; his first game server tells Alpha.
        scope.Sent.Clear();
        messenger.OnMessengerRequest(new Msg(MessengerOpcodes.Request) { SessionId = 502 }.WriteByte(6).WriteUInt32(11));
        Check(scope.Sent.Count == 2 && Hex(scope.Sent[0].Msg) == "07" + "0B000000" + "01" + "64000000" + "0500" + Convert.ToHexString("Alpha"u8) +
              "73070000" + "00", "friend list");
        Check(scope.Sent[1].Session == 501 && Hex(scope.Sent[1].Msg) == "04" + "0A000000" + "65000000" + "00" && ma.Friends[101].User == b &&
              ma.Friends[101].State == Friend.StateOnline, "online status to the friend");

        // A friend request to Charlie and his acceptance.
        Check(messenger.OnFriendAddRequest(10, MessengerOpcodes.FriendAddReq, new Msg(1).WriteString("Bravo")) == MessengerResults.Already, "already");
        Check(messenger.OnFriendAddRequest(10, MessengerOpcodes.FriendAddReq, new Msg(1).WriteString("Nobody")) == MessengerResults.NotFound, "not found");
        Check(messenger.OnFriendAddRequest(10, MessengerOpcodes.FriendAddReq, new Msg(1).WriteString("Charlie")) == MessengerResults.Ok, "request");
        MessengerJob job = (MessengerJob)scope.Services.Transactions.Jobs.Values.First();
        Check(job.TargetJID == 12 && job.Timeout == 30.0f && job.TargetSessionID == 503, "messenger job");
        sql.Rows.Add((100, 102, "Charlie", 1907));
        sql.Rows.Add((102, 100, "Alpha", 1907));
        scope.Sent.Clear();
        messenger.OnFriendAddAnswer(10, 12, 1);
        Check(sql.Statements.Contains("{?=CALL _Friend_Add (100,'Alpha',102,'Charlie')}") && ma.Friends.Count == 2 &&
              messenger.FindMessenger(12)!.Friends.ContainsKey(100) && ma.Friends[102].State == Friend.StateOnline, "friend added");
        Check(scope.Sent.Count == 2 && scope.Sent[0].Session == 501 &&
              Hex(scope.Sent[0].Msg) == "02" + "0A000000" + "66000000" + "0700" + Convert.ToHexString("Charlie"u8) + "73070000", "friend added notices");

        // A refusal carries the target's name to both.
        scope.Sent.Clear();
        messenger.OnFriendAddAnswer(10, 11, 2);
        Check(scope.Sent.Count == 2 && Hex(scope.Sent[0].Msg) == "05" + "0A000000" + "0500" + Convert.ToHexString("Bravo"u8) + "02" &&
              Hex(scope.Sent[1].Msg) == "05" + "0B000000" + "0500" + Convert.ToHexString("Bravo"u8) + "02", "refusal");

        // _Friend_Add failures.
        sql.Answer = _ => (0, -1002);
        Check(messenger.AddFriend(b, c) == MessengerResults.FullSelf, "-1002");
        sql.Answer = _ => (0, 1);

        // Remove Charlie: _Friend_Remove; Charlie learns it.
        scope.Sent.Clear();
        messenger.OnMessengerRequest(new Msg(MessengerOpcodes.Request) { SessionId = 501 }.WriteByte(2).WriteUInt32(4).WriteUInt32(10).WriteUInt32(102));
        Check(sql.Statements.Contains("{?=CALL _Friend_Remove (100,102)}") && !ma.Friends.ContainsKey(102) &&
              !messenger.FindMessenger(12)!.Friends.ContainsKey(100), "friend removed");
        Check(scope.Sent.Count == 2 && scope.Sent[0].Session == 503 && Hex(scope.Sent[0].Msg) == "03" + "0C000000" + "64000000" &&
              Hex(scope.Sent[1].Msg) == "04000000" + "01", "removal notices");
        messenger.OnMessengerRequest(new Msg(MessengerOpcodes.Request) { SessionId = 501 }.WriteByte(2).WriteUInt32(4).WriteUInt32(10).WriteUInt32(102));
        Check(Hex(scope.Last.Msg) == "04000000" + "02" + "0D64", "remove an unknown friend");

        // A memo: the receiver in the game gets it.
        sql.ParamAnswer = (_, p) => { p[0].Value = 55; return 0; };
        scope.Sent.Clear();
        messenger.OnMessengerRequest(new Msg(MessengerOpcodes.Request) { SessionId = 501 }.WriteByte(3).WriteUInt32(8).WriteUInt32(10)
            .WriteUInt32(1907).WriteString("Bravo").WriteString("hi"));
        Check(scope.Sent.Count == 2 && scope.Sent[0].Session == 502 &&
              Hex(scope.Sent[0].Msg) == "08" + "0B000000" + "3700000000000000" + "0500" + Convert.ToHexString("Alpha"u8) + "73070000" + "02006869" + "78563412" &&
              Hex(scope.Sent[1].Msg) == "08000000" + "01", "memo");

        // A memo to many: -1 for Nobody, -2 for Charlie (each once, in name order).
        sql.ParamAnswer = (_, p) =>
        {
            p[0].Value = p[1].Text switch { "Nobody" => -1, "Charlie" => -2, _ => 56 };
            return 0;
        };
        scope.Sent.Clear();
        messenger.OnMessengerRequest(new Msg(MessengerOpcodes.Request) { SessionId = 501 }.WriteByte(7).WriteUInt32(9).WriteUInt32(10)
            .WriteUInt32(1907).WriteByte(4).WriteString("Nobody").WriteString("Charlie").WriteString("Bravo").WriteString("Nobody").WriteString("x"));
        Check(scope.Sent.Count == 3 && Hex(scope.Sent[0].Msg) == "10" && scope.Sent[0].Session == 503 && Payload(scope.Sent[1].Msg)[0] == 8,
              "memo notices");
        Check(Hex(scope.Sent[2].Msg) == "09000000" + "01" + "02" + "0700" + Convert.ToHexString("Charlie"u8) + "1464" +
              "0600" + Convert.ToHexString("Nobody"u8) + "0D64", "memo to many answer");

        // A failed statement gives 0.
        sql.ParamAnswer = (_, _) => -1;
        messenger.OnMessengerRequest(new Msg(MessengerOpcodes.Request) { SessionId = 501 }.WriteByte(3).WriteUInt32(8).WriteUInt32(10)
            .WriteUInt32(1907).WriteString("Bravo").WriteString("hi"));
        Check(Hex(scope.Last.Msg) == "08000000" + "02" + "0000", "memo statement failed");

        // Logout: Bravo's friends learn he is offline; the messenger goes.
        scope.Sent.Clear();
        Check(!messenger.OnCharLogout(11) && messenger.FindMessenger(11) == null, "logout");
        Check(scope.Sent.Count == 1 && scope.Sent[0].Session == 501 && Hex(scope.Sent[0].Msg) == "04" + "0A000000" + "65000000" + "01" &&
              ma.Friends[101].State == Friend.StateOffline, "offline status");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }

    /// <summary>The guild master votes: creation, ballots, decision, progress and expiry.</summary>
    public static void Votes()
    {
        using SocialScope scope = new();
        VoteManager votes = scope.Services.Votes;

        InstanceGuild record = scope.Services.Db.GetTable(ShardTableSlot.Guild)!.CreateRecord<InstanceGuild>();
        record.ID = 3;
        record.Name = "Guild";
        Guild guild = new(scope.Services) { Record = record };
        for (int i = 0; i < 3; ++i)
        {
            InstanceGuildMember member = scope.Services.Db.GetTable(ShardTableSlot.GuildMember)!.CreateRecord<InstanceGuildMember>();
            member.GuildID = 3;
            member.CharID = 100 + i;
            member.CharName = "M" + i;
            member.MemberClass = i == 0 ? (byte)0 : (byte)10;
            member.ClearAllDirty();
            guild.AddMember(1, member, null);
            if (i == 0)
                guild.MasterRecord = member;
        }
        scope.Services.Guilds.Guilds.Add(3, guild);

        // Ten minutes from the tick; the choices in order.
        Vote vote = votes.CreateVote(3)!;
        Check(vote.ID == 1 && vote.Kind == 0 && vote.StartTick == 5000 && vote.EndTick == 605000 && vote.Winner == 0xFF, "created");
        vote.AddChoice(100);
        vote.AddChoice(101);
        vote.AddChoice(102);
        guild.PushCandidate(vote);
        Msg started = new();
        vote.WriteToMsg(started);
        Check(Hex(started) == "01000000" + "00" + "03000000" + "03" + "64000000" + "65000000" + "66000000", "vote layout");

        // Ballots: a non-candidate and an unknown choice are ignored; one vote of three is 33 %.
        static Msg Ballot(uint dwVoteID, byte byKind, uint dwCharID, byte byChoice) =>
            new Msg(VoteOpcodes.Ballot).WriteByte(2).WriteUInt32(dwVoteID).WriteByte(byKind).WriteUInt32(dwCharID).WriteByte(byChoice);
        votes.OnBallot(Ballot(1, 0, 999, 1));
        votes.OnBallot(Ballot(1, 0, 100, 5));
        votes.OnBallot(Ballot(1, 1, 100, 1));
        Check(scope.Sent.Count == 0, "ignored ballots");
        votes.OnBallot(Ballot(1, 0, 100, 1));
        Check(Hex(scope.Last.Msg) == "02" + "01000000" + "64000000" + "01" && vote.Tally[1] == 1, "ballot");
        // Moving the ballot.
        votes.OnBallot(Ballot(1, 0, 100, 2));
        Check(vote.Tally[1] == 0 && vote.Tally[2] == 1 && vote.Results[100].Choice == 2, "moved ballot");

        // Progress after a minute; nothing before.
        scope.Sent.Clear();
        scope.Tick = 60000;
        votes.Update();
        Check(scope.Sent.Count == 0, "no progress in the first minute");
        scope.Tick = 65001;
        votes.Update();
        Check(Hex(scope.Last.Msg) == "05" + "01000000" + Convert.ToHexString(BitConverter.GetBytes(605000u - 65001u)), "progress");

        // The second ballot for 102 decides (2 of 3 choices = 66 %): Charlie (M2) becomes master.
        scope.Sent.Clear();
        votes.OnBallot(Ballot(1, 0, 101, 2));
        Check(Hex(scope.Sent[0].Msg) == "03" + "01000000" + "01" + "66000000" && votes.Votes.Count == 0 && guild.Candidates.Count == 0, "decided");
        Check(scope.GuildSql.Statements.Contains(GuildSql.DelegateMaster(3, 100, 102)) && scope.Sent.Count == 2 &&
              scope.Sent[1].Msg.Opcode == GuildOpcodes.Notify, "master delegated");

        // Expiry: {3, vote, 2}; the ID returns to the pool.
        Vote expiring = votes.CreateVote(3)!;
        expiring.AddChoice(100);
        guild.PushCandidate(expiring);
        uint dwExpiringID = expiring.ID;
        Check(dwExpiringID == 2, "second ID (a decided vote keeps its ID)");
        scope.Sent.Clear();
        scope.Tick = expiring.EndTick;
        votes.Update();
        Check(scope.Sent.Count == 2 && Hex(scope.Sent[1].Msg) == "03" + "02000000" + "02" && votes.Votes.Count == 0 && guild.Candidates.Count == 0 &&
              !expiring.InUse, "expired");

        // The decision by the share of the choices: 3 of 5 = 60 % decides, 2 of 5 does not.
        Vote five = votes.CreateVote(3)!;
        for (uint i = 0; i < 5; ++i)
            five.AddChoice(100 + i);
        Check(five.CastBallot(100, 0) == 1 && five.CastBallot(101, 0) == 1 && five.Winner == 0xFF, "40 percent");
        Check(five.CastBallot(102, 0) == Vote.ResultDecided && five.Winner == 0, "60 percent");
        Check(five.CastBallot(999, 0) == 2, "a voter who is no choice");
        votes.RemoveVote(five);
        Check(votes.Votes.Count == 0 && !five.InUse, "removed");
        Check(scope.Asserts.Count == 0, "no asserts: " + string.Join("; ", scope.Asserts));
    }
}
