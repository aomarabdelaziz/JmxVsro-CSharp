using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Protocol;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.Tests;

// The rest of a player's data (Phase 2, part 2, step b3): the spawn data (mode 2), the statements
// of the save and the save job, and the move state of a server move.
internal static partial class GameServerTests
{
    // A table of the record description with exactly its columns (as the shard database describes them).
    private static DBTable SaveTable(DBRecordDescription description)
    {
        List<DBDescribedColumn> described = [];
        for (int i = 0; i < description.Columns.Count; ++i)
        {
            DBColumnDef def = description.Columns[i];
            int nSize = def.Type == DBColumnType.String && def.Size != 0 ? def.Size : 0;
            described.Add(DBDescribedColumn.Of(def.Name, def.Type, i + 1, nSize));
        }
        DBTable table = new();
        Check(table.OpenDescribed(description, described), "OpenDescribed " + description.TableName);
        return table;
    }

    // The records of a loaded player get their tables and lose their dirty bits, as the loader's
    // selects leave them.
    private static void OwnSaveRecords(PlayerCharacter player)
    {
        DBTable chars = SaveTable(InstancePC.Table), items = SaveTable(InstanceItem.Table), quests = SaveTable(InstanceQuest.Table);
        DBTable trijobs = SaveTable(InstanceCharTrijob.Table), safeTrades = SaveTable(InstanceCharTrijobSafeTrade.Table);
        DBTable configs = SaveTable(InstanceClientConfig.Table);
        void Own(DBRecord? record, DBTable table)
        {
            if (record == null)
                return;
            record.Owner = table;
            record.ClearAllDirty();
        }
        Own(player.Record, chars);
        foreach ((int _, InventoryItem item) in player.Inventory.Items())
            Own(item.Record, items);
        foreach (QuestEntry quest in player.Quests.Quests.Values)
            Own(quest.Record, quests);
        Own(player.Trijob, trijobs);
        Own(player.SafeTrade, safeTrades);
        Own(player.ClientConfig.ValueRecord, configs);
        foreach (var slot in player.ClientConfig.QuickSlots)
            Own(slot.Record, configs);
        Own(player.ClientConfig.ByteOptionRecord, configs);
    }

    public static void PlayerSpawnData()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        Game game = CharDataServices(refData).Game;
        CharacterData data = FullCharData();
        data.Items.Add(Item(33, SwordRefID, 0));            // equipped: slot 6
        data.InventorySlots.Add(6);
        data.Record!.AutoInvestExp = 2;
        PlayerCharacter player = game.CreatePlayer(700, data)!;
        Check(player != null, "created: " + string.Join(" | ", diag.Logs));

        SpawnWriter writer = new(16);
        writer.WriteByte(0xAB);
        player!.WriteSpawn(writer);

        ByteStream e = new(4096);
        e.WriteByte(0xAB);
        player.Record.Write(e, 2);                          // RefObjID, scale, Hwan level
        e.WriteByte(0).WriteByte(2);                        // free battle team, auto invest
        e.WriteByte(45).WriteByte(1);                       // inventory: the equipment only, no slot index
        player.Inventory[6]!.Record.Write(e, 2);
        e.WriteByte(5).WriteByte(0);                        // avatar inventory
        e.WriteByte(0);                                     // no transformation
        float fAngle = player.Angle < 0 ? (float)(player.Angle + 2 * Math.PI) : player.Angle;
        e.WriteDword(player.GameID).WriteWord(25000).Write(1000f).Write(10f).Write(900f).WriteWord(MoveInfo.PackAngle(fAngle));
        e.WriteByte(0).WriteByte(1).WriteByte(0).WriteWord(MoveInfo.PackAngle(player.Move.Angle));
        e.WriteByte(0).WriteByte(0).WriteByte(0).WriteByte(0).Write(16f).Write(50f).Write(100f).WriteByte(0);
        e.WriteString("Hero");                              // no job: the character name only
        e.WriteByte(1).WriteByte(2);                        // trijob type and level
        e.WriteByte(0).WriteByte(0).WriteByte(0);           // PK, ride, 0x0D
        e.WriteByte(0).WriteByte(0).WriteByte(0);           // teleport, stall, trade scale
        e.WriteString("");                                  // guild name
        e.WriteDword(0).WriteString("").WriteDword(0).WriteDword(0).WriteDword(0).WriteByte(0).WriteByte(0);
        e.WriteByte(0);                                     // state 0x13 value
        e.WriteByte(0xFF);                                  // flag world: none
        byte[] actual = writer.Data.ToArray();
        Check(actual.SequenceEqual(e.Data.ToArray()), $"spawn bytes ({actual.Length} vs {e.WritePos}), first difference at {FirstDifference(actual, e.Data.ToArray())}");

