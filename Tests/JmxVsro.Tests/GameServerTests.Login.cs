using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The login of SR_GameServer (Phase 2, part 2, step a): the login data, the command sources, the
// lobby (prepare, load, save, stale entries), the login handlers of the main process and a player
// entering and leaving the world of the local map.
internal static partial class GameServerTests
{
    private const ushort TestAgentServer = 11;
    private const uint TestAgentSession = 501;
    private const uint TestClientID = 77;

    // The lobby's view of a game server: it records what the lobby sends and lets the test answer
    // the jobs.
    private sealed class FakeLobbyHost : ILobbyHost
    {
        public uint Tick = 1000;
        public readonly RecordingLink Link = new();
        public readonly HashSet<uint> Playing = [];
        public readonly List<LobbyEntry> Loads = [];
        public readonly List<PlayerCharacter> Saves = [], Removed = [], Backups = [];
        public readonly List<(uint Session, uint Relay, Msg Msg)> Replies = [];
        public readonly List<Msg> ToShardManager = [];
        public bool LoadPosts = true;
        public SaveJobPost SavePost = SaveJobPost.Posted;
        public Game? Game;
        public Func<LobbyEntry, CharacterData, PlayerCharacter?>? Factory;
        public ReferenceData RefData = new();

        public uint TickCount => Tick;
        public DateTime LocalNow => new(2026, 12, 25, 10, 30, 15);
        public IAgentLink? AgentLink => Link;
        public uint GetAgentSession(ushort wAgentServerID) => wAgentServerID == TestAgentServer ? TestAgentSession : 0;
        public bool IsPlaying(uint dwJID) =>
            Playing.Contains(dwJID) || Game?.FindPlayerByJID(dwJID) != null || Game?.Commands.Find(dwJID) != null;
        public bool PostCharDataLoad(LobbyEntry entry)
        {
            Loads.Add(entry);
            return LoadPosts;
        }
        public SaveJobPost PostCharDataSave(PlayerCharacter player)
        {
            Saves.Add(player);
            return SavePost;
        }
        public PlayerCharacter? CreatePlayer(LobbyEntry entry, CharacterData data) =>
            Factory != null ? Factory(entry, data) : LoadedPlayer(entry.Info.JID, data, RefData, LocalNow, entry.Request);
        public void RemovePlayer(PlayerCharacter player)
        {
            Removed.Add(player);
            Game?.RemoveObject(player);
        }
        public void BackupPlayer(PlayerCharacter player) => Backups.Add(player);
        public void ReplyToSession(uint dwSession, uint dwRelayID, Msg reply) => Replies.Add((dwSession, dwRelayID, reply));
        public void ReplyToShardManager(uint dwRelayID, Msg reply) => Replies.Add((0, dwRelayID, reply));
        public void SendToShardManager(Msg msg) => ToShardManager.Add(msg);
    }

    // The payload of a message the code under test built.
    private static byte[] Payload(Msg msg) => msg.Data.AsSpan(Msg.HeaderSize, msg.WritePos - Msg.HeaderSize).ToArray();

    // The payload bytes of DWORD / BYTE / WORD values, in order.
    private static byte[] Bytes(params object[] values)
    {
        Msg msg = new(0);
        foreach (object value in values)
        {
            switch (value)
            {
                case uint dw: msg.WriteUInt32(dw); break;
                case ushort w: msg.WriteUInt16(w); break;
                case byte b: msg.WriteByte(b); break;
                default: throw new ArgumentException("type " + value.GetType());
            }
        }
        return Payload(msg);
    }

    private static GameUserInfo UserInfo(uint dwJID, uint dwCharID, ushort wAgent = TestAgentServer) => new()
    {
        JID = dwJID, CharID = dwCharID, AgentServerID = wAgent, ClientID = TestClientID, Byte14 = 4, SecLevel = 3, Byte16 = 6, Dword18 = 0x18181818,
    };

