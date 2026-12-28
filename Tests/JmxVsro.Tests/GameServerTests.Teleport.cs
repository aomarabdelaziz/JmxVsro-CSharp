using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.Tests;

// Phase 2 part 3 step (e1): the move of a player to another place (CGObjPC::MoveTo) as a server
// move through the lobby, and its entry at the target, on the local data.
internal static partial class GameServerTests
{
    public static void PlayerTeleport()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        FakeLobbyHost host = new() { SavePost = SaveJobPost.NotFilled };
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, LocalMapRefData());
        GameMainProcess main = new(services, _ => host);
        Game game = main.Game;
        host.Game = game;
        UseTestQuests(game);
        game.SelfServerIndex = 1;
        services.Log.Poster = _ => true;
        services.Saver = new RecordingSaver();
        services.Queries = new FakeShardQueries();
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        game.Worlds.FindWorld(1)!.CreateLayer(1, 0);
        game.Time.Start();
        host.Factory = (entry, data) =>
        {
            PlayerCharacter created = new(entry.Info.JID, data.Record!);
            created.Initialize(game.Map, game.ObjectIds.Allocate(), PlayerRef, created.RecordWorldID, PlayerCharacter.EnterLayer);
            created.Place = created.RecordPlace;
            Check(created.Load(data, new PlayerLoadContext(services.RefData, game.SkillLevels, 1f, host.LocalNow)), "player load");
            return created;
        };

        PlayerCharacter Login(byte byMode, uint dwJID, CharacterData data, uint dwRelay)
        {
            int nCharID = data.Record!.CharID;
            string name = data.Record.CharName16;
            main.OnPrepareUserReq(PrepareRequest(byMode, UserInfo(dwJID, (uint)nCharID)), dwRelay);
            main.Lobby.OnCharDataLoadingCompleted(dwJID, (uint)nCharID, data, true);
            Msg enterReq = new(GameOpcodes.EnterGameReq);
            enterReq.WriteUInt32(dwJID).WriteUInt16(0);
            enterReq.ReadPos = Msg.HeaderSize;
            main.OnEnterGameReq(enterReq, dwRelay + 1);
            PlayerCharacter entered = main.Lobby.Find(dwJID)!.Player!;
            Msg readyReq = new(GameOpcodes.ReadyToPlay);
            readyReq.WriteUInt32(dwJID);
            readyReq.ReadPos = Msg.HeaderSize;
            main.OnReadyToPlay(readyReq);
            Check(game.FindPlayerByJID(dwJID) == entered, name + " in the world: " + string.Join(" | ", diag.Logs.TakeLast(3)));
            return entered;
        }

        PlayerCharacter player = Login(1, 510, CharData(70, "Jumper"), 100);
        Vector3 target = new(500f, 0f, 500f);

        // Refused: region 0, a region without a reference row, a game server that does not run.
        game.ServerIndex.Collect([(7, "SR_GameServer")]);
        Check(!game.MovePlayer(player, 1, 1, 0, target, 2) && !game.MovePlayer(player, 1, 1, 999, target, 2), "region 0 / unknown region");
        Check(!game.MovePlayer(player, 1, 1, 25001, target, 2) && player.WorldState == PlayerWorldState.InWorld && player.Block != null, "the game server does not run");

        // This server runs (CMainProcess::OnServerBodyStateChanged adds it): the move takes the
        // player out with mode 2, the target is its next world and, world 1 being one to return
        // to, the place of its record.
        game.OnGameServerUp(7);
        Check(game.MovePlayer(player, 1, 1, 25001, target, 2), "moved");
        Check(player.WorldState == PlayerWorldState.Moving && player.Block == null && player.LifeState == 3, "out of the world, moving");
        Check(player.NextWorld is { WorldID: 1, LayerID: 1, RegionID: 25001, X: 500f, Y: 0f, Z: 500f }, "the next world");
        Check(player.Record.LatestRegion == 25001 && player.Record.PosX == 500f && player.Record.PosZ == 500f && player.Record.WorldID == 1, "the place of the record");

        // The next frame takes it out; the save resets the client (0x34B5 {region}); its 0x34B6
        // ends the save with 0x7005 {JID, 2, the move state}.
        host.Link.Sent.Clear();
        game.Update(0.05f);
        Check(game.PlayerCount == 0 && main.Lobby.Find(510) is { Mode: LoginMode.Move }, "a lobby entry of mode 2");
        Check(ClientMsg(host.Link.Sent.Single().Msg) is { Opcode: GameOpcodes.ResetClient } reset && reset.Payload.SequenceEqual(Bytes((ushort)25001)), "0x34B5 {25001}");
        Msg resetAck = new(0x34B6);
        resetAck.WriteUInt32(510);
        resetAck.ReadPos = Msg.HeaderSize;
        main.OnResetClientAck(resetAck);
        Msg moveState = new(0);
        player.WriteMoveState(moveState, LoginMode.Move);
        Check(host.ToShardManager.Last() is { Opcode: GameOpcodes.LogoutLobbyAck } done && Payload(done).SequenceEqual(Concat(Bytes(510u, LoginMode.Move), Payload(moveState))), "0x7005 {JID, 2, move state}");
        Check(Payload(moveState).AsSpan(0, 6).SequenceEqual(Bytes(1u | (1u << 16), (ushort)25001)), "the move state starts with the next world");

        // The shard manager sends it back here (mode 2): it enters at the saved place.
        CharacterData saved = CharData(70, "Jumper", 25001);
        saved.Record!.PosX = 500f;
        saved.Record.PosZ = 500f;
        PlayerCharacter back = Login(2, 510, saved, 110);
        Check(back.Region == game.Map.FindRegion(1, 25001) && back.Place.Position.X == 500f && back.Place.Position.Z == 500f, "entered at the target: " + back.Place.Position);

        // A world one cannot return to (the instance world 2): the record keeps its place.
        PlayerCharacter visitor = Login(1, 511, CharData(71, "Visitor"), 120);
        Check(game.MovePlayer(visitor, 2, 5, 25000, target, 3), "moved to world 2");
        Check(visitor.WorldState == PlayerWorldState.MovingDirect && visitor.NextWorld is { WorldID: 2, LayerID: 5, RegionID: 25000 }
              && visitor.Record.LatestRegion == 25000 && visitor.Record.PosX == 1000f && visitor.Record.WorldID == 1, "the record keeps its place");
        Check(!game.MovePlayer(back, 1, 0, 25000, target, 2) && diag.Asserts.SequenceEqual(["CGObjPC::MoveTo: layer 0"]), "layer 0 asserts");
    }
}
