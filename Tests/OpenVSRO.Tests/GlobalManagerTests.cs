using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager;
using OpenVSRO.GlobalManager.Punishments;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.GlobalManager.Validation;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.Tests;

internal static class GlobalManagerTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    public static void OptionsAndValidation()
    {
        Dictionary<string, string> cfg = new()
        {
            ["MaxUserForNonePCBangIP"] = "3",
            ["LoginFailureTolerance"] = "2",
            ["IBUVFailureBlockTimeMin"] = "30",
            ["MOTPPunishmentGuide"] = "guide",
        };
        GlobalManagerOptions options = GlobalManagerOptions.Parse(cfg.GetValueOrDefault);
        Check(options.MaxUsersPerAddress == 3 && options.AccountDbConnection is null, "max users, no account DB");
        Check(options.ValidationPolicies[0] is { Tolerance: 2, BlockTimeMinutes: 10, Guide: "LoginPunishmentGuide" }, "login policy");
        Check(options.ValidationPolicies[1] is { Tolerance: 3, BlockTimeMinutes: 30 }, "IBUV policy");
        Check(options.ValidationPolicies[2] is { Guide: "guide", Description: "MOTPPunishmenDescription" }, "MOTP policy");
        Check(GlobalManagerOptions.Parse(_ => null).MaxUsersPerAddress is null, "no limit by default");

        List<string> punished = [];
        ValidationFailureTracker tracker = new(options.ValidationPolicies, (account, _) =>
        {
            punished.Add(account);
            return true;
        });
        Check(tracker.RecordFailure("a", ValidationCheck.Login) == new ValidationFailureResult(false, 1, 2), "first failure counted");
        Check(tracker.RecordFailure("a", ValidationCheck.Login) == new ValidationFailureResult(true, 2, 2), "tolerance reached: punished");
        Check(punished.SequenceEqual(["a"]), "punish called once");
        Check(tracker.RecordFailure("a", ValidationCheck.Login).Failures == 1, "count starts again");
        tracker.Forget("a");
        Check(tracker.RecordFailure("a", ValidationCheck.Login).Failures == 1, "forgotten after a pass");
        Check(tracker.RecordFailure("a", ValidationCheck.IBUV).Failures == 1, "checks counted apart");
        Check(!ValidationFailureTracker.IsKnown(3), "check 3 unknown");
    }

    public static void ContentUsers()
    {
        List<uint> removed = [];
        ContentUserRegistry users = new(maxUsersPerAddress: 2, user => removed.Add(user.JID));
        const uint ip = 0x0100000A;          // 10.0.0.1
        const uint franchiseIp = 0x0200000A; // 10.0.0.2

        long version = users.Version;
        Check(users.Register(User(1, "alice", ip), out ContentUser? alice) == LoginRefusal.None, "first user");
        Check(alice is { AddressKind: AddressKind.Other } && alice.LoginTime != default, "address kind and login time set");
        Check(users.Version != version, "version changed");
        Check(users.Register(User(1, "alice", ip), out _) == LoginRefusal.AlreadyLoggedIn, "same JID refused");
        Check(users.CheckLogin(1, ip) == LoginRefusal.AlreadyLoggedIn, "check: already logged in");
        Check(users.Register(User(2, "bob", ip), out _) == LoginRefusal.None, "second user on the address");
        Check(users.Register(User(3, "carol", ip), out _) == LoginRefusal.AddressFull, "third user refused");
        Check(users.FindByAccount("bob")?.JID == 2 && users.Find(1)?.ID == "alice", "lookups");

        Check(users.Unregister(2) && removed.SequenceEqual([2u]), "unregister calls back");
        Check(!users.Unregister(2), "second unregister is false");
        Check(users.FindByAccount("bob") is null, "account index updated");
        Check(users.Register(User(3, "carol", ip), out _) == LoginRefusal.None, "slot free again");

        users.ApplyFranchiseAddresses([(franchiseIp, 1)]);
        Check(users.Register(User(4, "dave", franchiseIp), out ContentUser? dave) == LoginRefusal.None
              && dave!.AddressKind == AddressKind.Franchise, "franchise address");
        Check(users.Register(User(5, "erin", franchiseIp), out _) == LoginRefusal.AddressFull, "franchise capacity 1");

        ContentUserStatistics stats = users.GetStatistics();
        Check(stats is { Online: 3, Addresses: 2, FranchiseAddresses: 1, VisitedToday: 4, VisitedTotal: 4 }, "statistics");

        Check(users.UnregisterByAgent(7) == 3 && users.Count == 0, "all users of the AgentServer removed");
        Check(users.GetStatistics() is { Online: 0, Addresses: 0 }, "empty addresses dropped (franchise slot kept, unoccupied)");

        users.Register(User(9, "zed", ip), out _);
        users.Register(User(8, "amy", ip), out _);
        MassiveMsg query = new(MassiveMode.Write) { Opcode = 0xB202 };
        users.WriteUserQuery(query, "a*");
        query.BeginRead();
        Check(query.ReadByte() == 1 && query.ReadUInt32() == ip && query.ReadUInt32() == 8, "query: amy matches");
        query.ReadByte();
        Check(GmUtil.ReadMassiveString(query) == "amy", "query: account");
        query.Read(new byte[1 + 2 + 16]);
        Check(query.ReadByte() == 0 && query.UnreadSize == 0, "query: zed does not match, list ends");

        Check(ContentUserRegistry.WildcardMatch("*x*z", "axyyz") && !ContentUserRegistry.WildcardMatch("ab", "abc"), "wildcards");
    }

    private static ContentUser User(uint jid, string account, uint ip) =>
        new() { JID = jid, ID = account, IP = ip, ShardId = 64, AgentBodyId = 7 };

    public static void Punishments()
    {
        List<(uint Jid, byte[] Payload)> sent = [];
        PunishmentManager punishments = new((jid, msg) => sent.Add((jid, msg.UnreadSpan.ToArray())));
        DBTimestamp past = DBTimestamp.FromDateTime(DateTime.Now.AddHours(-1));
        DBTimestamp future = DBTimestamp.FromDateTime(DateTime.Now.AddHours(1));

        Check(!punishments.Add(1, 1, past, future) && !punishments.Add(1, 2, past, future), "types 1 and 2 refused");
        Check(punishments.Add(1, 3, past, future), "type 3 added");
        Check(sent.Count == 1 && sent[0].Payload[0] == 0 && sent[0].Payload[5] == 3, "0x6317 {0, JID, 3, end} sent");

        byte[] block = punishments.GetActiveBlock(1);
        Check(block.Length == PunishmentManager.ActiveBlockSize && block[0] == 1 && block[0x11] == 0, "slot of type 3 active, type 4 not");
        Check(BitConverter.ToUInt16(block, 1) == future.Year, "end year in the block");

        punishments.Add(1, 3, past, future);
        Check(sent.Count == 3 && sent[1].Payload[0] == 1 && sent[2].Payload[0] == 0, "replaced: ended, then started");
        Check(punishments.Count == 1, "still one punishment");

        punishments.Add(2, 4, past, DBTimestamp.FromDateTime(DateTime.Now.AddSeconds(-1)));
        int before = sent.Count;
        punishments.Tick();
        Check(sent.Count == before + 1 && sent[^1].Payload[0] == 1 && sent[^1].Jid == 2, "an expired punishment ends on the tick");
        Check(punishments.Count == 1, "the expired one is removed");

        punishments.Add(3, 5, future, DBTimestamp.FromDateTime(DateTime.Now.AddHours(2)));
        Check(punishments.GetAll().Single(p => p.JID == 3) is { Active: false }, "a future punishment waits");
    }

    public static void SilkQueries()
    {
        string first = OpenVSRO.GlobalManager.Slave.SilkQueries.FirstPurchase(1234);
        string since = OpenVSRO.GlobalManager.Slave.SilkQueries.PurchasesSince(1234);
        Check(first.StartsWith("select", StringComparison.Ordinal) && first.Contains("1234", StringComparison.Ordinal), "first query");
        Check(!first.Contains("%I64d", StringComparison.Ordinal) && !since.Contains("%I64d", StringComparison.Ordinal), "placeholders replaced");
        Check(since.Split("1234").Length - 1 == 4, "four values in the poll query");
    }
}