    // A 0x7802 request {mode, login data, move state[, party, party matching]} ready to be read after
    // the mode. The move state of a login is the shard manager's {1, 0}; of a move {mode, one value
    // {7, 1}, the billing DWORD 0x55, no buy-back}.
    private static Msg PrepareRequest(byte byMode, GameUserInfo info, uint dwParty = 0, uint dwMatching = 0)
    {
        Msg msg = new(GameOpcodes.PrepareUserReq);
        msg.WriteByte(byMode);
        info.Write(msg);
        if (byMode is LoginMode.Move or LoginMode.MoveDirect)
        {
            msg.WriteByte(LoginMode.Move).WriteByte(1).WriteUInt32(7).WriteByte(1).WriteUInt32(0x55).WriteByte(0);
            msg.WriteUInt32(dwParty).WriteUInt32(dwMatching);
        }
        else
        {
            msg.WriteByte(1).WriteUInt32(0);
        }
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    // The 0x7802 request as the lobby gets it (the main process read the mode).
    private static Msg LobbyRequest(byte byMode, GameUserInfo info, uint dwParty = 0, uint dwMatching = 0)
    {
        Msg msg = PrepareRequest(byMode, info, dwParty, dwMatching);
        msg.ReadByte();
        return msg;
    }

    // The character data of a load: the record and what a player needs to be made (the trijob, the
    // chest information, the client configuration value).
    private static CharacterData CharData(int nCharID, string name, short wRegion = 25000)
    {
        CharacterData data = new()
        {
            Record = new InstancePC
            {
                CharID = nCharID, RefObjID = 1907, CharName16 = name, HP = 200, LatestRegion = wRegion, PosX = 1000f, PosY = 0f, PosZ = 1000f, WorldID = 1, InventorySize = 45,
            },
            Trijob = new InstanceCharTrijob { CharID = nCharID },
            ChestInfo = new InstanceChestInfo(),
        };
        data.ClientConfigs.Add(new InstanceClientConfig { CharID = nCharID });
        return data;
    }

    // A player that took the character data (no game object yet), as Game.CreatePlayer makes it.
    private static PlayerCharacter LoadedPlayer(uint dwJID, CharacterData data, ReferenceData refData, DateTime now, Msg? moveState = null)
    {
        PlayerCharacter player = new(dwJID, data.Record!);
        Check(player.Load(data, new PlayerLoadContext(refData, new SkillLevels(refData), 1f, now, MoveState: moveState)), "player load");
        return player;
    }

    public static void GameUserInfoRead()
    {
        using DiagScope diag = new();
        GameUserInfo sent = UserInfo(1234, 42);
        sent.Extra[0x100] = 0xAB;
        sent.SetExtra(4, [1, 2, 3, 4]);
        Msg msg = new(0x7802);
        sent.Write(msg);
        Check(msg.WritePos - Msg.HeaderSize == 4 + 4 + 2 + 4 + 3 + GameUserInfo.ExtraSize + 4, "0x121 bytes");
        msg.ReadPos = Msg.HeaderSize;
        GameUserInfo got = new();
        got.Read(msg);
        Check(msg.UnreadSize == 0, "read to the end");
        Check(got.JID == 1234 && got.CharID == 42 && got.AgentServerID == TestAgentServer && got.ClientID == TestClientID, "ids");
        Check(got.Byte14 == 4 && got.SecLevel == 3 && got.Byte16 == 6 && got.Dword18 == 0x18181818 && got.Extra[0x100] == 0xAB, "bytes and tail");
        Check(got.AgentSession == 0, "the agent session is not in the packet");

        Span<uint> values = stackalloc uint[4];
        Check(!got.TryGetExtra(3, values), "kind 3 not set");
        Check(got.TryGetExtra(4, values) && values.SequenceEqual(new uint[] { 1, 2, 3, 4 }), "kind 4 values");
        got.ClearExtra(4);
        Check(!got.TryGetExtra(4, values) && diag.Asserts.Count == 0, "kind 4 cleared");
        got.TryGetExtra(5, values);
        Check(diag.Asserts.Count == 1, "kind 5 asserts");
    }

    public static void CommandDispatch()
    {
        CommandDispatcher dispatcher = new();
        PlayerCharacter player = new(9, new InstancePC());
        CommandSource source = new(player, UserInfo(9, 1), 100);
        Check(dispatcher.Add(source) && !dispatcher.Add(source) && dispatcher.Find(9) == source, "one source per JID");

        Msg cmd = new(0x7021);
        cmd.WriteUInt16(0x0102).WriteUInt32(9);
        cmd.ReadPos = Msg.HeaderSize;
        dispatcher.Dispatch(cmd);
        Check(source.Count == 1 && cmd.Retained && cmd.UnreadSize == 2, "queued without its trailing JID");

        Msg stranger = new(0x7021);
        stranger.WriteUInt16(5).WriteUInt32(10);
        stranger.ReadPos = Msg.HeaderSize;
        dispatcher.Dispatch(stranger);
        Check(stranger.UnreadSize == 0 && !stranger.Retained && source.Count == 1, "no source: skipped");

        Msg tiny = new(0x7021);
        tiny.WriteUInt16(5);
        tiny.ReadPos = Msg.HeaderSize;
        dispatcher.Dispatch(tiny);
        Check(tiny.UnreadSize == 0 && source.Count == 1, "too short: skipped");

        CommandSource limited = new(player, UserInfo(11, 1), 100) { MaxQueue = 0 };
        dispatcher.Add(limited);
        Msg full = new(0x7021);
        full.WriteUInt32(11);
        full.ReadPos = Msg.HeaderSize;
        dispatcher.Dispatch(full);
        Check(limited.Count == 0 && !full.Retained, "a full queue skips the packet");

        source.ProcessCmds();
        Check(source.Count == 0 && cmd.UnreadSize == 0, "processed and skipped");
        source.Destroy(dispatcher);
        Check(source.Owner == null && dispatcher.Find(9) == null && dispatcher.Count == 1, "destroyed: out of the dispatcher");
    }

    public static void LobbyLogin()
    {
        using DiagScope diag = new();
        FakeLobbyHost host = new();
        Lobby lobby = new(host);

        // No running agent server: 0x418, nothing kept.
        Check(lobby.OnPrepareUser(LobbyRequest(1, UserInfo(100, 42, 99)), 1, 33, out uint dwJID) == LoginResult.NoAgentSession && dwJID == 100, "no agent: 0x418");
        Check(lobby.Count == 0 && diag.Logs.Contains("PrepareForUserLogin:: AgentServerSessionID doesn't exsist! [JID: 100]"), "logged, no entry");

        // The entry is made and its data requested.
        Msg request = LobbyRequest(1, UserInfo(100, 42));
        Check(lobby.OnPrepareUser(request, 1, 33, out _) == LoginResult.Ok, "prepared");
        LobbyEntry entry = lobby.Find(100)!;
        Check(entry.State == LobbyState.Loading && entry.RelayID == 33 && entry.Mode == 1 && entry.PrepareTick == 1000, "entry state");
        Check(entry.Info.AgentSession == TestAgentSession && host.Loads.Single() == entry && request.Retained, "agent session, load posted, packet kept");

        // The same JID again: refused, and the entry already there goes as well (as in the original).
        Check(lobby.OnPrepareUser(LobbyRequest(1, UserInfo(100, 42)), 1, 34, out _) == LoginResult.Duplicated, "duplicated: 0x411");
        Check(lobby.Count == 0 && diag.Logs.Contains("Lobby Entry LOGIN Duplicated!!. [JID: 100]"), "both gone");

        host.Playing.Add(101);
        Check(lobby.OnPrepareUser(LobbyRequest(1, UserInfo(101, 43)), 1, 35, out _) == LoginResult.Duplicated
              && diag.Logs.Contains("On playing user is trying to enter lobby!!. [JID: 101]"), "a playing JID: 0x411");

        host.LoadPosts = false;
        Check(lobby.OnPrepareUser(LobbyRequest(1, UserInfo(102, 44)), 1, 36, out _) == LoginResult.LoadFailed && lobby.Count == 0, "load not posted: 0x417");
        host.LoadPosts = true;

        // The character is made from the data: 0xB002 {JID, 1} through the relay.
        lobby.OnPrepareUser(LobbyRequest(1, UserInfo(100, 42)), 1, 37, out _);
        CharacterData data = CharData(42, "Tester");
        InstancePC record = data.Record!;
        lobby.OnCharDataLoadingCompleted(100, 42, data, true);
        entry = lobby.Find(100)!;
        Check(host.Replies.Last() is { Relay: 37 } r && r.Msg.Opcode == GameOpcodes.PrepareUserAck && Payload(r.Msg).SequenceEqual(Bytes(100u, (byte)1)), "0xB002 {JID, 1}");
        Check(entry.State == LobbyState.Prepared && entry.Player!.Record == record && data.Record == null, "prepared with the record");
        PlayerCharacter prepared = entry.Player!;
        Check(prepared.Client == new ClientAddress(TestAgentSession, TestClientID) && prepared.UserInfo == entry.Info && prepared.Link == host.Link, "command source");

        // A second completion does not fit the sequence: 0x40E, the entry goes.
        lobby.OnCharDataLoadingCompleted(100, 42, CharData(42, "Tester"), true);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(100u, (byte)2, LoginResult.BadSequence)) && lobby.Count == 0, "0x40E");
        Check(host.Removed.Single().Record == record, "the character left the game with the entry");

