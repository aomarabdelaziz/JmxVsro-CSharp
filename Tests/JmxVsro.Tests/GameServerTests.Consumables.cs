using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items.Consumables;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 3, consumables: the item use request 0x704C (CGObjPC::OnUseItemReq), the use framework
// (DoJob), the scrolls that work without later phases, the cool times and the teleport job.
internal static partial class GameServerTests
{
    private const int UseCashRef = 7101, UseNoUseRef = 7102, UseReturnRef = 7103, UseChatRef = 7104, UseResurrectRef = 7105,
        UseThiefRef = 7106, UsePotionRef = 7107, UseQuestRef = 7108, UseGuildPointRef = 7109, UseLevelRef = 7110;

    // A consumable of TypeID 3-3-tid3-tid4 that may be used (CanUse), with Param / Desc pairs.
    private static RefObjItem UseRef(int nID, string codeName, byte btTID3, byte btTID4, byte btCash = 0,
                                     params (int Param, string Desc)[] parameters)
    {
        RefObjItem refItem = NoReqLevels(new RefObjItem
        {
            ID = nID, CodeName128 = codeName, TypeID = RefTypeID.Pack(btCash, 0, 3, 3, btTID3, btTID4), MaxStack = 10,
            Flags = RefObjFlags.CanUse,
        });
        for (int i = 0; i < parameters.Length; ++i)
        {
            refItem.Params[i].Param = parameters[i].Param;
            refItem.Params[i].Desc = parameters[i].Desc;
        }
        return refItem;
    }

