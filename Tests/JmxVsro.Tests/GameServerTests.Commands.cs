using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.Tests;

// Phase 2 part 3 step (a): the message filter, the handler tables and the pump of a player's
// client packets.
internal static partial class GameServerTests
{
    // A player's state for the filter: alive, standing, in the world, with the bytes given.
    private static FilterState Alive(byte byMotion = 0, byte byTrade = 0, byte byTeleport = 0, byte byWorld = 1, byte byLife = 1) =>
        new(byLife, byMotion, 0, false, false, false, true, byTrade, 0, byTeleport, byWorld, 0, 0);

    public static void MessageFilterRules()
    {
        using DiagScope diag = new();
        MessageFilter filter = MessageFilter.Default;
        Check(filter.Pass(0x7021, Alive()) && filter.Pass(0x7025, Alive()), "alive and standing: move and chat pass");
        Check(!filter.Pass(0x7021, Alive(byLife: 0)) && !filter.Pass(0x7025, Alive(byLife: 3)), "before the spawn and leaving: nothing passes");
        Check(filter.Pass(0x7025, Alive(byLife: 2)) && filter.Pass(0x7005, Alive(byLife: 2)) && !filter.Pass(0x7021, Alive(byLife: 2)), "dead: only the listed (chat, logout)");
        Check(!filter.Pass(0x7021, Alive(byMotion: 4)) && filter.Pass(0x7025, Alive(byMotion: 4)), "sitting: no move, chat");
        Check(!filter.Pass(0x7021, Alive(byMotion: 13)), "motion 13: an empty pass list refuses everything");
        Check(filter.Pass(0x704B, Alive(byTrade: 5)) && !filter.Pass(0x7021, Alive(byTrade: 5)), "talking to an NPC: only the listed");
        Check(filter.Pass(0x7006, Alive(byWorld: 4)) && !filter.Pass(0x7005, Alive(byWorld: 4)) && !filter.Pass(0x7021, Alive(byWorld: 4)), "logging out: cancel, chat, items");
        Check(filter.Pass(0x705B, Alive(byTeleport: 1)) && !filter.Pass(0x7021, Alive(byTeleport: 1)), "teleporting: cancel passes, move not");
        Check(!filter.Pass(0x7021, Alive() with { Frozen = true }) && filter.Pass(0x7025, Alive() with { Frozen = true }), "frozen: the pass list of value 10");
        Check(filter.Pass(0x7021, Alive(byTrade: 4) with { IsPlayer = false }), "not a player: the player bytes are not read");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
        Check(filter.Pass(0x7021, Alive(byWorld: 9)) && diag.Asserts.SequenceEqual(["CGMsgFilterEntry::Check: entry 12 value 9"]), "a value outside the table asserts and passes");
    }

    public static void CommandTableDispatch()
    {
        using DiagScope diag = new();
        Game game = CharDataServices(CharDataRefData()).Game;
        PlayerCharacter player = new(9, new InstancePC());
        List<string> calls = [];
        PlayerCommandTable table = new();
        table.RegisterCharacter(0x7021, (_, _, m) => { calls.Add("char " + m.Opcode.ToString("X4")); m.SkipRemaining(); });
        table.RegisterPlayer(0x7005, (_, _, _) => calls.Add("player 7005"));
        table.RegisterCharacter(0x7005, (_, _, _) => calls.Add("char 7005"));
        bool Send(ushort wOpcode) => table.Dispatch(game, player, new Msg(wOpcode));

        Check(Send(0x7005) && calls.SequenceEqual(["player 7005"]), "the player's table first");
        Check(Send(0x3021) && calls.Last() == "char 3021", "the slot is the low 11 bits");
        Check(!Send(0x7821) && !Send(0x7099) && calls.Count == 2, "bit 0x800 and an empty slot are unhandled");
        table.RegisterPlayer(0x7005, (_, _, _) => { });
        Check(diag.Asserts.SequenceEqual(["RegisterPCMsgHandler: 0x7005 twice"]), "a slot taken twice asserts");
        diag.Asserts.Clear();
        Check(table.Replace(0x7021, (_, _, _) => calls.Add("replaced")) && Send(0x7021) && calls.Last() == "replaced" && !table.Replace(0x7099, (_, _, _) => { }), "replace");

        // The default table: every opcode of the original, the pending ones skip and log once.
        PlayerCommandTable defaults = PlayerCommands.CreateDefault();
        Check(diag.Asserts.Count == 0, "the default table has no duplicates: " + string.Join(" | ", diag.Asserts));
        Check(defaults.Find(0x7021) != null && defaults.Find(0x7158) != null && defaults.Find(0x70D4) != null && defaults.Find(0x7099) == null, "char, player, quest, none");

        // A feature not ported yet: its packets are skipped and logged once.
        PlayerCommandTable later = new();
        later.RegisterPlayer(0x7099, later.Pending("a later feature"));
        Msg pending = new(0x7099);
        pending.WriteUInt32(5);
        pending.ReadPos = Msg.HeaderSize;
        Check(later.Dispatch(game, player, pending) && pending.UnreadSize == 0, "a pending packet is skipped");
        later.Dispatch(game, player, new Msg(0x7099));
        Check(diag.Logs.SequenceEqual(["Not ported yet: 0x7099 (a later feature)"]), "logged once: " + string.Join(" | ", diag.Logs));
    }