        // The scratch stream is reused: a second spawn appends the same bytes again.
        player.WriteSpawn(writer);
        Check(writer.Length == 1 + 2 * (e.WritePos - 1) && writer.Data[1..e.WritePos].SequenceEqual(writer.Data[e.WritePos..]), "second spawn");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    public static void PlayerSaveStatements()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        Game game = CharDataServices(refData).Game;
        CharacterData data = FullCharData();
        data.Quests.Add(new InstanceQuest { CharID = 77, QuestID = 990, Status = 1 });
        data.SafeTrade = new InstanceCharTrijobSafeTrade { CharID = 77 };
        PlayerCharacter player = game.CreatePlayer(701, data)!;
        OwnSaveRecords(player);

        List<string> queries = [];
        player.CollectSaveQueries(queries, PlayerCharacter.SaveParts.All);
        Check(queries.Count == 0, "a clean player has nothing to save: " + string.Join(" | ", queries));

        player.Record.SetHP(250);
        InventoryItem summoner = player.Inventory[13]!, cube = player.Inventory[14]!;
        summoner.Record.Data = 8;
        cube.Record.CreaterName = "Smith";                  // group 1: dropped
        cube.Record.OptLevel = 3;                           // group 3: kept, not saved
        player.Quests.Find(1001)!.Record.Status = 2;
        player.Quests.Find(990)!.Record.Status = 2;
        player.Trijob!.Exp = 11;
        player.ClientConfig.ValueRecord!.Data = 8;

        player.CollectSaveQueries(queries, PlayerCharacter.SaveParts.Record);
        Check(queries.SequenceEqual(["UPDATE _CHAR SET HP=250,MP=200 WHERE CharID=77"]), "record only: " + string.Join(" | ", queries));
        queries.Clear();
        player.Record.SetHP(251);
        player.CollectSaveQueries(queries, PlayerCharacter.SaveParts.All);
        string[] expected =
        [
            "UPDATE _CHAR SET HP=251,MP=200 WHERE CharID=77",
            "UPDATE _ITEMS SET Data=8 WHERE ID64=31",
            "QUEST 990",
            "QUEST 1001",
            "UPDATE _CharTrijob SET Level=2,Exp=11,Contribution=20 WHERE CharID=77",
            "CONFIG",
        ];
        Check(queries.Count == expected.Length, "all parts: " + string.Join(" | ", queries));
        Check(queries[0] == expected[0] && queries[1] == expected[1] && queries[4] == expected[4], "record, item, trijob: " + string.Join(" | ", queries));
        Check(queries[2].StartsWith("UPDATE _CHARQUEST SET Status=2,", StringComparison.Ordinal) && queries[2].Contains("QuestID=990", StringComparison.Ordinal)
              && queries[3].Contains("QuestID=1001", StringComparison.Ordinal), "quests in ID order: " + queries[2] + " | " + queries[3]);
        Check(queries[5].StartsWith("UPDATE _ClientConfig SET SlotType=0,Data=8 WHERE ", StringComparison.Ordinal), "client config: " + queries[5]);
        Check(cube.Record.Dirty == 1UL << 3, "the cube keeps only group 3");
        queries.Clear();
        player.CollectSaveQueries(queries, PlayerCharacter.SaveParts.All);
        Check(queries.Count == 0, "saved: clean again: " + string.Join(" | ", queries));