    // A use request {slot, TypeID, extra bytes}; encoded as a client sends it unless told otherwise.
    private static Msg UseRequest(byte bySlot, ushort wTypeID, byte[]? extra = null, bool bEncoded = true)
    {
        Msg msg = new(UseItemCommands.MsgUseItemReq, bEncoded);
        msg.WriteByte(bySlot).WriteUInt16(wTypeID);
        if (extra != null)
            msg.WriteBytes(extra);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    public static void PlayerUseItem()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem cash = UseRef(UseCashRef, "ITEM_MALL_TEST_6", 6, 1, btCash: 1);
        cash.CoolTime = 2000;
        cash.CoolTimeID = 0x0201;
        RefObjItem noUse = UseRef(UseNoUseRef, "ITEM_ETC_NO_USE", 6, 1);
        noUse.Flags = RefObjFlags.None;
        RefObjItem potion = UseRef(UsePotionRef, "ITEM_ETC_HP_TEST", 1, 1);
        RefObjItem quest = UseRef(UseQuestRef, "ITEM_QNO_TEST", 9, 1);
        RefObjItem gp = UseRef(UseGuildPointRef, "ITEM_GP_TEST", 6, 1);
        gp.GP = 5;
        RefObjItem level = NoReqLevels(UseRef(UseLevelRef, "ITEM_LEVEL_TEST", 6, 1), new RefObjReqLevel(1, 50));
        var (game, services, db, player, source, client, blocks) = StorageFixture(
            910, "User",
            [(201, UseCashRef, 3, 13), (202, UseCashRef, 1, 14), (203, UseNoUseRef, 2, 15), (204, UsePotionRef, 4, 16),
             (205, UseQuestRef, 1, 17), (206, UseGuildPointRef, 1, 18), (207, UseLevelRef, 1, 19), (0, UseCashRef, 1, 20)],
            cash, noUse, potion, quest, gp, level);
        var rows = CaptureItemRows(services);

        List<(ushort Opcode, byte[] Payload)> Answers()
        {
            var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
            client.Sent.Clear();
            return list;
        }
        byte[] Use(byte bySlot, ushort wTypeID, byte[]? extra = null)
        {
            source.Push(UseRequest(bySlot, wTypeID, extra));
            game.PumpCommands(player);
            var answers = Answers().Where(a => a.Opcode == UseItemCommands.MsgUseItemAck).ToList();
            Check(answers.Count == 1, $"one 0xB04C for slot {bySlot}");
            return answers[0].Payload;
        }
        byte[] Error(ushort wError) => Bytes((byte)2, wError);

        // A cash item of a stack of 3: {1, slot, 2 left, TypeID}, 0x305C to the region, the item log
        // (operation 0x10: the count and the RefObjID), no statement; the cool time runs.
        blocks.Sent.Clear();
        Check(Use(13, cash.TypeID).SequenceEqual(Bytes((byte)1, (byte)13, (ushort)2, cash.TypeID)), "used: answer");
        Check(player.Inventory[13]?.StockCount == 2 && db.Statements.Count == 0, "used: the stack keeps 2, no statement");
        var region = blocks.Sent.Select(m => Multi(m.Msg)).ToList();
        Check(region is [var notice] && notice.Opcode == UseItemCommands.MsgUseItemRegion
              && notice.Payload.SequenceEqual(Bytes(player.GameID, (uint)UseCashRef)), "used: 0x305C {game ID, RefObjID}");
        Check(rows.Count == 1 && rows[0] is { Operation: 0x10, Storage: 0xFF, From: 13, To: 0xFF, Data: 2, RefItemID: (uint)UseCashRef },
              "used: item log operation 0x10: " + (rows.Count > 0 ? rows[0].MakeQuery() : "none"));
        Check(player.CoolTimes.FindItem(UseCashRef) is { Duration: 2000, StartTick: 1000, Group: 1 }
              && player.CoolTimes.FindGroup(2) == player.CoolTimes.FindItem(UseCashRef), "used: the cool time and its groups");

        // The cool time runs (the game's tick stays at 1000): 0x185B.
        Check(Use(13, cash.TypeID).SequenceEqual(Error(UseItemCommands.Error.CoolTime)), "cool time: 0x185B");

        // The last item of a stack: deleted with operation 0x0F (_STRG_DEL_ITEM), its 0xB034 and the
        // item log operation 41; the answer has the count 0.
        player.CoolTimes.Clear();
        rows.Clear();
        source.Push(UseRequest(14, cash.TypeID));
        game.PumpCommands(player);
        var last = Answers();
        Check(last.Any(a => a.Opcode == PlayerCharacter.MsgStorageUpdate && a.Payload.SequenceEqual(Bytes((byte)1, (byte)0x0F, (byte)14, (byte)2))),
              "last item: 0xB034 {1, 0x0F, slot, 2}");
        Check(last.Any(a => a.Opcode == UseItemCommands.MsgUseItemAck && a.Payload.SequenceEqual(Bytes((byte)1, (byte)14, (ushort)0, cash.TypeID))),
              "last item: 0xB04C with the count 0");
        Check(player.Inventory[14] == null && db.Statements.SingleOrDefault() == $"STRG {{?=CALL _STRG_DEL_ITEM (15, 910,14, 0)}}",
              "last item: removed, _STRG_DEL_ITEM: " + string.Join(" | ", db.Statements));
        db.Statements.Clear();
        Check(rows.Count == 2 && rows[0].Operation == 0x10 && rows[1] is { Operation: 41, Storage: 0, From: 14, RefItemID: (uint)UseCashRef }
              && rows[1].Data == ((1u << 16) | 2), "last item: logged (0x10, then 41 {count, By08}): " + string.Join(" | ", rows.Select(r => r.MakeQuery())));

        // The refusals.
        Check(Use(5, cash.TypeID).SequenceEqual(Error(UseItemCommands.Error.Slot)), "equipment slot: 0x1806");
        Check(Use(112, cash.TypeID).SequenceEqual(Error(UseItemCommands.Error.Slot)), "slot 112: 0x1806");
        Check(Use(40, cash.TypeID).SequenceEqual(Error(UseItemCommands.Error.NoItem)), "empty slot: 0x1809");
        Check(Use(15, noUse.TypeID).SequenceEqual(Error(UseItemCommands.Error.CantUse)), "CanUse not set: 0x183E");
        Check(Use(13, noUse.TypeID).SequenceEqual(Error(3)), "another TypeID: 3");
        Check(Use(20, cash.TypeID).SequenceEqual(Error(3)), "no ID64: 3");
        Check(Use(19, level.TypeID).SequenceEqual(Error(0x186C)), "level requirement: 0x186C");
        Check(Use(18, gp.TypeID).SequenceEqual(Error(UseItemCommands.Error.Guild)), "guild point item without a guild: 0x18CB");
        Check(Use(17, quest.TypeID).SequenceEqual(Error(2)) && diag.Logs.Contains("Not ported yet: item use quest use item event (Phase 8)"),
              "quest item no quest takes: 2, noted");
        player.SetStateByte(PlayerStateByte.Stall, 4);
        // (The message filter keeps the request of a stall owner away; the handler refuses it too.)
        UseItemCommands.OnUseItemRequest(game, player, UseRequest(13, cash.TypeID));
        Check(Answers().Single().Payload.SequenceEqual(Error(UseItemCommands.Error.State)), "stall owner: 0x1835");
        player.SetStateByte(PlayerStateByte.Stall, 0);
        player.SetStateByte(PlayerStateByte.AsyncQuery, 1);
        UseItemCommands.OnUseItemRequest(game, player, UseRequest(13, cash.TypeID));
        Check(Answers().Single().Payload.SequenceEqual(Error(2)), "held by a database job: 2");
        player.SetStateByte(PlayerStateByte.AsyncQuery, 0);
        player.SetStateByte(PlayerStateByte.Life, 2);
        UseItemCommands.OnUseItemRequest(game, player, UseRequest(13, cash.TypeID));
        Check(Answers().Single().Payload.SequenceEqual(Error(UseItemCommands.Error.Life)), "dead: 0x1889");
        player.SetStateByte(PlayerStateByte.Life, 1);

        // An effect of a later phase: noted once, not used, answered with DoJob's 0x183E.
        Check(Use(16, potion.TypeID).SequenceEqual(Error(UseItemCommands.Error.CantUse)) && player.Inventory[16]?.StockCount == 4
              && diag.Logs.Contains("Not ported yet: item use HP / MP potion (Phase 4)"), "potion: pending, 0x183E");
        Check(db.Statements.Count == 0, "refusals: no statement");

        // An empty stack: asserted, the count becomes 1, 0x1814 logged and the player disconnected.
        player.Inventory[13]!.Record.Data = 0;
        Check(Use(13, cash.TypeID).SequenceEqual(Error(UseItemCommands.Error.Count)) && player.Inventory[13]!.Record.Data == 1, "empty stack: 0x1814, count 1");
        Check(diag.Logs.Contains("PC::UseItem error occurred!! [error_code: 6164]") && diag.Asserts.Contains("CGObjPC::OnUseItemReq: empty stack"),
              "empty stack: logged and asserted");

        // A request the client did not encode: logged, the player disconnected, the request still runs.
        client.Sent.Clear();
        UseItemCommands.OnUseItemRequest(game, player, UseRequest(15, noUse.TypeID, bEncoded: false));
        Check(diag.Logs.Contains("Not Encoded Item Request (User)"), "not encoded: logged");
    }

