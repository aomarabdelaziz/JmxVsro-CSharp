using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Triggers;
using JmxVsro.GameServer.World;

namespace JmxVsro.Tests;

// Phase 7: the event handlers (CEventHandlers, CGameEventArg), the trigger helpers (signs, types,
// texts, the triggered actor names) and the layer events and notices of the world manager.
internal static partial class GameServerTests
{
    // A handler that answers its result and records what it read.
    private sealed class ResultHandler(int nResult) : GameEventHandler
    {
        public int Calls;
        public object? LastObject;
        public override int Handle(GameEventArg arg)
        {
            ++Calls;
            LastObject = arg.ReadObject();
            return nResult;
        }
    }

    public static void TriggerEvents()
    {
        using DiagScope diag = new();

        // Fire: 2 without a handler; the answers 1 -> 0, 3 -> 3 (the next handler does not run),
        // 4 -> the handler is unlinked and 4; 0 / 2 go on.
        EventHandlers table = new();
        GameEventArg arg = new GameEventArg().WriteObject("who");
        Check(table.Fire(GameEvents.KindBefore, GameEvents.Killed, arg) == 2, "no handler: 2");
        Check(table.IsEventBlocked(null, GameEvents.KindBefore, GameEvents.Killed), "blocked without a handler");
        ResultHandler first = new(2);
        ResultHandler stop = new(3);
        ResultHandler after = new(0);
        table.AddHandler(GameEvents.KindBefore, GameEvents.Killed, first);
        table.AddHandler(GameEvents.KindBefore, GameEvents.Killed, stop);
        table.AddHandler(GameEvents.KindBefore, GameEvents.Killed, after);
        Check(!table.IsEventBlocked(null, GameEvents.KindBefore, GameEvents.Killed) && table.IsEventBlocked(null, GameEvents.KindAfter, GameEvents.Killed), "blocked by kind");
        Check(table.Fire(GameEvents.KindBefore, GameEvents.Killed, arg) == GameEvents.Handled, "3 stops the fire");
        Check(first.Calls == 1 && stop.Calls == 1 && after.Calls == 0 && "who".Equals(first.LastObject) && "who".Equals(stop.LastObject), "rewound for each handler");
        Check(table.Links.Count == 3, "three links");

        EventHandlers once = new();
        ResultHandler unlinking = new(4);
        once.AddHandler(GameEvents.KindAfter, GameEvents.NpcDeath, unlinking);
        Check(once.Fire(GameEvents.KindAfter, GameEvents.NpcDeath, arg) == 4 && !unlinking.Active && once.Links.Count == 0, "4 unlinks");
        Check(once.Fire(GameEvents.KindAfter, GameEvents.NpcDeath, arg) == 0 && unlinking.Calls == 1, "an inactive handler does not run");
        EventHandlers ending = new();
        ending.AddHandler(GameEvents.KindBefore, GameEvents.UseItem, new ResultHandler(1));
        Check(ending.Fire(GameEvents.KindBefore, GameEvents.UseItem, arg) == 0, "1 ends with 0");

        // The global table: a handler there unblocks every table.
        EventHandlers global = new();
        global.AddHandler(GameEvents.KindBefore, GameEvents.SelectObject, new ResultHandler(0));
        Check(!new EventHandlers().IsEventBlocked(global, GameEvents.KindBefore, GameEvents.SelectObject), "global handler unblocks");

        // RemoveHandler switches the handler off; Clear drops everything.
        Check(table.RemoveHandler(after, true) == 0 && !after.Active && table.Links.Count == 2, "removed and unlinked");
        Check(new EventHandlers().RemoveHandler(after, false) == 2, "not in the table: 2");
        table.Clear();
        Check(table.IsEventBlocked(null, GameEvents.KindBefore, GameEvents.Killed), "cleared");

        // The argument: the values in order, the first read locks it; an unwritten argument keeps the default.
        GameEventArg values = new GameEventArg().WriteUInt32(0x00020003).WriteUInt32(77).WriteByte(5);
        Check(values.ReadUInt32(0x00010001) == 0x00020003 && values.Locked && values.ReadUInt32() == 77 && values.ReadByte() == 5, "values in order");
        values.Rewind();
        Check(values.ReadUInt32() == 0x00020003, "rewound");
        int nAsserts = diag.Asserts.Count;
        Check(new GameEventArg().ReadUInt32(0x00010001) == 0x00010001 && diag.Asserts.Count == nAsserts + 1, "unwritten: the default, asserted");
        GameEventArg full = new();
        for (int i = 0; i < GameEventArg.Capacity / 4; ++i)
            full.WriteUInt32((uint)i);
        nAsserts = diag.Asserts.Count;
        full.WriteUInt32(0xFFFFFFFF);
        Check(diag.Asserts.Count == nAsserts + 1, "a write past the capacity asserts (and is dropped)");

        // The signs of the conditions.
        Check(GameTriggerCondition.TestSign("SIGN_LEFT_BIG", 3, 2) && !GameTriggerCondition.TestSign("SIGN_LEFT_BIG", 2, 2), ">");
        Check(GameTriggerCondition.TestSign("SIGN_RIGHT_BIG", 1, 2) && GameTriggerCondition.TestSign("SIGN_EQUAL", 2, 2), "< ==");
        Check(GameTriggerCondition.TestSign("SIGN_NOT_EQUAL", 1, 2) && GameTriggerCondition.TestSign("SIGN_LEFT_BIG_EQUAL", 2, 2)
              && GameTriggerCondition.TestSign("SIGN_RIGHT_BIG_EQUAL", -5, 2), "!= >= <=");
        nAsserts = diag.Asserts.Count;
        Check(!GameTriggerCondition.TestSign("SIGN_left_big", 3, 2) && diag.Asserts.Count == nAsserts + 2, "unknown sign: false, asserted twice (case-sensitive)");

        // The types: the TID bytes as a little-endian DWORD.
        Check(GameTriggerCommon.MakeType(1, 4, 1) == GameTriggerEventTypes.MonsterKill && GameTriggerCommon.MakeType(1, 1, 2) == GameTriggerEventTypes.WorldEntrance, "event types");
        Check(GameTriggerCommon.IsType(0x30201, 1, 2, 3) && !GameTriggerCommon.IsType(0x30201, 1, 2, 4), "IsType");
        Check(GameTriggerEventTypes.MakeWorldLayer(2, 5) == 0x00050002, "world / layer");

        // The C runtime texts of the parameters.
        Check(TriggerText.Atol(" 12abc") == 12 && TriggerText.Atol("-7") == -7 && TriggerText.Atol("x") == 0 && TriggerText.Atol("99999999999") == int.MaxValue, "atol");
        Check(TriggerText.Atof("1.5x") == 1.5 && TriggerText.Atof("  -2e1") == -20.0 && TriggerText.Atof("") == 0.0, "atof");

        // The actor names (djb2, 64-bit, signed chars) and the target modes.
        ulong nHash = 5381;
        foreach (char c in "WaveSpawner")
            nHash = nHash * 33 + c;
        Check(TriggeredActorManager.HashName("WaveSpawner") == nHash && TriggeredActorManager.HashName("") == 5381, "djb2");
        Check(GameWorldManager.ToTargetMode("TARGET_PLAYER_ALL") == 1 && GameWorldManager.ToTargetMode("TARGET_PLAYER_EVENT_USER") == 4, "target modes");
        nAsserts = diag.Asserts.Count;
        Check(GameWorldManager.ToTargetMode("TARGET_NONE") == 0 && diag.Asserts.Count == nAsserts + 1, "unknown target asserted");

        // A world manager without worlds: no notice, no trigger.
        GameWorldManager worlds = new();
        Check(worlds.SendNoticeToUsers(0x00010001, 0, "x", 1, 1) == 0 && !worlds.RunTriggerByCodeName("T", 0x00010001, 0), "no world");
        worlds.FireTriggerEvent(0x00010001, GameTriggerEventTypes.MonsterKill, new GameEventArg().WriteUInt32(1));

        TriggerEventsLocal();
    }

