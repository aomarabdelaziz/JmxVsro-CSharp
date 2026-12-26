using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The NPC interactions: the selection (0x7045), the talk (0x7046 / 0x704B), the chest (0x703C,
// AQ_CharDataLoader of the chest) and the chest operations of the storage request (1, 2, 3, 0x0B, 0x0C).
internal static partial class GameServerTests
{
    private const int NpcWarehouseRef = 7601, NpcKeepRef = 7602;

    // A storage fixture with a warehouse NPC beside the player (interactions 3 and 1), a keepable
    // stack (20 of ref 7602, keeping fee 3) in slot 13 and the chest of 30 slots.
    private static (Game Game, GameServices Services, FakeShardQueries Db, PlayerCharacter Player, CommandSource Source,
                    RecordingLink Client, NpcNpcObject Npc) NpcFixture()
    {
        RefObjItem keep = new() { ID = NpcKeepRef, CodeName128 = "ITEM_ETC_KEEP", TypeID = RefTypeID.Pack(0, 0, 3, 3, 1, 1), MaxStack = 50, KeepingFee = 3 };
        keep.Flags = RefObjFlags.CanBorrow80;
        var (game, services, db, player, source, client, _) = StorageFixture(61, "Keeper", [(500, NpcKeepRef, 20, 13)], keep);
        services.RefData.AddRefObj(new RefObjChar { ID = NpcWarehouseRef, CodeName128 = "NPC_CH_WAREHOUSE_M", TypeID = RefTypeID.Pack(0, 1, 1, 2, 2, 0), Lvl = 1, MaxHP = 100 });
        RefObjChar npcRef = (RefObjChar)services.RefData.FindRefObj(NpcWarehouseRef)!;
        NpcObject? npc = game.SpawnObject(1, 1, npcRef, null, new RefTactics { TacticsID = 9600, Dw04 = NpcWarehouseRef }, player.Place, 0f, 0);
        Check(npc is NpcNpcObject, "a town NPC");
        player.ChestInfo = new InstanceChestInfo { ChestSize = 30 };
        player.Record.RemainGold = 1000;
        client.Sent.Clear();
        return (game, services, db, player, source, client, (NpcNpcObject)npc!);
    }

    private static void NpcSend(Game game, CommandSource source, PlayerCharacter player, ushort wOpcode, params byte[] payload)
    {
        Msg msg = new(wOpcode);
        msg.WriteBytes(payload);
        msg.ReadPos = Msg.HeaderSize;
        source.Push(msg);
        game.PumpCommands(player);
    }

    private static List<(ushort Opcode, byte[] Payload)> NpcClient(RecordingLink client)
    {
        var list = client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();
        client.Sent.Clear();
        return list;
    }

    public static void NpcSelectAndTalk()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, _, _, player, source, client, npc) = NpcFixture();
        Check(npc.HasInteraction(NpcInteraction.Chest) && npc.HasInteraction(NpcInteraction.Trade), "warehouse: chest and trade");

        // Talking before selecting: the per-player interactions are empty (error 5).
        NpcSend(game, source, player, 0x7046, Bytes(npc.GameID, (byte)NpcInteraction.Chest));
        Check(Only(NpcClient(client), NpcTalk.MsgTalkAck, "talk").SequenceEqual(Bytes((byte)2, (ushort)NpcTalk.ErrorNoInteraction)), "not selected: 5");

        // An unknown ID: error 3.
        NpcSend(game, source, player, 0x7045, Bytes(0x7FFFFFF0u));
        Check(Only(NpcClient(client), NpcCommands.MsgSelectAck, "select").SequenceEqual(Bytes((byte)2, (ushort)3)), "unknown: 3");

        // The selection: {1, ID, ...}, the NPC observed by relation 0, its interactions copied.
        NpcSend(game, source, player, 0x7045, Bytes(npc.GameID));
        byte[] ack = Only(NpcClient(client), NpcCommands.MsgSelectAck, "select");
        Check(ack[0] == 1 && BitConverter.ToUInt32(ack, 1) == npc.GameID, "selected");
        Check(player.Relations.FirstTarget == npc && npc.HasTalkerInteraction(NpcInteraction.Chest) && player.Talking, "observed, talker set, talking");

        // The talk of kind 3: {1, 3} and the menu state 6; the close: 0xB04B {1}, state 0, relation gone.
        NpcSend(game, source, player, 0x7046, Bytes(npc.GameID, (byte)NpcInteraction.Chest));
        Check(Only(NpcClient(client), NpcTalk.MsgTalkAck, "talk").SequenceEqual(Bytes((byte)1, (byte)3)) && player.StallState == NpcTalk.StateMenu, "talk: menu state");
        NpcSend(game, source, player, 0x704B);
        Check(Only(NpcClient(client), NpcTalk.MsgMenuEnd, "close").SequenceEqual(Bytes((byte)1)) && player.StallState == 0
              && player.Relations.FirstTarget == null, "closed");

        // The menu end keeps the talking flag of the selection (only the talk state 5 clears it): a
        // second close clears it with {1}, a third answers not talking (0x1C0D).
        NpcSend(game, source, player, 0x704B);
        Check(Only(NpcClient(client), NpcTalk.MsgMenuEnd, "close 2").SequenceEqual(Bytes((byte)1)) && !player.Talking, "talking cleared");
        NpcSend(game, source, player, 0x704B);
        Check(Only(NpcClient(client), NpcTalk.MsgMenuEnd, "close again").SequenceEqual(Bytes((byte)2, (ushort)NpcTalk.ErrorNotTalking)), "0x1C0D");
        string[] asserts = diag.Asserts.Where(a => !a.StartsWith("SkillSystem_Initialize: pAutoMob")).ToArray();
        Check(asserts.Length == 0, "no asserts: " + string.Join(" | ", asserts));
    }

    public static void NpcChest()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, services, db, player, source, client, npc) = NpcFixture();
        // The chest of the JID: one stack (ID64 600, 5 of ref 7602) in slot 2; the chest gold 5000.
        db.ProcReturn = 5000;
        db.Rows = (slot, text) => slot switch
        {
            ShardTableSlot.Chest => [new InstanceChest { Slot = 2 }],
            ShardTableSlot.Item when text.Contains("FROM _Chest C", StringComparison.Ordinal) => [new InstanceItem { ID64 = 600, RefItemID = NpcKeepRef, Data = 5 }],
            _ => [],
        };
        List<ChestLoadJob> posted = [];
        game.NpcJobPoster = job =>
        {
            posted.Add((ChestLoadJob)job);
            Check(player.AsyncQueryPending, "held while loading");
            if (job.Prepare() && job.Execute())
                job.OnComplete();
            else
                job.OnFail();
            return true;
        };

        // Not loaded: an operation of the chest answers 3.
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Bytes((byte)2, (byte)13, (byte)0, npc.GameID));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "not loaded").SequenceEqual(Bytes((byte)2, (ushort)3)), "chest not loaded: 3");

        // The chest request loads the chest: 0x3047 gold, 0x3049 data, 0x3048.
        NpcSend(game, source, player, 0x703C, Bytes(npc.GameID, (byte)0));
        var sent = NpcClient(client);
        Check(posted.Count == 1 && posted[0].JID == 61 && posted[0].CharID == 61 && posted[0].NpcID == npc.GameID, "one chest job");
        Check(db.Statements.Contains("CALL {CALL _GET_USER_GOLD (61, ?)}"), "_GET_USER_GOLD: " + string.Join(" | ", db.Statements));
        Check(BitConverter.ToInt64(Only(sent, PlayerCharacter.MsgChestGold, "gold"), 0) == 5000, "0x3047 gold");
        byte[] data = Only(sent, PlayerCharacter.MsgChestData, "data");
        Check(data[0] == 30 && data[1] == 1 && data[2] == 2, "0x3049: size 30, one item at slot 2");
        Check(Only(sent, PlayerCharacter.MsgChestEnd, "end").Length == 0, "0x3048");
        Check(player.IsChestLoaded && player.ChestGold == 5000 && player.Chest[2]?.ID64 == 600 && !player.AsyncQueryPending, "the chest loaded, the player free");

        // A second request: 0x1C0E, unless the flag is 1 (nothing).
        NpcSend(game, source, player, 0x703C, Bytes(npc.GameID, (byte)0));
        Check(Only(NpcClient(client), NpcCommands.MsgChestAck, "again").SequenceEqual(Bytes((byte)2, (ushort)NpcCommands.ChestErrorLoaded)), "0x1C0E");
        NpcSend(game, source, player, 0x703C, Bytes(npc.GameID, (byte)1));
        Check(NpcClient(client).Count == 0 && posted.Count == 1, "flag 1: nothing");

        // Not selected: the NPC must be the player's selection (0x1C0D).
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Bytes((byte)2, (byte)13, (byte)0, npc.GameID));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "not selected").SequenceEqual(Bytes((byte)2, (ushort)NpcTalk.ErrorNotTalking)), "0x1C0D");

        NpcSend(game, source, player, 0x7045, Bytes(npc.GameID));
        NpcSend(game, source, player, 0x7046, Bytes(npc.GameID, (byte)NpcInteraction.Chest));
        NpcClient(client);
        db.Statements.Clear();

        // An equipment slot: 5. The stack of 20 into the chest: the fee 60, the chest slot taken
        // (2) becomes the first empty one (0).
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Bytes((byte)2, (byte)5, (byte)0, npc.GameID));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "equip slot").SequenceEqual(Bytes((byte)2, (ushort)5)), "equipment slot: 5");
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Bytes((byte)2, (byte)13, (byte)2, npc.GameID));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "deposit").SequenceEqual(Bytes((byte)1, (byte)2, (byte)13, (byte)0)), "0xB034 {1, 2, 13, 0}");
        Check(player.Inventory[13] == null && player.Chest[0]?.ID64 == 500 && player.Record.RemainGold == 940, "moved, fee paid");
        Check(db.Statements.SequenceEqual([
            "STRG {?=CALL _STRG_MOVE_ITEM (2,61,61,0,13,0,20,0)}",
            "STRG {?=CALL _UPDATE_USER_N_CHAR_GOLD (61,5000, 61,940)}"]), "statements: " + string.Join(" | ", db.Statements));
        db.Statements.Clear();

        // A move inside the chest (operation 1): slot 0 onto the stack of slot 2 merges.
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Concat(Bytes((byte)1, (byte)0, (byte)2, (ushort)20), Bytes(npc.GameID)));
        byte[] merge = Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "chest move");
        Check(merge[0] == 1 && merge[1] == 1 && player.Chest[0] == null && player.Chest[2]?.StockCount == 25, "merged in the chest: " + Convert.ToHexString(merge));

        // The chest gold: 100 into the chest (0x0C), 6000 out (0x0B) is too much.
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Concat(Bytes((byte)0x0C), BitConverter.GetBytes(100UL)));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "deposit gold")[0] == 1 && player.ChestGold == 5100 && player.Record.RemainGold == 840, "deposit");
        Check(db.Statements.Last() == "STRG {?=CALL _UPDATE_USER_N_CHAR_GOLD (61,5100, 61,840)}", "gold statement: " + db.Statements.Last());
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Concat(Bytes((byte)0x0B), BitConverter.GetBytes(6000UL)));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "too much").SequenceEqual(Bytes((byte)2, (ushort)ChestError.NotEnoughGold)), "0x180F");
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Concat(Bytes((byte)0x0B), BitConverter.GetBytes(1000UL)));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "withdraw")[0] == 1 && player.ChestGold == 4100 && player.Record.RemainGold == 1840, "withdraw");

        // Out of the chest into slot 15 (operation 3).
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Bytes((byte)3, (byte)2, (byte)15, npc.GameID));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "withdraw item").SequenceEqual(Bytes((byte)1, (byte)3, (byte)2, (byte)15))
              && player.Chest[2] == null && player.Inventory[15]?.StockCount == 25, "back in the inventory");

        // After the close the gold may not move (0x1834).
        NpcSend(game, source, player, 0x704B);
        NpcClient(client);
        NpcSend(game, source, player, StorageCommands.MsgStorageReq, Concat(Bytes((byte)0x0C), BitConverter.GetBytes(1UL)));
        Check(Only(NpcClient(client), PlayerCharacter.MsgStorageUpdate, "closed").SequenceEqual(Bytes((byte)2, (ushort)StorageError.Busy)), "0x1834");
        string[] asserts = diag.Asserts.Where(a => !a.StartsWith("SkillSystem_Initialize: pAutoMob")).ToArray();
        Check(asserts.Length == 0, "no asserts: " + string.Join(" | ", asserts));
    }
}