    // A player of the storage fixture for the scrolls: TypeID 3-3-3 items in slots 13 ...; this game
    // server runs (the moves go through MovePlayer).
    public static void PlayerUseScrolls()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem back = UseRef(UseReturnRef, "ITEM_ETC_SCROLL_RETURN_TEST", 3, 3, 0, (5000, "xxx"), (0, "xxx"));
        RefObjItem chat = UseRef(UseChatRef, "ITEM_MALL_GLOBAL_CHATTING_TEST", 3, 5, 1);
        RefObjItem resurrect = UseRef(UseResurrectRef, "ITEM_ETC_SCROLL_RESURRECT_TEST", 3, 1, 0, (2, "xxx"), (1, "xxx"), (0, "resurrect"), (0, "xxx"));
        RefObjItem thief = UseRef(UseThiefRef, "ITEM_ETC_SCROLL_THIEF_TEST", 3, 1, 0, (2, "xxx"), (1, "xxx"), (0, "THIEFDEN"), (0, "STORE_THIEF_TEST"));
        var (game, services, _, player, source, client, blocks) = StorageFixture(
            920, "Scroller",
            [(301, UseReturnRef, 5, 13), (302, UseChatRef, 2, 14), (303, UseResurrectRef, 2, 15), (304, UseThiefRef, 2, 16)],
            back, chat, resurrect, thief);
        List<CharLogEntry> charRows = [];
        services.Log.Poster = job =>
        {
            if (job.Entry is CharLogEntry row)
                charRows.Add(row);
            return true;
        };
        List<Msg> relayed = [];
        game.ShardManagerSender = msg => { relayed.Add(msg); return true; };
        game.ServerIndex.Collect([(7, "SR_GameServer")]);
        game.OnGameServerUp(7);

