using JmxVsro.AgentServer.Protocol;
using JmxVsro.AgentServer.Tokens;
using JmxVsro.AgentServer.Users;
using JmxVsro.BSNet;

namespace JmxVsro.Tests;

// The AgentServer's tokens, users, traffic filter, client filter and relay helpers (no XTrap4Server.dll).
internal static class AgentServerTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static LoginToken Token(LoginTokenStore store, uint jid, byte securityPrimary = 0) => new()
    {
        TokenId = store.NextId(),
        CreatedAt = store.Clock(),
        ClientIP = 0x0100007F,
        Account = "Player",
        Password = "Secret",
        JID = jid,
        SecurityPrimary = securityPrimary,
        SecurityContent = 3,
        Extra1 = 5,
        Extra2 = 6,
    };

    // IDs from 1, used up by the first attempt (case-sensitive), dropped after 10 s.
    public static void LoginTokens()
    {
        LoginTokenStore tokens = new();
        long now = 1000;
        tokens.Clock = () => now;

        LoginToken first = Token(tokens, 77);
        Check(first.TokenId == 1, "first token ID");
        Check(tokens.Add(first) && !tokens.Add(first), "token added once");
        Check(tokens.TryGetExtras(1, out ushort extra1, out uint extra2) && extra1 == 5 && extra2 == 6, "token extras");
        Check(tokens.Redeem(1, 0x0100007F, "player", "Secret") is null, "account name is case-sensitive");
        Check(!tokens.TryGetExtras(1, out _, out _), "token used up by a failed attempt");

        LoginToken second = Token(tokens, 78);
        tokens.Add(second);
        Check(tokens.Redeem(second.TokenId, 0x0200007F, "Player", "Secret") is null, "other address refused");

        LoginToken third = Token(tokens, 79, securityPrimary: 1);
        tokens.Add(third);
        Check(tokens.Redeem(third.TokenId, 0x0100007F, "Player", "Secret") is { JID: 79, SecurityPrimary: 1 }, "token redeemed");

        // login_ip_check off: another address of the client is accepted, the account still counts.
        LoginToken fourth = Token(tokens, 81);
        tokens.Add(fourth);
        Check(tokens.Redeem(fourth.TokenId, 0x0200007F, "Player", "Secret", checkAddress: false) is { JID: 81 }, "other address accepted without the ip check");
        LoginToken fifth = Token(tokens, 82);
        tokens.Add(fifth);
        Check(tokens.Redeem(fifth.TokenId, 0x0200007F, "Player", "Wrong", checkAddress: false) is null, "the password still counts without the ip check");

        tokens.Add(Token(tokens, 80));
        now += 10000;
        tokens.ExpireOld();
        Check(tokens.Count == 1, "token kept at 10 s");
        now += 1;
        tokens.ExpireOld();
        Check(tokens.Count == 0, "token dropped after 10 s");
    }

    public static void UsersAndTrafficFilter()
    {
        Dictionary<string, string> cfg = new() { ["traffic_filter_activity"] = "SERVICE_ON", ["traffic_filter_packet_count"] = "3" };
        TrafficFilterSettings filter = TrafficFilterSettings.Parse(cfg.GetValueOrDefault);
        Check(filter is { Enabled: true, MaxPackets: 3, PeriodMs: 60000 }, "filter settings");
        Check(!TrafficFilterSettings.Parse(_ => null).Enabled, "off without the key");

        // Checked when the n-th packet arrives.
        AgentUserRegistry users = new(filter with { PeriodMs = 1000 });
        long tick = 0;
        users.Clock = () => tick;
        using AgentUser fast = new() { SessionId = 9, JID = 90, Account = "u" };
        fast.RestartTrafficCount(0);
        Check(users.CheckTraffic(fast) && users.CheckTraffic(fast), "below the packet count");
        tick = 999;
        Check(!users.CheckTraffic(fast), "too many packets in the period");

        AgentUser slow = new() { SessionId = 10, JID = 91, HomeBodyId = 4, TargetBodyId = 4 };
        slow.RestartTrafficCount(0);
        users.CheckTraffic(slow);
        users.CheckTraffic(slow);
        tick = 1000;
        Check(users.CheckTraffic(slow) && slow.PacketCount == 0, "count restarts after the period");

        long version = users.Version;
        Check(users.Register(slow) && !users.Register(slow) && users.FindByJid(91) == slow, "user registered once, found by JID");
        Check(users.Version != version, "version changed");
        AgentUser second = new() { SessionId = 11, JID = 91, HomeBodyId = 4, TargetBodyId = 5 };
        users.Register(second);
        Check(users.UsersOfBody(5).Count == 1 && users.UsersOfBody(4).Count == 2, "users of a body");
        Check(users.Unregister(10) && users.FindByJid(91) == second, "another session of the JID takes the index");
        Check(users.Unregister(11) && users.FindByJid(91) is null && users.Count == 0, "all gone");
    }

    public static void ProtocolRules()
    {
        // The client filter.
        Check(AgentProtocol.IsLoginOpcode(0x6103) && !AgentProtocol.IsLoginOpcode(0x7001), "login opcodes");
        Check(!AgentProtocol.NeedsServerCord(0x7001, false), "client opcode passes");
        Check(AgentProtocol.NeedsServerCord(0x6008, false), "server opcode from a client is refused");
        Check(!AgentProtocol.NeedsServerCord(0x6103, true), "login packet passes");
        Check(AgentProtocol.NeedsServerCord(0x3801, false) && AgentProtocol.NeedsServerCord(0x1801, false), "opcodes with 0x8800 bits are refused");

        // A client that is not logged in, and the character selection.
        Check(AgentProtocol.NeedsUser(0x7001, false) && !AgentProtocol.NeedsUser(0x6103, true)
              && !AgentProtocol.NeedsUser(0x1001, false) && !AgentProtocol.NeedsUser(0x1006, false) && AgentProtocol.NeedsUser(0x1007, false),
              "before the login only login packets and session events");
        Check(AgentProtocol.IsLobbyOpcode(0x7001) && AgentProtocol.IsLobbyOpcode(0x7007) && AgentProtocol.IsLobbyOpcode(0x7450)
              && !AgentProtocol.IsLobbyOpcode(0x7021), "lobby opcodes");

        // 0x220A: data, sessions, WORD n, WORD opcode.
        Msg multi = new(AgentOpcodes.RelayToSessions);
        multi.WriteByte(0xAB).WriteByte(0xCD).WriteUInt32(11).WriteUInt32(12).WriteUInt16(2).WriteUInt16(0x3013);
        Check(AgentProtocol.SplitSessionList(multi, out ushort opcode, out Msg? relay, out uint[] sessions)
              && opcode == 0x3013 && sessions.SequenceEqual(new uint[] { 11, 12 }) && relay!.Opcode == 0x3013
              && relay.PayloadSize == 2 && relay.ReadByte() == 0xAB, "0x220A split");
        Msg shortMulti = new(AgentOpcodes.RelayToSessions);
        shortMulti.WriteUInt16(5).WriteUInt16(0x3013);
        Check(!AgentProtocol.SplitSessionList(shortMulti, out _, out _, out _), "0x220A list longer than the packet");

        // Errors and answers.
        Check(AgentProtocol.FromGlobalManagerError(6) == LoginError.BillingRefused && AgentProtocol.FromGlobalManagerError(2) == LoginError.AccountBlocked
              && AgentProtocol.FromGlobalManagerError(1) == LoginError.Unavailable, "GlobalManager login errors (6, 5, 3)");
        Check((byte)AgentProtocol.FromShardError(2) == 2 && (byte)AgentProtocol.FromShardError(3) == 4
              && (byte)AgentProtocol.FromShardError(9) == 3, "game server login errors (2, 4, 3)");
        Msg move = AgentProtocol.MoveFailure(42, 5);
        Check(move.Opcode == 0xA207 && move.ReadUInt32() == 42 && move.ReadByte() == 2 && move.ReadByte() == 5, "move failure");
        Msg failure = AgentProtocol.LoginFailure(LoginError.TokenMismatch);
        Check(failure.Opcode == 0xA103 && failure.IsEncrypted && failure.ReadByte() == 2 && failure.ReadByte() == 1, "login failure");
    }
}