        // A trader without safe trade saves no trijob.
        data = FullCharData();
        PlayerCharacter trader = game.CreatePlayer(702, data)!;
        OwnSaveRecords(trader);
        trader.Trijob!.Exp = 12;
        trader.CollectSaveQueries(queries, PlayerCharacter.SaveParts.Trijob);
        Check(queries.Count == 0, "trader without safe trade");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    public static void CharDataSaveJobRuns()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        Game game = CharDataServices(refData).Game;
        PlayerCharacter player = game.CreatePlayer(703, FullCharData())!;
        OwnSaveRecords(player);
        FakeShardQueries db = new();
        FakeLobbyHost host = new();
        Lobby lobby = new(host);
        int nCounted = 0;

        // Nothing to save: no job.
        Check(CharDataSaveJob.Create(null, db, lobby, game.FindPlayerByJID, player, -1, () => ++nCounted) == null, "nothing to save");

        player.Record.SetHP(10);
        player.Inventory[13]!.Record.Data = 9;
        CharDataSaveJob job = CharDataSaveJob.Create(null, db, lobby, game.FindPlayerByJID, player, -1, () => ++nCounted)!;
        Check(job != null && job.JID == 703 && !job.NotifyPlayer && job.Queries.Count == 2 && job.Id != 0, "job of a player outside the world");
        db.ExecResult = sql => sql.StartsWith("UPDATE _ITEMS", StringComparison.Ordinal) ? -1 : 1;
        Check(job!.Prepare() && job.Execute(), "execute");
        Check(db.Statements.SequenceEqual(["EXEC UPDATE _CHAR SET HP=10,MP=200 WHERE CharID=77", "EXEC UPDATE _ITEMS SET Data=9 WHERE ID64=31"]),
              "statements: " + string.Join(" | ", db.Statements));
        Check(job.Saved == 1 && nCounted == 2, "saved and counted");
        Check(diag.Logs.SequenceEqual(["AQ_CharDataSaver::DB Query Error(-1): UPDATE _ITEMS SET Data=9 WHERE ID64=31"]), "error log: " + string.Join(" | ", diag.Logs));
        Check(job.OnComplete() && job.OnFail(), "the answers (the lobby has no entry of the JID: ignored)");
        job.ReturnToPool();
        Check(job.Id == 0 && job.JID == 0, "back to the pool");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void PlayerMoveState()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        Game game = CharDataServices(refData).Game;
        PlayerCharacter player = game.CreatePlayer(704, FullCharData())!;
        player.NextWorld.WorldID = 3;
        player.NextWorld.LayerID = 2;
        player.NextWorld.RegionID = 0x6A01;
        player.NextWorld.X = 1.5f;
        player.NextWorld.Y = 2.5f;
        player.NextWorld.Z = 3.5f;
        player.MoveValues[9] = (9, 1);
        player.MoveValues[4] = (4, 0);
        player.BillingExtra = 0x11223344;
        player.Move.SpeedMode = 0;
        player.Move.Flags = 1;

        Msg msg = new(GameOpcodes.LogoutLobbyAck);
        player.WriteMoveState(msg, 3);
        Msg world = new(0);
        player.NextWorld.Write(world);
        byte[] expected = Concat(Payload(world), [3, 0, 0, 1], U16(MoveInfo.PackAngle(player.Move.Angle)),
                                 [2], U32(4), [0], U32(9), [1], U32(0x11223344), [0]);
        byte[] actual = Payload(msg);
        Check(actual.SequenceEqual(expected), $"mode 3 ({actual.Length} vs {expected.Length}), first difference at {FirstDifference(actual, expected)}");

        // Mode 1 (a logout to another place on this server): no world, no move.
        msg = new Msg(GameOpcodes.LogoutLobbyAck);
        player.WriteMoveState(msg, 1);
        Check(Payload(msg).SequenceEqual(Concat([1, 2], U32(4), [0], U32(9), [1], U32(0x11223344), [0])), "mode 1");

        // Mode 2: the world, then the mode, no move.
        msg = new Msg(GameOpcodes.LogoutLobbyAck);
        player.WriteMoveState(msg, 2);
        Check(Payload(msg).SequenceEqual(Concat(Payload(world), [2, 2], U32(4), [0], U32(9), [1], U32(0x11223344), [0])), "mode 2");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }
}