        byte[] Use(byte bySlot, ushort wTypeID, byte[]? extra = null)
        {
            source.Push(UseRequest(bySlot, wTypeID, extra));
            game.PumpCommands(player);
            var answers = client.Sent.Select(s => ClientMsg(s.Msg)).Where(m => m.Opcode == UseItemCommands.MsgUseItemAck).ToList();
            client.Sent.Clear();
            Check(answers.Count == 1, $"one 0xB04C for slot {bySlot}");
            return answers[0].Payload;
        }
        byte[] Ok(byte bySlot, ushort wLeft, ushort wTypeID) => Bytes((byte)1, bySlot, wLeft, wTypeID);
        byte[] Error(ushort wError) => Bytes((byte)2, wError);

        // The return scroll refusals: no teleport point (6277), an unknown kind (2), an unknown
        // optional teleport (asserted, 2), PK state 2 (6261).
        Check(Use(13, back.TypeID, Bytes((byte)2)).SequenceEqual(Error(6277)), "return point A missing: 6277");
        Check(Use(13, back.TypeID, Bytes((byte)3)).SequenceEqual(Error(6278)), "return point B missing: 6278");
        Check(Use(13, back.TypeID, Bytes((byte)9)).SequenceEqual(Error(2)), "unknown kind: 2");
        Check(Use(13, back.TypeID, Bytes((byte)7, 999999u)).SequenceEqual(Error(2))
              && diag.Asserts.Contains("CGItemExpendable::UseReturnScroll: optional teleport 999999"), "unknown optional teleport: asserted, 2");
        player.SetStateByte(PlayerStateByte.PK, 2);
        Check(Use(13, back.TypeID, Bytes((byte)2)).SequenceEqual(Error(6261)), "PK state 2: 6261");
        player.SetStateByte(PlayerStateByte.PK, 0);
        Check(player.Inventory[13]?.StockCount == 5, "refused scrolls are not used");

        // The return to the teleport point: the state 2 (Params[1] 0) to the region (0x30BF kind 11),
        // the character log 11 {4, kind}, a job of 5000 s.
        player.Record.TelRegion = 25001;
        player.Record.TelPosX = 600f;
        player.Record.TelPosZ = 700f;
        player.Record.TelWorldID = 1;
        blocks.Sent.Clear();
        Check(Use(13, back.TypeID, Bytes((byte)2)).SequenceEqual(Ok(13, 4, back.TypeID)), "return scroll: used");
        Check(player.TeleportState == 2 && player.FindTeleportJob() is { Kind: TeleportTargetKind.ReturnA }, "return scroll: state 2, job to point A");
        Check(blocks.Sent.Select(m => Multi(m.Msg)).Any(m => m.Opcode == PlayerCharacter.MsgStateChange && m.Payload.SequenceEqual(Bytes(player.GameID, (byte)11, (byte)2))),
              "return scroll: 0x30BF {ID, 11, 2}");
        Check(charRows.Count == 1 && charRows[0] is { Operation: 11, Data1: 4, Data2: 2 }, "return scroll: char log 11 {4, 2}");
        Check(Use(13, back.TypeID, Bytes((byte)2)).SequenceEqual(Error(6237)), "during a teleport: 6237");

