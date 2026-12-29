using JmxVsro.BSNet;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// What is left of entering and leaving the game (Phase 2, part 2, step c): the character log, the
// trader's safe trade state and the association icon on entering, the end of a disconnect, the
// records going back to their tables and the save statements of the shutdown.
internal static partial class GameServerTests
{
    // The log database answered from memory: every statement with its connection.
    private sealed class FakeLogQueries : ILogQueries
    {
        public readonly List<(int Connection, string Sql)> Statements = [];
        public int Result;
        public int Execute(int nConnection, string sql)
        {
            Statements.Add((nConnection, sql));
            return Result;
        }
    }

    // The saves a game asks for: the player and the mask of each.
    private sealed class RecordingSaver : IPlayerSaver
    {
        public readonly List<(PlayerCharacter Player, int Mask)> Calls = [];
        public bool Backup(PlayerCharacter player, int nMask)
        {
            Calls.Add((player, nMask));
            return false;
        }
    }

    public static void CharLogWrites()
    {
        using DiagScope diag = new();
        CharLogEntry entry = new() { CharID = 77, Operation = 19, Data1 = 0xFFFFFFFF, Data2 = 5, Position = "Town(0x61a8) (1, 2)", Description = "text" };
        Check(entry.Kind == 0 && entry.MakeQuery() == "{CALL _ADDLOGCHAR (77,19,-1,5,'Town(0x61a8) (1, 2)','text')}", "statement: " + entry.MakeQuery());

        FakeLogQueries db = new();
        LogBuilder log = new(() => db);
        List<LogWriteJob> posted = [];
        log.Poster = job => { posted.Add(job); return true; };
        int nCounted = 0;
        log.CountQuery = () => ++nCounted;

        Game game = CharDataServices(CharDataRefData()).Game;
        PlayerCharacter player = game.CreatePlayer(800, FullCharData())!;
        player.Record.RemainGold = 123456789012;
        Check(log.LogChar("ignored", player, CharLogOperation.EnterWorld, 0, 0), "entry log posted");
        Check(log.LogChar(null, player, CharLogOperation.Gold, 1, 2), "gold log posted");
        Check(log.LogChar("desc", player, 60, 3, 4), "an operation without its own text takes the description");
        Check(log.LogCharByID("by id", 91, 61, 0, 0), "by ID");
        Check(!log.LogCharByID("none", 0, 61, 0, 0) && !log.LogChar(null, null, 9, 0, 0), "no character: nothing");
        Check(posted.Count == 4, "four posted");
        foreach (LogWriteJob job in posted)
            Check(job.Prepare() && job.Execute(), "write");
        Check(db.Statements.Select(s => s.Sql).SequenceEqual([
            "{CALL _ADDLOGCHAR (77,9,0,0,'','123456789012')}",           // outside a region: no place
            "{CALL _ADDLOGCHAR (77,11,1,2,'','123456789012')}",
            "{CALL _ADDLOGCHAR (77,60,3,4,'','desc')}",
            "{CALL _ADDLOGCHAR (91,61,0,0,'','by id')}",
        ]) && db.Statements.All(s => s.Connection == 0) && nCounted == 4, "statements: " + string.Join(" | ", db.Statements));

        db.Result = 2;
        Check(!posted[0].Execute(), "an error result fails the write");
        posted[0].ReturnToPool();
        Check(posted[0].Id == 0 && posted[0].Entry == null, "back to the pool");

        // Not posted: the job goes back to its pool.
        log.Poster = job => false;
        Check(!log.LogChar(null, player, 9, 0, 0), "not posted");
        log.Poster = null;
        Check(!log.LogChar(null, player, 9, 0, 0), "no poster");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    public static void CharLogTexts()
    {
        using DiagScope diag = new();
        FakeLogQueries db = new();
        ReferenceData refData = CharDataRefData();
        refData.AddSiegeFortress(new RefSiegeFortress { FortressID = 3, CodeName128 = "FORTRESS_JA" });
        Game game = CharDataServices(refData).Game;
        PlayerCharacter player = game.CreatePlayer(802, FullCharData())!;
        PlayerCharacter other = game.CreatePlayer(803, FullCharData())!;
        Dictionary<uint, GameObject> objects = new() { [5000] = other };
        LogBuilder log = new(() => db) { RefData = refData, FindObject = id => objects.GetValueOrDefault(id) };
        List<CharLogEntry> rows = [];
        log.Poster = job => { rows.Add((CharLogEntry)job.Entry!); return true; };

        log.LogChar(null, player, 20, 9999, 0);                        // the killer is gone
        log.LogChar(null, player, 20, 5000, 0);                        // a player killed him
        log.LogChar(null, player, 21, 3, 9999);                        // the resurrecter is gone
        log.LogChar(null, player, 21, 3, 5000);
        log.LogChar(null, player, 21, 2, 0);                           // to town: no text
        log.LogChar(null, player, 82, 0, 4);
        log.LogChar(null, player, 96, 1500, 0);
        log.LogChar(null, player, 97, 2500, 0);
        log.LogChar("Pet", player, 211, 7, 0);
        log.LogChar(null, player, 212, 8, 0);
        log.LogChar("ITEM_X", player, 235, 3, 0);
        log.LogChar(null, player, 215, 5000, 9999);                    // the pet is gone: no text, data cleared
        log.LogChar("ITEM_Y", player, 236, 4, 0);                      // an unknown fortress
        string mine = "no job, Neutral, no freebattle team";
        string[] texts =
        [
            "By Unknown Object",
            $"[My: {mine}] [His({other.Name}): {mine}]",
            "Unknown(^^;)",
            other.Name,
            "",
            "Mercenary Count[4]",
            "Trijob Reward Received: 1500 gold",
            "Trader Contributed to hunter guild: 2500 gold",
            "Pet,7",
            "##Nonamed##,8",
            "FortressName : FORTRESS_JA, ItemName : ITEM_X",
            "",
            "ITEM_Y",
        ];
        Check(rows.Count == texts.Length, "rows: " + rows.Count);
        for (int i = 0; i < Math.Min(rows.Count, texts.Length); ++i)
            Check(rows[i].Description == texts[i], $"row {i} ({rows[i].Operation}): '{rows[i].Description}'");
        Check(rows.Count > 11 && rows[11].Data1 == 0 && rows[11].Data2 == 0, "pet death: the data cleared");
        Check(diag.Asserts.Count == 1 && diag.Logs.SequenceEqual(["[LOG_CHAREVENT_SIEGE_FORTRESS_REWARD_ADD_FAILED_ITEM] Not found SiegeFortress information!!. FortressID : 4"]),
            "the unknown fortress asserts and logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    public static void TrijobStateAndApIcon()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        refData.AddShardContentConfig(new RefShardContentConfig { CodeName128 = "TRADE_SAFETY_NUM", Type = "INT32", Value = "5" });
        Game game = CharDataServices(refData).Game;
        CharacterData data = FullCharData();                      // a trader (job type 1)
        data.SafeTrade = new InstanceCharTrijobSafeTrade { CharID = 77, AbleCount = 3, Status = 1 };
        PlayerCharacter player = game.CreatePlayer(801, data)!;
        RecordingLink link = new();
        player.AttachCommandSource(new CommandSource(player, UserInfo(801, 77), 0), link);
        byte[] Last() => ClientMsg(link.Sent.Last().Msg).Payload;
        ushort LastOpcode() => ClientMsg(link.Sent.Last().Msg).Opcode;

        player.SendTrijobState(0x51, refData);
        Check(LastOpcode() == PlayerCharacter.MsgTrijobState && Last().SequenceEqual(new byte[] { 1, 0x51, 3, 5 }), "0x51 while the safe trade runs");
        player.SendTrijobState(0x40, refData);
        Check(Last().SequenceEqual(new byte[] { 0, 0x40 }) && player.SafeTrade!.Status == 0, "0x40 ends it");
        player.SendTrijobState(0x51, refData);
        Check(Last().SequenceEqual(new byte[] { 0, 0x40 }), "0x51 without it: the end mask");
        player.SendTrijobState(0x50, refData);
        Check(Last().SequenceEqual(new byte[] { 1, 0x50, 3, 5 }) && player.SafeTrade!.Status == 1, "0x50 starts it");
        player.SendTrijobState(0x99, refData);
        Check(Last().SequenceEqual(new byte[] { 0, 0x40 }) && diag.Asserts.SequenceEqual(["CGObjPC::SendTrijobState: mask 153"]), "another mask ends it and asserts");
        diag.Asserts.Clear();

        // A trader without safe trade record is logged; another job sends nothing.
        int nSent = link.Sent.Count;
        PlayerCharacter noSafe = game.CreatePlayer(802, FullCharData())!;
        noSafe.AttachCommandSource(new CommandSource(noSafe, UserInfo(802, 77), 0), link);
        noSafe.SendTrijobState(0x51, refData);
        Check(Last().SequenceEqual(new byte[] { 0, 0x40 }) && diag.Logs.SequenceEqual(["I'm Not Trader, My JID is 802 !!!", "I'm Not Trader, My JID is 802 !!!"]), "trader without record (the status read twice, as the original): " + string.Join(" | ", diag.Logs));
        diag.Logs.Clear();
        noSafe.Trijob!.JobType = 2;
        noSafe.SendTrijobState(0x51, refData);
        Check(link.Sent.Count == nSent + 1, "a hunter gets nothing");

        // The association icon: from MaxLevel 105, 1 in a temple world, nothing on a teenage shard.
        nSent = link.Sent.Count;
        player.NotifyApIconStatus(false, refData);
        Check(link.Sent.Count == nSent, "below level 105: nothing");
        player.Record.MaxLevel = 105;
        player.NotifyApIconStatus(true, refData);
        Check(link.Sent.Count == nSent, "teenage shard: nothing");
        player.NotifyApIconStatus(false, refData);
        Check(link.Sent.Count == nSent && diag.Asserts.SequenceEqual(["CGObjPC::NotifyClientAPIconStatus: no world reference"]), "no world reference: asserted");
        diag.Asserts.Clear();
        refData.AddGameWorld(new RefGameWorld { ID = 1, WorldCodeName128 = "WORLD_DEFAULT" });
        player.NotifyApIconStatus(false, refData);
        Check(LastOpcode() == PlayerCharacter.MsgApIconStatus && Last().SequenceEqual(new byte[] { 0 }), "an ordinary world: 0");
        refData.AddGameWorld(new RefGameWorld { ID = 1, WorldCodeName128 = "ins_temple_anub" });
        player.NotifyApIconStatus(false, refData);
        Check(Last().SequenceEqual(new byte[] { 1 }), "a temple world (case ignored): 1");
        Check(diag.Asserts.Count == 0 && diag.Logs.Count == 0, "no asserts or logs: " + string.Join(" | ", diag.Asserts.Concat(diag.Logs)));
    }

    public static void PlayerLeaveAndRelease()
    {
        using DiagScope diag = new();
        Game game = CharDataServices(CharDataRefData()).Game;
        PlayerCharacter player = game.CreatePlayer(803, FullCharData())!;
        OwnSaveRecords(player);

        // The end of a disconnect: life state 3; a clean record gets the dirty bit 6, a dirty one keeps its bits.
        player.MarkLeaving();
        Check(player.LifeState == 3 && player.Record.Dirty == 1UL << 6, "leaving, bit 6");
        player.Record.ClearAllDirty();
        player.Record.WorldID = 2;
        player.MarkLeaving();
        Check(player.Record.Dirty == 1UL << 5, "a dirty record keeps its bits");

        // The records go back to their tables.
        DBTable chests = SaveTable(InstanceChestInfo.Table);
        player.ChestInfo!.Owner = chests;
        InstanceItem summoner = player.Inventory[13]!.Record;
        InstanceQuest quest = player.Quests.InLoadOrder[0].Record;
        InstanceClientConfig config = player.ClientConfig.ValueRecord!;
        player.Release(game.ObjectIds);
        Check(player.Record.Owner == null && summoner.Owner == null && quest.Owner == null && player.Trijob!.Owner == null && config.Owner == null,
              "records back to their tables");
        Check(player.ChestInfo == null && player.ClientConfig.ValueRecord == null && player.ClientConfig.QuickSlots.Count == 0 && player.GameID == 0, "released");

        // A chest record without its table is logged.
        PlayerCharacter other = game.CreatePlayer(804, FullCharData())!;
        other.Release(game.ObjectIds);
        Check(diag.Logs.SequenceEqual(["Can't find ChestInfo's OwnerTable to delete(PermanentData is not NULL)!"]), "chest without table: " + string.Join(" | ", diag.Logs));
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void ShutdownSaveStatements()
    {
        using DiagScope diag = new();
        GameServices services = CharDataServices(CharDataRefData());
        FakeShardQueries db = new();
        services.Queries = db;
        db.ExecResult = sql => sql == "B" ? 4 : 0;

        services.Game.RunCharDataQueries(["A", "B", "", "C", "D"]);
        Check(db.Statements.SequenceEqual(["EXEC A", "EXEC B", "EXEC C", "EXEC D"]), "statements: " + string.Join(" | ", db.Statements));
        Check(diag.Logs.SequenceEqual([
            "Start CharactorData Backup! [Query count: 5]",
            "DB Query Error(4): B",
            "CharData Backup completed!!! [Done/Total ==> 4/5]",
        ]), "logs: " + string.Join(" | ", diag.Logs));
        Check(diag.Asserts.SequenceEqual(["CGame::RunCharDataQueries: empty statement"]), "empty statement asserted");

        // 250 statements: a progress line every 2 from the third.
        diag.Logs.Clear();
        List<string> many = Enumerable.Range(0, 250).Select(i => "Q" + i).ToList();
        services.Game.RunCharDataQueries(many);
        List<string> progress = diag.Logs.Where(l => l.StartsWith("Saving CharData", StringComparison.Ordinal)).ToList();
        Check(progress.Count == 124 && progress[0] == "Saving CharData [1 % progress...]" && progress[^1] == "Saving CharData [124 % progress...]" && many.Count == 0,
              "progress lines: " + progress.Count);
    }

    // A 0xBC10 body: per world its ID and its (layer, instance) pairs, each with dw14 and create parameters of a wicket that lets nobody in (kind 5, state 5).
    private static Msg WorldList(params (ushort World, (ushort Layer, uint Instance)[] Layers)[] worlds)
    {
        Msg msg = new(0xBC10);
        msg.WriteUInt16((ushort)worlds.Length);
        foreach ((ushort wWorld, (ushort Layer, uint Instance)[] layers) in worlds)
        {
            msg.WriteUInt16(wWorld).WriteUInt16((ushort)layers.Length);
            foreach ((ushort wLayer, uint dwInstance) in layers)
            {
                msg.WriteUInt16(wLayer).WriteUInt32(dwInstance).WriteUInt32(0);
                new GameWorldCreateParam { B4 = 5, B12 = 5 }.WriteToMsg(msg);
            }
        }
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    public static void UnhandledMsgRouting()
    {
        using DiagScope diag = new();
        ReferenceData refData = CharDataRefData();
        refData.AddGameWorld(new RefGameWorld { ID = 1, WorldCodeName128 = "WORLD_A" });
        refData.AddGameWorld(new RefGameWorld { ID = 2, WorldCodeName128 = "INS_B", WorldMaxCount = 3 });
        Game game = CharDataServices(refData).Game;
        Check(game.Worlds.Initialize(refData, ServerIndexOf(7), 7), "worlds");

        // A client packet goes to the command source of its trailing JID.
        PlayerCharacter player = new(9, new InstancePC());
        CommandSource source = new(player, UserInfo(9, 1), 0);
        game.Commands.Add(source);
        Msg cmd = new(0x7021);
        cmd.WriteUInt16(0x0102).WriteUInt32(9);
        cmd.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(cmd);
        Check(source.Count == 1 && cmd.UnreadSize == 2, "a client packet queued");

        // A shard manager packet of a later phase is skipped, not dispatched.
        Msg party = new(0x3864);
        party.WriteUInt16(1).WriteUInt32(9);
        party.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(party);
        Check(source.Count == 1 && party.UnreadSize == 0, "0x3864 skipped");

        // 0xBC10 opens the layers of the list; the next list replaces them.
        GameWorld world = game.Worlds.FindWorld(2)!;
        Msg list = WorldList((2, [(1, 100), (3, 300)]));
        game.OnUnhandledMsg(list);
        Check(list.UnreadSize == 0 && world.Layers[1]?.InstanceID == 100 && world.Layers[2] == null && world.Layers[3]?.InstanceID == 300, "layers 1 and 3");
        game.OnUnhandledMsg(WorldList((2, [(2, 200)])));
        Check(world.Layers[0] != null && world.Layers[1] == null && world.Layers[2]?.InstanceID == 200 && world.Layers[3] == null, "reset, then layer 2");
        Msg unknown = WorldList((9, [(1, 1)]), (2, [(1, 1)]));
        game.OnUnhandledMsg(unknown);
        Check(diag.Asserts.SequenceEqual(["CGameWorldMgr::OnMsgBC10: unknown world 9"]) && unknown.UnreadSize > 0 && world.Layers[2] == null, "an unknown world ends the packet");
        diag.Asserts.Clear();

        // The notes of what is not ported yet (logged once a process) are not part of the checks.
        diag.Logs.RemoveAll(l => l.StartsWith("Not ported yet: ", StringComparison.Ordinal));
        // A short packet throws: the rest is skipped and logged.
        Msg shortList = new(0xBC10);
        shortList.WriteUInt16(1);
        shortList.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(shortList);
        Check(shortList.UnreadSize == 0 && diag.Logs.SequenceEqual([" An Exception occurred in CGame::ProcessMessage() MsgID : bc10"]), "exception logged: " + string.Join(" | ", diag.Logs));
        diag.Logs.Clear();

        // 0x34BA keeps the flag.
        Msg flag = new(0x34BA);
        flag.WriteUInt32(5).WriteByte(1);
        flag.ReadPos = Msg.HeaderSize;
        game.OnUnhandledMsg(flag);
        Check(flag.UnreadSize == 0 && game.PackageFlags.Values[5] == 1, "package flag set");

        // The world broadcast: one multicast per agent of the players with a client; one without is logged.
        world.CreateLayer(1, 10);
        TestPlayer near = new(31) { Client = new ClientAddress(3, 44) };
        TestPlayer lost = new(32);
        Check(world.OnObjectEnter(1, near) == 1 && world.OnObjectEnter(1, lost) == 1, "players in layer 1");
        RecordingLink link = new();
        Msg notice = new(0x34BA);
        notice.WriteUInt32(5).WriteByte(1);
        notice.ReadPos = Msg.HeaderSize;
        game.Worlds.Broadcast(new AgentMulticast(link), notice);
        Check(notice.UnreadSize == 0 && link.Sent.Count == 1 && link.Sent[0].Session == 3 && link.Sent[0].Msg.Opcode == AgentMulticast.MsgMultiClient
              && Payload(link.Sent[0].Msg).SequenceEqual(Concat(Bytes(5u, (byte)1), Bytes(44u, (ushort)1, (ushort)0x34BA))), "0x220A to agent 3");
        Check(diag.Logs.SequenceEqual(["CGameWorld::SendMsgToAllGameWorldUser() - Cant get client context from PC!!!"]), "no client logged: " + string.Join(" | ", diag.Logs));
        diag.Logs.Clear();
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