        // Mode 2 reads the party after the character is made.
        lobby.OnPrepareUser(LobbyRequest(2, UserInfo(103, 45), 0x5000, 0x6000), 2, 38, out _);
        lobby.OnCharDataLoadingCompleted(103, 45, CharData(45, "Mover"), true);
        Check(lobby.Find(103) is { PartyID: 0x5000, PartyMatchingID: 0x6000, State: LobbyState.Prepared }, "party of mode 2");
        Check(lobby.Find(103)?.Player is { BillingExtra: 0x55 } moved && moved.MoveValues.TryGetValue(7, out var value) && value == (7u, (byte)1)
              && moved.BuyBackList.Items.Count == 0, "the move state of mode 2 read before the party");

        // A failed load, and a load without a record.
        lobby.OnPrepareUser(LobbyRequest(1, UserInfo(104, 46)), 1, 39, out _);
        lobby.OnCharDataLoadingCompleted(104, 46, new CharacterData(), false);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(104u, (byte)2, LoginResult.LoadFailed)) && lobby.Find(104) == null, "failed load: 0x417");
        lobby.OnPrepareUser(LobbyRequest(1, UserInfo(105, 47)), 1, 40, out _);
        lobby.OnCharDataLoadingCompleted(105, 47, new CharacterData(), true);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(105u, (byte)2, LoginResult.LoadFailed)) && lobby.Find(105) == null, "no record: 0x417");
        Check(diag.Logs.Contains("CharDataLoadingCompleted:: Char Loading is succeeded but pointer is NULL!! [JID: 105, CharID: 47]"), "logged");
        lobby.OnCharDataLoadingCompleted(999, 1, new CharacterData(), true);
        Check(host.Replies.Count == 5, "an unknown JID is ignored (five loads answered)");
    }

    public static void LobbyStaleAndAgent()
    {
        using DiagScope diag = new();
        FakeLobbyHost host = new();
        Lobby lobby = new(host);
        foreach (uint dwJID in new uint[] { 200, 201, 202 })
        {
            lobby.OnPrepareUser(LobbyRequest(1, UserInfo(dwJID, dwJID)), 1, dwJID, out _);
            lobby.OnCharDataLoadingCompleted(dwJID, dwJID, CharData((int)dwJID, "P" + dwJID), true);
        }
        lobby.Find(200)!.State = LobbyState.CharDataSent;
        lobby.RemoveStalePlayers(200f);
        Check(lobby.Count == 3, "200 s: kept");
        lobby.RemoveStalePlayers(101f);
        Check(lobby.Find(200) == null && lobby.Count == 2 && diag.Logs.Contains("CLobby::StalePlayer clear! [JID: 200]"), "past 300 s in state 2: dropped");
        Check(host.Removed.Count == 1, "its character left the game");

        lobby.Find(201)!.State = LobbyState.Saving;
        lobby.OnAgentServerClosed(TestAgentServer);
        Check(lobby.Count == 1 && lobby.Find(201) != null, "the agent's entries go, a saving player stays");
    }

    public static void LobbySave()
    {
        using DiagScope diag = new();
        FakeLobbyHost host = new();
        Lobby lobby = new(host);

        PlayerCharacter Player(uint dwJID)
        {
            PlayerCharacter player = new(dwJID, CharData((int)dwJID, "S" + dwJID, 24999).Record!);
            player.AttachCommandSource(new CommandSource(player, UserInfo(dwJID, dwJID), 1), host.Link);
            return player;
        }

        // A logout whose save job cannot be filled: done at once, 0x7005 {JID, 4}.
        host.SavePost = SaveJobPost.NotFilled;
        PlayerCharacter quitter = Player(300);
        quitter.WorldState = PlayerWorldState.LoggedOut;
        Check(lobby.OnPlayerLeftWorld(quitter), "completed at once");
        Check(host.ToShardManager.Single() is { Opcode: GameOpcodes.LogoutLobbyAck } m && Payload(m).SequenceEqual(Bytes(300u, LoginMode.Logout)), "0x7005 {JID, 4}");
        Check(lobby.Count == 0 && host.Removed.Single() == quitter, "the entry and the character are gone");
        Check(quitter.Record.LastLogout.ToDateTime() == new DateTime(2026, 12, 25, 10, 30, 15), "last logout");

        // A move to another server: saved, the client reset (0x34B5 {region}), then 0x7005 {JID, 2}.
        host.SavePost = SaveJobPost.Posted;
        PlayerCharacter mover = Player(301);
        mover.WorldState = PlayerWorldState.Moving;
        Check(lobby.OnPlayerLeftWorld(mover) && lobby.Find(301) is { State: LobbyState.Saving, Mode: LoginMode.Move }, "saving");
        lobby.OnCharDataSaved(301, true);
        Check(ClientMsg(host.Link.Sent.Single().Msg) is { Client: TestClientID, Opcode: GameOpcodes.ResetClient } reset && reset.Payload.SequenceEqual(Bytes((ushort)24999)),
            "0x34B5 {region} to the client");
        Check(lobby.Find(301) != null, "the save waits for 0x34B6");
        lobby.OnCharDataSavingCompleted(301, true);
        Msg moveState = new(0);
        mover.WriteMoveState(moveState, LoginMode.Move);
        Check(Payload(host.ToShardManager.Last()).SequenceEqual(Concat(Bytes(301u, LoginMode.Move), Payload(moveState))) && lobby.Count == 0 && host.Removed.Last() == mover,
            "0x7005 {JID, 2, the move state}");
        Check(Payload(moveState).Length == 18 + 1 + 1 + 4 + 1, "the move state of mode 2: the next world, the mode, no values, the billing DWORD, no buy-back");

        // A failed save of a move ends with {JID, 4}.
        PlayerCharacter failed = Player(302);
        failed.WorldState = PlayerWorldState.MovingDirect;
        lobby.OnPlayerLeftWorld(failed);
        lobby.OnCharDataSavingCompleted(302, false);
        Check(Payload(host.ToShardManager.Last()).SequenceEqual(Bytes(302u, LoginMode.Logout)), "failed save: {JID, 4}");

        // The task refuses the job: the data is backed up and the player dropped.
        host.SavePost = SaveJobPost.Failed;
        PlayerCharacter refused = Player(303);
        Check(!lobby.OnPlayerLeftWorld(refused), "not posted");
        Check(host.Backups.Single() == refused && Payload(host.ToShardManager.Last()).SequenceEqual(Bytes(303u, LoginMode.Logout)), "backup, {JID, 4}");
        Check(lobby.Count == 0 && host.Removed.Last() == refused, "dropped");
        Check(diag.Asserts.Count == 0, "no asserts");
    }

    public static void MainLoginHandlers()
    {
        using DiagScope diag = new();
        FakeLobbyHost host = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData());
        GameMainProcess main = new(services, _ => host);
        host.Game = main.Game;
        UseTestQuests(main.Game);
        Check(services.Lobby == main.Lobby, "the lobby is a service");

        Msg Request(ushort wOpcode, params object[] values)
        {
            Msg msg = new(wOpcode);
            msg.WriteBytes(Bytes(values));
            msg.ReadPos = Msg.HeaderSize;
            msg.SessionId = 900;
            return msg;
        }

        // 0x7802 answers only errors.
        main.OnPrepareUserReq(PrepareRequest(1, UserInfo(400, 50, 99)), 61);
        Check(host.Replies.Single() is { Relay: 61 } e && e.Msg.Opcode == GameOpcodes.PrepareUserAck && Payload(e.Msg).SequenceEqual(Bytes(400u, (byte)2, LoginResult.NoAgentSession)), "0xB002 error");
        main.OnPrepareUserReq(PrepareRequest(1, UserInfo(400, 50)), 62);
        Check(host.Replies.Count == 1 && main.Lobby.Find(400) != null, "prepared: no answer yet");
        main.Lobby.OnCharDataLoadingCompleted(400, 50, CharData(50, "Hero"), true);

        // 0x6208: the client session must match.
        main.OnSwitchSessionReq(Request(GameOpcodes.SwitchSessionReq, 400u, TestClientID), 63);
        Check(host.Replies.Last() is { Session: 900, Relay: 63 } s && s.Msg.Opcode == GameOpcodes.SwitchSessionAck && Payload(s.Msg).SequenceEqual(Bytes((byte)1)), "switch: {1}");

        // 0x7803 of an unknown JID; then the login: 0xB001 {1} and 0x3020 to the client, no answer.
        main.OnEnterGameReq(Request(GameOpcodes.EnterGameReq, 401u, (ushort)0), 64);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(401u, (byte)2, LoginResult.NoEntry)), "0x407");
        int nReplies = host.Replies.Count;
        main.OnEnterGameReq(Request(GameOpcodes.EnterGameReq, 400u, (ushort)0), 65);
        LobbyEntry entry = main.Lobby.Find(400)!;
        Check(host.Replies.Count == nReplies && entry.State == LobbyState.CharDataSent && entry.RelayID == 65, "waits for 0x3012 with the new relay");
        Check(host.Link.Sent.Select(x => ClientMsg(x.Msg).Opcode).SequenceEqual(new ushort[]
            { GameOpcodes.CharDataBegin, GameOpcodes.CharDataStart, GameOpcodes.CharData, GameOpcodes.CharDataEnd, PlayerCharacter.MsgEnterWorldData }), "0xB001, 0x34A5, 0x3013, 0x34A6, 0x3020");
        Check(ClientMsg(host.Link.Sent[0].Msg).Payload.SequenceEqual(Bytes((byte)1)) && ClientMsg(host.Link.Sent[1].Msg).Payload.Length == 0
              && ClientMsg(host.Link.Sent[3].Msg).Payload.Length == 0 && ClientMsg(host.Link.Sent[4].Msg).Payload.Length == 8, "payloads");
        main.OnEnterGameReq(Request(GameOpcodes.EnterGameReq, 400u, (ushort)0), 66);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(400u, (byte)2, LoginResult.BadSequence)) && main.Lobby.Find(400) == null, "a second 0x7803: 0x40E, removed");

        // 0x3012 without an entry goes to the shard manager without a relay.
        main.OnReadyToPlay(Request(GameOpcodes.ReadyToPlay, 400u));
        Check(host.ToShardManager.Last() is { Opcode: GameOpcodes.EnterGameAck } a && Payload(a).SequenceEqual(Bytes(400u, (byte)2, LoginResult.NoEntry)), "0x3012: 0x407 unrelayed");

        // 0x3012 before 0x7803: 0x40E through the entry's relay.
        main.OnPrepareUserReq(PrepareRequest(1, UserInfo(402, 51)), 67);
        main.Lobby.OnCharDataLoadingCompleted(402, 51, CharData(51, "Early"), true);
        main.OnReadyToPlay(Request(GameOpcodes.ReadyToPlay, 402u));
        Check(host.Replies.Last() is { Relay: 67 } b && Payload(b.Msg).SequenceEqual(Bytes(402u, (byte)2, LoginResult.BadSequence)) && main.Lobby.Count == 0, "0x3012 early: 0x40E");

        // 0x7804: a lobby entry is dropped, a JID not in the lobby is logged out.
        main.OnPrepareUserReq(PrepareRequest(1, UserInfo(403, 52)), 68);
        main.OnLogoutReq(Request(GameOpcodes.LogoutReq, 403u), 69);
        Check(host.Replies.Last() is { Relay: 69 } c && c.Msg.Opcode == GameOpcodes.LogoutLobbyAck && Payload(c.Msg).SequenceEqual(Bytes(403u, LoginMode.Logout)), "0x7005 {JID, 4}");
        main.OnLogoutReq(Request(GameOpcodes.LogoutReq, 404u), 70);
        Check(host.Replies.Last().Msg.Opcode == GameOpcodes.LogoutAck && Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(404u, (byte)1)), "0xB004 {JID, 1}");

        // The relays of a player not in the world are skipped.
        Msg relay = Request(GameOpcodes.RelayToClient, 405u, (ushort)0x3026, (byte)1, (byte)2);
        main.OnRelayMsgToClient(relay);
        Check(relay.UnreadSize == 0, "0x3D02 skipped");
        // The empty reference data has no worlds: the siege world test of a login and the login
        // world check assert, as in the original.
        Check(diag.Asserts.All(a => a is "CheckLoginGameWorld: no world" || a.StartsWith("CGameWorldMgr::IsSiegeWorld: world ", StringComparison.Ordinal)), "no other asserts: " + string.Join(" | ", diag.Asserts));
    }

    // A player logs in on the map of the local data: 0x7802, the load, 0x7803, 0x3012 put it into
    // the world; 0x7804 and the next frame take it out and the save ends the lobby entry.
    public static void LoginOnLocalMap()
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
        List<LogWriteJob> charLogs = [];
        services.Log.Poster = job => { charLogs.Add(job); return true; };
        RecordingSaver saver = new();
        services.Saver = saver;
        FakeShardQueries shardDb = new();
        services.Queries = shardDb;
        Check(game.Worlds.Initialize(services.RefData, ServerIndexOf(7), 7) && game.Map.Initialize(LocalDataRoot), "map");
        GameWorldLayer layer = game.Worlds.FindWorld(1)!.CreateLayer(1, 0)!;
        game.Time.Start();
        // The local reference data has no characters: the player is made on the test's reference object.
        host.Factory = (entry, data) =>
        {
            PlayerCharacter player = new(entry.Info.JID, data.Record!);
            player.Initialize(game.Map, game.ObjectIds.Allocate(), PlayerRef, player.RecordWorldID, PlayerCharacter.EnterLayer);
            player.Place = player.RecordPlace;
            Check(player.Load(data, new PlayerLoadContext(services.RefData, game.SkillLevels, 1f, host.LocalNow)), "player load");
            return player;
        };

        main.OnPrepareUserReq(PrepareRequest(1, UserInfo(500, 60)), 81);
        main.Lobby.OnCharDataLoadingCompleted(500, 60, CharData(60, "Walker"), true);
        Msg enter = new(GameOpcodes.EnterGameReq);
        enter.WriteUInt32(500).WriteUInt16(0);
        enter.ReadPos = Msg.HeaderSize;
        main.OnEnterGameReq(enter, 82);
        PlayerCharacter player = main.Lobby.Find(500)!.Player!;
        Msg ready = new(GameOpcodes.ReadyToPlay);
        ready.WriteUInt32(500);
        ready.ReadPos = Msg.HeaderSize;
        main.OnReadyToPlay(ready);

        Check(host.Replies.Last() is { Relay: 82 } r && r.Msg.Opcode == GameOpcodes.EnterGameAck && Payload(r.Msg).SequenceEqual(Bytes(500u, (byte)1, (byte)1)),
            "0xB003 {JID, 1, 1}: " + string.Join(" | ", diag.Logs.TakeLast(3)));
        Check(main.Lobby.Count == 0 && game.FindPlayerByJID(500) == player && game.FindPlayerByName("Walker") == player && game.FindPlayerByCharID(60) == player, "in the game's maps");
        Check(game.FindObject(player.GameID) == player && game.Commands.Find(500) == player.CommandSource && player.IsSpawnedForClient, "an object, in the dispatcher, in the world");
        Check(player.Region == game.Map.FindRegion(1, 25000) && player.Block!.GetLayer(1)!.Players.ContainsKey(player.GameID) && layer.Users[500] == player, "in its region, block and layer");
        string area = player.Region!.Ref!.AreaName;
        Check(charLogs.Single().Entry is CharLogEntry { CharID: 60, Operation: CharLogOperation.EnterWorld } entryLog
              && entryLog.MakeQuery() == $"{{CALL _ADDLOGCHAR (60,9,0,0,'{area}(0x61a8) ({(int)player.Place.Position.X}, {(int)player.Place.Position.Z})','0')}}", "the character log of the entry (operation 9): " + string.Join(" | ", charLogs.Select(j => j.Entry?.MakeQuery())));

        // A second login of the same account is refused while it plays.
        main.OnPrepareUserReq(PrepareRequest(1, UserInfo(500, 60)), 83);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(500u, (byte)2, LoginResult.Duplicated)), "playing: 0x411");

        // The player stands elsewhere in its region; leaving the world stores the place in the record.
        var moved = player.Place;
        moved.Position = moved.Position with { X = moved.Position.X + 3f, Z = moved.Position.Z - 2f };
        player.Place = moved;
        player.Record.ClearAllDirty();

        // Logout: 0xB004 at once and the countdown (CGObjPC::Logout(FALSE), 5 s for a safe player);
        // its end tells the shard manager (0x7808 {0x300A, JID}), the next frame takes the player
        // out and the save ends with 0x7005.
        List<Msg> toShard = [];
        game.ShardManagerSender = m => { toShard.Add(m); return true; };
        Msg logout = new(GameOpcodes.LogoutReq);
        logout.WriteUInt32(500);
        logout.ReadPos = Msg.HeaderSize;
        main.OnLogoutReq(logout, 84);
        Check(Payload(host.Replies.Last().Msg).SequenceEqual(Bytes(500u, (byte)1)), "0xB004");
        Check(player.WorldState == PlayerWorldState.LoggingOut && player.LogoutCountdown == PlayerCharacter.LogoutSeconds
              && game.FindPlayerByJID(500) == player, "counting down, still in the world");
        for (int i = 0; i < 40 && game.PlayerCount != 0; ++i)
            game.Update(0.5f);
        Check(game.Commands.Find(500) == null, "out of the dispatcher");
        Check(toShard.Any(m => m.Opcode == GameOpcodes.ShardRelay && Payload(m).SequenceEqual(Bytes(GameOpcodes.LogoutNotice, 500u))), "0x7808 {0x300A, JID}");
        Check(game.PlayerCount == 0 && game.ObjectCount == 0 && game.ObjectIds.Count == 0 && layer.Users.Count == 0, "out of the game");
        Check(player.Block == null && host.Saves.Single() == player && host.Removed.Single() == player, "left its block; saved and removed");
        Check(host.ToShardManager.Last() is { Opcode: GameOpcodes.LogoutLobbyAck } m && Payload(m).SequenceEqual(Bytes(500u, LoginMode.Logout)), "0x7005 {JID, 4}");
        Check(player.Record.PosX == moved.Position.X && player.Record.PosZ == moved.Position.Z && player.Record.LatestRegion == 25000
              && player.Record.WorldID == 1 && player.Record.IsDirty(5), "the place went into the record (group 5)");
        Check(saver.Calls.Single() == (player, 12) && player.LifeState == 3, "the disconnect saved the parts 12 (the COS) and set life state 3");

        PlayerCharacter Login(uint dwJID, int nCharID, string name, uint dwRelay)
        {
            main.OnPrepareUserReq(PrepareRequest(1, UserInfo(dwJID, (uint)nCharID)), dwRelay);
            main.Lobby.OnCharDataLoadingCompleted(dwJID, (uint)nCharID, CharData(nCharID, name), true);
            Msg enterReq = new(GameOpcodes.EnterGameReq);
            enterReq.WriteUInt32(dwJID).WriteUInt16(0);
            enterReq.ReadPos = Msg.HeaderSize;
            main.OnEnterGameReq(enterReq, dwRelay + 1);
            PlayerCharacter entered = main.Lobby.Find(dwJID)!.Player!;
            Msg readyReq = new(GameOpcodes.ReadyToPlay);
            readyReq.WriteUInt32(dwJID);
            readyReq.ReadPos = Msg.HeaderSize;
            main.OnReadyToPlay(readyReq);
            Check(game.FindPlayerByJID(dwJID) == entered, name + " in the world");
            return entered;
        }

        // The shard manager is gone: the player is saved (all parts), then disconnected (the parts 12).
        saver.Calls.Clear();
        PlayerCharacter runner = Login(501, 61, "Runner", 90);
        game.OnShardManagerClosed();
        Check(saver.Calls.SequenceEqual([(runner, -1), (runner, 12)]) && runner.WorldState == PlayerWorldState.LoggedOut, "saved and disconnected");
        game.Update(0.05f);
        Check(game.PlayerCount == 0, "taken out by the next frame");

        // The shutdown: the statements of the players in the world run at once; every object is released.
        PlayerCharacter sitter = Login(502, 62, "Sitter", 92);
        sitter.Record.Owner = OwnedCharTable();
        sitter.ChestInfo!.Owner = SaveTable(InstanceChestInfo.Table);
        sitter.Record.ClearAllDirty();
        sitter.Record.SetHP(150);
        diag.Logs.Clear();
        game.Shutdown();
        Check(shardDb.Statements.SequenceEqual(["EXEC UPDATE _CHAR SET HP=150,MP=0 WHERE CharID=62"]), "shutdown statements: " + string.Join(" | ", shardDb.Statements));
        Check(diag.Logs.SequenceEqual(["Start CharactorData Backup! [Query count: 1]", "CharData Backup completed!!! [Done/Total ==> 1/1]"]), "shutdown logs: " + string.Join(" | ", diag.Logs));
        Check(game.PlayerCount == 0 && game.ObjectCount == 0 && game.ObjectIds.Count == 0 && sitter.Record.Owner == null && game.FindPlayerByName("Sitter") == null,
              "every object released");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    // A _CHAR table with exactly the columns of the description (the owner of a record to save).
    private static DBTable OwnedCharTable() => SaveTable(InstancePC.Table);
}