internal static class GlobalManagerSmcTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    public static void RelayContexts()
    {
        OpenVSRO.GlobalManager.Smc.RelayContextTable table = new();
        uint a = table.Add(new(10, 3, 0x6300));
        uint b = table.Add(new(11, 4));
        Check(a != b && (a & 0xC0000000) == 0xC0000000, "handles are distinct and marked");
        Check(table.Take(a) is { SmcSession: 10, BodyId: 3, Value: 0x6300 }, "take returns the context");
        Check(table.Take(a) is null, "a context is taken once");
        Check(table.Take(7) is null && table.Take(0x1234) is null, "raw contexts (body ID, session) are not handles");
        table.Remove(b);
        Check(table.Count == 0, "removed");
    }

    public static void IPCountryTable()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openvsro-rir-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            string countries = Path.Combine(dir, "countries.txt");
            File.WriteAllLines(countries, ["2", "JP\tJapan", "EG\tEgypt"]);
            string rir = Path.Combine(dir, "rir.txt");
            File.WriteAllLines(rir,
            [
                "# comment",
                "2|apnic|20110101|4|19830613|20110412|+1000",
                "apnic|*|asn|*|1|summary",
                "apnic|*|ipv4|*|3|summary",
                "apnic|*|ipv6|*|0|summary",
                "apnic|JP|asn|173|1|20020801|allocated",
                "apnic|JP|ipv4|1.0.16.0|4096|20110412|allocated",
                "afrinic|EG|ipv4|41.32.0.0|65536|20070101|allocated",
                "apnic|JP|ipv4|1.1.0.0|256|20110412|allocated",
            ]);
            OpenVSRO.GlobalManager.Slave.IPCountryTable table = new();
            Check(table.LoadCountryCodeFile(countries), "country codes loaded");
            Check(table.LoadRIRFile(rir), "RIR file loaded");
            table.CloseFile();
            static uint Ip(byte a, byte b, byte c, byte d) => a | ((uint)b << 8) | ((uint)c << 16) | ((uint)d << 24);
            Check(table.FindCountryCode(Ip(1, 0, 20, 5)) == "JP", "inside a 4096-address block (split into /24s)");
            Check(table.FindCountryCode(Ip(41, 32, 200, 1)) == "EG", "inside a /16");
            Check(table.FindCountryCode(Ip(1, 1, 0, 9)) == "JP", "inside a /24");
            Check(table.FindCountryCode(Ip(8, 8, 8, 8)) == "**", "unknown address");
            Check(table.GetCountryName("EG") == "Egypt" && table.GetCountryName("XX") == "**", "names");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