        // The cancel (0x705B) removes the job and clears the state.
        Msg cancel = new(0x705B);
        cancel.ReadPos = Msg.HeaderSize;
        source.Push(cancel);
        game.PumpCommands(player);
        Check(player.TeleportState == 0 && player.FindTeleportJob() == null, "cancel: no job, no state");

        // Again; the job waits while a database job holds the player, then the player moves to the
        // point (MovePlayer, mode 2) and the state is cleared.
        Check(Use(13, back.TypeID, Bytes((byte)2)).SequenceEqual(Ok(13, 3, back.TypeID)), "return scroll again");
        player.SetStateByte(PlayerStateByte.AsyncQuery, 1);
        player.UpdateStateChanges(1000 + 5001 * 1000);
        Check(player.FindTeleportJob() != null && player.TakePendingTeleport() == null, "held: the job waits");
        player.SetStateByte(PlayerStateByte.AsyncQuery, 0);
        player.UpdateStateChanges(1000 + 5003 * 1000);
        Check(player.FindTeleportJob() == null && player.TakePendingTeleport() is { WorldID: 1, RegionID: 25001 } move
              && move.Position.X == 600f && move.Position.Z == 700f, "the job's move to point A");
        // The game would move the player and clear the state (PlayerUseReturnMove); here the state is cleared only.
        player.ClearTeleportState();

        // The chat scroll: 0x7808 {0x7025, 6, name, text} to the shard manager.
        Check(Use(14, chat.TypeID, Str("hello all")).SequenceEqual(Ok(14, 1, chat.TypeID)), "chat scroll: used");
        Check(relayed is [var relay] && relay.Opcode == 0x7808
              && Payload(relay).SequenceEqual(Concat(Bytes((ushort)0x7025, (byte)6), Str("Scroller"), Str("hello all"))), "chat scroll: relayed");

        // The thief den scroll needs a job state of 2.
        Check(Use(16, thief.TypeID).SequenceEqual(Error(6250)), "thief den without the job: 6250");