    public static void PlayerCommandPump()
    {
        using DiagScope diag = new();
        Game game = CharDataServices(CharDataRefData()).Game;
        PlayerCharacter player = game.CreatePlayer(805, FullCharData())!;
        RecordingLink link = new();
        CommandSource source = new(player, UserInfo(805, 77), 0);
        player.AttachCommandSource(source, link);
        void Push(ushort wOpcode, params byte[] payload)
        {
            Msg msg = new(wOpcode);
            msg.WriteBytes(payload);
            msg.ReadPos = Msg.HeaderSize;
            msg.Retained = true;                                // as the dispatcher queues it
            source.Push(msg);
        }
        (ushort Opcode, byte[] Payload) Last() { var m = ClientMsg(link.Sent.Last().Msg); return (m.Opcode, m.Payload); }

        // Not spawned (life state 0): the filter refuses; the packet goes to OnCmd.
        Push(0x7034, 1, 2, 3);
        game.PumpCommands(player);
        Check(Last().Opcode == 0xB034 && Last().Payload.SequenceEqual(Bytes((byte)2, (ushort)0x181D)) && source.Count == 0, "refused: 0xB034 {2, 0x181D}");

        // Alive in the world: the client configuration changes its quick slot (dirty group 2).
        player.SetLifeState(1);
        player.WorldState = PlayerWorldState.InWorld;
        InstanceClientConfig slot1 = player.ClientConfig.QuickSlots[1].Record;
        slot1.ClearAllDirty();
        Push(0x7158, Concat(Bytes((byte)1, (byte)1, (byte)2), Bytes(0x1234u)));
        game.PumpCommands(player);
        Check(player.ClientConfig.QuickSlots[1].SlotType == 2 && slot1.Data == 0x1234 && (slot1.Dirty & (1UL << 2)) != 0, "quick slot 1 set and dirty");
        Push(0x7158, Concat(Bytes((byte)2, (ushort)1, (ushort)2, (ushort)3), Bytes((byte)4)));
        game.PumpCommands(player);
        Check(player.ClientConfig.WordOptions.SequenceEqual(new ushort[] { 1, 2, 3 }) && player.ClientConfig.ByteOption == 4, "the options");
        Push(0x7158, 1, 9, 1, 0, 0, 0, 0);
        game.PumpCommands(player);
        Check(diag.Logs.SequenceEqual(["Invalid QuickSlot Seq Requested!! Num[9] QuickSlotSize[2]"]), "a slot past the slots: " + string.Join(" | ", diag.Logs));
        diag.Logs.Clear();
        Push(0x7158, 0, 6);
        game.PumpCommands(player);
        Check(player.ClientConfig.Value == 6 && player.ClientConfig.QuickSlots.All(q => q.SlotType == 0 && q.Data == 0) && player.ClientConfig.ByteOption == 0, "reset");

        // A database job holds the player: packets go to OnCmd.
        player.SetAsyncQueryPending(1);
        Push(0x7046, 1, 0, 0, 0);
        game.PumpCommands(player);
        Check(Last().Opcode == 0xB046 && Last().Payload.SequenceEqual(Bytes((byte)2, (ushort)0x1C0B)), "held: 0xB046 {2, 0x1C0B}");
        Push(0x70C5, Concat(Bytes(7u, (byte)8), Bytes(99u)));
        game.PumpCommands(player);
        Check(Last().Opcode == 0xB0C5 && Last().Payload.SequenceEqual(Concat(Bytes((byte)2, (byte)8, (ushort)0x4414), Bytes(7u, 99u))), "held: 0x70C5 kind 8");
        player.SetAsyncQueryPending(0);

        // An unhandled packet: logged, the player dies (3) and is cut off.
        Check(diag.Logs.Count == 0 && diag.Asserts.Count == 0, "nothing logged so far: " + string.Join(" | ", diag.Logs.Concat(diag.Asserts)));
        Push(0x7099, 1, 2);
        Push(0x7158, 0, 1);
        game.PumpCommands(player);
        Check(diag.Logs.SequenceEqual(["Unhandled Game SR_MSG: 0x7099 [data size: 2]", $"unknown packet sender detected!!! will be disconnected (char_name: {player.Name})"]),
              "unhandled logged: " + string.Join(" | ", diag.Logs));
        Check(player.LifeState == 3 && player.WorldState == PlayerWorldState.LoggedOut && source.Count == 0 && player.ClientConfig.Value == 1, "cut off; the rest of the queue went to OnCmd (0x7158 resets to 1 there too)");
    }

    public static void PlayerCommandPumpException()
    {
        using DiagScope diag = new();
        Game game = CharDataServices(CharDataRefData()).Game;
        PlayerCharacter player = game.CreatePlayer(806, FullCharData())!;
        CommandSource source = new(player, UserInfo(806, 77), 0);
        player.AttachCommandSource(source, new RecordingLink());
        player.SetLifeState(1);
        player.WorldState = PlayerWorldState.InWorld;
        Msg shortMsg = new(0x7158);
        shortMsg.WriteByte(1).WriteByte(0);                      // the slot type and data are missing
        shortMsg.ReadPos = Msg.HeaderSize;
        source.Push(shortMsg);
        game.PumpCommands(player);
        Check(shortMsg.UnreadSize == 0 && player.LifeState == 3 && player.WorldState == PlayerWorldState.LoggedOut, "a short packet: skipped, the player cut off");
        // Reason 4 stores the logout place and asks for an arena world (Sub5F6C90), which ask the
        // worlds (none are loaded here).
        Check(diag.Asserts.SequenceEqual(["CGameWorldMgr::CanReturnTo 1", "CGameWorldMgr::Sub5F6C90: world 1"]),
              "only the world lookups assert: " + string.Join(" | ", diag.Asserts));
    }
}