    // The layer of a player (local map data): the notices to the users, the layer update event and the object events.
    private static void TriggerEventsLocal()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, _, _) = MessengerGame(() => 1000);
        Check(game.Worlds.Game == game, "the game of the manager");
        var (player, _, client) = EnterLocalPlayer(game, 920, "Trigger", 1000f);
        GameWorldLayer layer = game.Worlds.FindWorld(1)!.GetLayer(1)!;
        Check(layer.Users.ContainsKey(player.JID), "the player is a user of the layer");
        client.Sent.Clear();

        // The notice 0x300C {0x0C1C, type, text} to all users; a mode 4 ID not in the layer: 1, nothing.
        Check(game.Worlds.SendNoticeToUsers(0x00010001, 0, "Hi", 1, 2) == 1, "notice to all");
        var notices = client.Sent.Where(s => s.Msg.Opcode == AgentMulticast.MsgSingleClient).Select(s => ClientMsg(s.Msg)).Where(m => m.Opcode == 0x300C).ToList();
        Check(notices.Count == 1 && Convert.ToHexString(notices[0].Payload) == "1C0C" + "02" + "0200" + "4869", "0x300C {0x0C1C, 2, \"Hi\"}");
        client.Sent.Clear();
        Check(game.Worlds.SendNoticeToUsers(0x00010001, 12345, "Hi", 4, 2) == 1 && client.Sent.Count == 0, "mode 4, unknown ID");
        Check(game.Worlds.SendNoticeToUsers(0x00010009, 0, "Hi", 1, 2) == 0, "unknown layer");

        // The layer update fires event 19 of kinds 0 and 2 with the first user.
        ResultHandler before = new(0);
        ResultHandler afterUpdate = new(0);
        layer.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.LayerUpdate, before);
        layer.EventHandlers.AddHandler(GameEvents.KindAfter, GameEvents.LayerUpdate, afterUpdate);
        game.Worlds.Update();
        Check(before.Calls == 1 && afterUpdate.Calls == 1 && before.LastObject == player, "layer update events");
        Check(player.WorldLayerEventHandlers == layer.EventHandlers, "the layer's handlers of the player");

        // An object event: blocked without a handler (2); a kind 0 handler of the player takes it.
        Check(player.IsEventBlocked(GameEvents.KindBefore, GameEvents.Resurrect) && player.FireObjectEvent(GameEvents.KindBefore, GameEvents.Resurrect) == 2, "blocked");
        ResultHandler resurrect = new(3);
        player.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Resurrect, resurrect);
        Check(player.FireObjectEvent(GameEvents.KindBefore, GameEvents.Resurrect) == 3 && resurrect.LastObject == player, "handled with the player");
        game.Worlds.GlobalEventHandlers.AddHandler(GameEvents.KindAfter, GameEvents.Resurrect, new ResultHandler(0));
        Check(!player.IsEventBlocked(GameEvents.KindAfter, GameEvents.Resurrect), "the global table unblocks the player's event");
    }
}