        // The resurrection scroll ("resurrect" in any case): the saved place becomes the teleport
        // point, the state 1 (Params[1] 1), the job to town, the log 11 {1, 0}.
        player.Record.LatestRegion = 25000;
        player.Record.PosX = 111f;
        player.Record.WorldID = 1;
        charRows.Clear();
        Check(Use(15, resurrect.TypeID).SequenceEqual(Ok(15, 1, resurrect.TypeID)), "resurrection scroll: used");
        Check(player.TeleportState == 1 && player.FindTeleportJob() is { Kind: TeleportTargetKind.Town }, "resurrection scroll: state 1, job to town");
        Check(player.Record.TelRegion == 25000 && player.Record.TelPosX == 111f && player.Record.TelWorldID == 1, "resurrection scroll: the teleport point saved");
        Check(charRows.Count == 1 && charRows[0] is { Operation: 11, Data1: 1, Data2: 0 }, "resurrection scroll: char log 11 {1, 0}");
        player.UpdateStateChanges(1000 + 5003 * 1000 + 3000);
        Check(player.FindTeleportJob() == null && player.TakePendingTeleport() == null && player.TeleportState == 1
              && diag.Logs.Contains("Not ported yet: teleport job to town (ReturnToTown, Phase 4)"), "the job to town: noted");
    }

    // The return scroll's job through the game's frame: MovePlayer takes the player out (mode 2).
    public static void PlayerUseReturnMove()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        RefObjItem back = UseRef(UseReturnRef, "ITEM_ETC_SCROLL_RETURN_TEST", 3, 3, 0, (0, "xxx"), (1, "xxx"));
        var (game, services, _, player, source, client, _) = StorageFixture(930, "Mover", [(401, UseReturnRef, 2, 13)], back);
        services.Log.Poster = _ => true;
        game.ServerIndex.Collect([(7, "SR_GameServer")]);
        game.OnGameServerUp(7);
        player.Record.DiedRegion = 25001;
        player.Record.DiedPosX = 800f;
        player.Record.DiedPosZ = 900f;
        player.Record.DiedWorldID = 1;
        source.Push(UseRequest(13, back.TypeID, Bytes((byte)3)));
        game.PumpCommands(player);
        Check(player.TeleportState == 1 && player.FindTeleportJob() is { Kind: TeleportTargetKind.ReturnB }, "state 1 (Params[1] 1), job to point B");
        // Params[0] 0: the job runs after 0.1 s; the game's frame moves the player.
        player.UpdateStateChanges(1000 + 200);
        game.Update(0.05f);
        Check(player.WorldState == PlayerWorldState.Moving && player.NextWorld is { WorldID: 1, LayerID: 1, RegionID: 25001, X: 800f, Z: 900f }
              && player.TeleportState == 0, "moved to point B, state cleared: " + string.Join(" | ", diag.Logs));
    }

    // PC_BLOCK_1F40's item cool times: by RefObjID, by the group bytes of the CoolTimeID, the long ones.
    public static void ItemCoolTimeBlock()
    {
        using DiagScope diag = new();
        CoolTimeBlock block = new();
        Check(block.IsCoolTimeOver(0, 1, 0) && block.IsCoolTimeOver(0x0302, 1, 0), "nothing runs");
        block.StartItemCoolTime(1, 0, 1000, 0, 5000);
        Check(!block.IsCoolTimeOver(0, 1, 5999) && block.IsCoolTimeOver(0, 1, 6000) && block.FindItem(1)!.Duration == 0, "by RefObjID: over at the duration");
        block.StartItemCoolTime(2, 0x0302, 2000, 0, 10000);
        Check(!block.IsCoolTimeOver(0x0002, 99, 11000) && !block.IsCoolTimeOver(0x0300, 98, 11000), "the groups 2 and 3 run");
        Check(block.IsCoolTimeOver(0x0002, 99, 12000) && block.FindGroup(2) == null, "over: the group slot becomes null");
        // The group 3 still points at the ended entry, whose duration is 0: over.
        Check(block.IsCoolTimeOver(0x0300, 98, 12000), "the other group: over");
        block.StartItemCoolTime(3, 0, 0, 0, 0);
        Check(block.FindItem(3) == null, "a duration of 0 starts nothing");
        block.StartItemCoolTime(4, 0, 300000, 0, 0);
        Check(block.FindItem(4) == null && diag.Logs.Contains("Not ported yet: item cool time of 5 minutes and more (timed job 100, Phase 4)"),
              "5 minutes: the timed job is noted");
        Check(UseItemCommands.IsLoggedUse(RefTypeID.Pack(1, 0, 3, 3, 6, 1)) && UseItemCommands.IsLoggedUse(RefTypeID.Pack(0, 0, 3, 3, 12, 2))
              && UseItemCommands.IsLoggedUse(RefTypeID.Pack(0, 0, 3, 3, 1, 8)) && !UseItemCommands.IsLoggedUse(RefTypeID.Pack(1, 0, 3, 3, 1, 1))
              && !UseItemCommands.IsLoggedUse(RefTypeID.Pack(0, 0, 3, 3, 6, 1)), "the logged uses");
    }
}
