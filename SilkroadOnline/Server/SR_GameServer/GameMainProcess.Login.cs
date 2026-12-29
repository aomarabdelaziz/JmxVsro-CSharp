using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The login of the players (MainProcess.cpp): the shard manager prepares a player (0x7802), the
/// client's agent server may switch its session (0x6208), the shard manager lets it enter (0x7803),
/// the client answers that it is ready (0x3012); and the logout (0x7804), the save's client reset
/// (0x34B6) and the packets the shard manager relays to a player (0x6903, 0x3D02, 0x3510).
/// </summary>
public sealed partial class GameMainProcess
{
    /// <summary>+423B0 m_Lobby.</summary>
    public Lobby Lobby { get; }

    /// <summary>The login handlers of g_aMainProcessHandler, in the order of the table.</summary>
    private void InitLoginHandlers()
    {
        On(GameOpcodes.SwitchSessionReq, OnSwitchSessionReq);
        On(GameOpcodes.PrepareUserReq, OnPrepareUserReq);
        On(GameOpcodes.EnterGameReq, OnEnterGameReq);
        On(GameOpcodes.ReadyToPlay, (msg, _) => OnReadyToPlay(msg));
        On(GameOpcodes.LogoutReq, OnLogoutReq);
    }

    /// <summary>The relays of the shard manager to the players and the client reset of a save.</summary>
    private void InitPlayerRelayHandlers()
    {
        On(GameOpcodes.ResetClientAck, (msg, _) => OnResetClientAck(msg));
        On(GameOpcodes.SetPCValue, (msg, _) => OnBillingExtra(msg));
        On(GameOpcodes.RelayToClient, (msg, _) => OnRelayMsgToClient(msg));
        On(GameOpcodes.OpenMarketSoldItem, (msg, _) => OnOpenMarketSoldItemNotice(msg));
    }

    /// <summary>The answer of the shard manager's login steps: {DWORD JID, BYTE 2, WORD error}.</summary>
    internal static Msg LoginError(ushort wOpcode, uint dwJID, ushort wError) =>
        new Msg(wOpcode).WriteUInt32(dwJID).WriteByte(2).WriteUInt16(wError);

    /// <summary>
    /// 0x6208 (agent): the client moved to another agent session; {1} when the entry is prepared with
    /// that client session, otherwise {2} and the entry is removed.
    /// </summary>
    internal void OnSwitchSessionReq(Msg msg, uint dwRelayID)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwSession = msg.ReadUInt32();
        byte byResult = 2;
        LobbyEntry? entry = Lobby.Find(dwJID);
        if (entry == null)
        {
            Diagnostics.Log(LogFlags.Warning, $"Trying to switch session, Failed to find LobbyEntry! [JID: {dwJID}]");
            Lobby.Remove(dwJID);
        }
        else if (entry.State != LobbyState.Prepared)
        {
            Diagnostics.Log(LogFlags.Warning, $"Trying to switch session, Invalid LOGIN sequence! [JID: {dwJID}]");
            Lobby.Remove(dwJID);
        }
        else if (entry.Info.ClientID != dwSession)
        {
            Diagnostics.Log(LogFlags.Warning, $"Trying to switch session, Client <--> Agent SessionID is different! [JID: {dwJID}]");
            Lobby.Remove(dwJID);
        }
        else
        {
            byResult = 1;
        }
        _host.ReplyToSession(msg.SessionId, dwRelayID, new Msg(GameOpcodes.SwitchSessionAck).WriteByte(byResult));
    }

    /// <summary>0x7802 (shard manager): a player is prepared in the lobby; only errors are answered here.</summary>
    internal void OnPrepareUserReq(Msg msg, uint dwRelayID)
    {
        byte byMode = msg.ReadByte();
        ushort wResult = Lobby.OnPrepareUser(msg, byMode, dwRelayID, out uint dwJID);
        if (wResult == LoginResult.Ok)
            return;
        if (dwJID == 0)
            Diagnostics.AssertFail("OnPrepareUserReq: JID 0");
        ReplyToShardManager(dwRelayID, LoginError(GameOpcodes.PrepareUserAck, dwJID, wResult));
    }

    /// <summary>0x34B6 (client): the client reset of a save was acknowledged; the save ends.</summary>
    internal void OnResetClientAck(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (Lobby.Find(dwJID) != null)
            Lobby.OnCharDataSavingCompleted(dwJID, true);
        else
            Diagnostics.Log(LogFlags.Warning, $"SR_RESET_CLIENT_ACK:: Can't find LobbyEntry! [JID: {dwJID}]");
    }

    /// <summary>
    /// 0x7803 (shard manager): the character data goes to the client. Mode 3 is answered at once; the
    /// logins keep the relay for the answer of 0x3012.
    /// </summary>
    internal void OnEnterGameReq(Msg msg, uint dwRelayID)
    {
        uint dwJID = msg.ReadUInt32();
        LobbyEntry? entry = Lobby.Find(dwJID);
        ushort wResult;
        if (entry == null)
        {
            Diagnostics.Log(LogFlags.Warning, $"SR_ENTERGAME_REQ:: Can't find LobbyEntry! [JID: {dwJID}]");
            wResult = LoginResult.NoEntry;
        }
        else
        {
            entry.LastTick = HostTick;
            byte byMode = entry.Mode;
            wResult = EnterGame(msg, entry);
            if (wResult == LoginResult.Ok)
            {
                if (byMode == 0xFF)
                {
                    Diagnostics.AssertFail("OnEnterGameReq: mode 0xFF");
                }
                else if (byMode == LoginMode.MoveDirect)
                {
                    ReplyToShardManager(dwRelayID, new Msg(GameOpcodes.EnterGameAck).WriteUInt32(dwJID).WriteByte(1).WriteByte(byMode));
                    return;
                }
                // EnterGame removed the entry of every mode but 1 / 2: it is looked up again (the
                // original writes the relay ID into the freed entry).
                if (Lobby.Find(dwJID) is { } waiting)
                    waiting.RelayID = dwRelayID;
                return;
            }
        }
        ReplyToShardManager(dwRelayID, LoginError(GameOpcodes.EnterGameAck, dwJID, wResult));
    }

    /// <summary>
    /// sub_403020: the 0x7803 step of a prepared player: the enter-game value, the character data to
    /// the client and, for a login, the check of the login world (modes 1 / 2 stay in the lobby until
    /// 0x3012); mode 3 enters the world at once. The entry leaves the lobby unless it waits for 0x3012.
    /// </summary>
    /// <remarks>
    /// A login (mode 1) into a siege world while the siege runs goes back to the return point
    /// (<see cref="EnterSiegeReturnPoint"/>). The server event data follow the enter world data (<see cref="Game.SendServerEventsForEnterGame"/>).
    /// </remarks>
    internal ushort EnterGame(Msg msg, LobbyEntry entry)
    {
        uint dwJID = entry.Info.JID;
        byte byMode = entry.Mode;
        ushort wResult;
        if (entry.State != LobbyState.Prepared)
        {
            Diagnostics.Log(LogFlags.Warning, "EnterGame:: Invalid LOGIN sequence!");
            wResult = LoginResult.BadSequence;
        }
        else if (entry.Player is not { } player)
        {
            Diagnostics.Log(LogFlags.Warning, $"LobbyEntry Character Instance Pointer is NULL!! [JID: {dwJID}]");
            wResult = LoginResult.NoEntry;
        }
        else
        {
            player.SetEnterGameValue(msg.ReadUInt16(), _services.MeterRate);
            if (byMode == LoginMode.Login && player.AllocClientMsg(GameOpcodes.CharDataBegin) is { } begin)
                player.SendClientMsg(begin.WriteByte(1));
            switch (byMode)
            {
                case LoginMode.Login:
                case LoginMode.Move:
                {
                    uint dwElapsed = unchecked(entry.LastTick - entry.PrepareTick);
                    if (dwElapsed > 60000)
                        Diagnostics.Log(LogFlags.Notify, $"[JID: {dwJID}]ElapsedTime Before MyCharacterData: {dwElapsed}ms");
                    entry.Elapsed = 0f;
                    entry.State = LobbyState.CharDataSent;
                    if (byMode == LoginMode.Login && Game.IsSiegeWorld(player.WorldID) && Game.Siege.IsSiegeRunning
                        && !EnterSiegeReturnPoint(player))
                    {
                        wResult = LoginResult.EnterWorldFailed;
                        break;
                    }
                    CheckLoginGameWorld(player, byMode);
                    player.PrepareEnterWorld(Game.PlayerDataBuffer, Game.LocalNow(), Game.PackageFlags, Game);
                    player.SendEnterWorldData(Game.Time);
                    Game.SendServerEventsForEnterGame(player);
                    return LoginResult.Ok;
                }
                case LoginMode.MoveDirect:
                    player.SendEnterWorldData(Game.Time);
                    if (Game.EnterWorld(entry))
                    {
                        wResult = LoginResult.Ok;
                        break;
                    }
                    LogInvalidPosition(player);
                    Diagnostics.Log(LogFlags.Warning, $"CMainProcess::EnterGame, Game::EnterWorld() failed!! [JID: {dwJID}]");
                    wResult = LoginResult.EnterWorldFailed;
                    break;
                case LoginMode.Logout:
                    Diagnostics.Log(LogFlags.Warning, $"WHO ARE YOU!!! [JID: {dwJID}]");
                    Diagnostics.AssertFail("EnterGame: mode 4");
                    wResult = LoginResult.BadSequence;
                    break;
                default:
                    wResult = LoginResult.Ok;
                    break;
            }
        }
        Lobby.Remove(dwJID);
        return wResult;
    }

    /// <summary>
    /// The login world of a login (mode 1): a player its world does not let in goes to the world's
    /// entry point (none of the worlds ported so far has one: asserted). An unknown world asserts.
    /// </summary>
    /// <remarks>The original passes the player's region ID as the layer; the port passes its layer.</remarks>
    private void CheckLoginGameWorld(PlayerCharacter player, byte byMode)
    {
        if (byMode != LoginMode.Login)
            return;
        if (Game.Worlds.FindWorld(player.WorldID) is not { } world)
        {
            Diagnostics.AssertFail("CheckLoginGameWorld: no world");
            Diagnostics.Log(LogFlags.FatalToFile, $"invalidate GameWorld ID = {player.Name} [JID:{player.JID}, CharID:{player.CharID}]");
            return;
        }
        if (world.CheckEnter(player, player.LayerID) == 1)
            return;
        if (world.TryGetEntryPoint(player, out _, out NavMesh.NavPlace place))
            player.Place = place;
        else
            Diagnostics.AssertFail("CheckLoginGameWorld: no entry point");
    }

    /// <summary>
    /// MainProcess.cpp:430: a login into a running siege's world: the player's return point, refused
    /// for no region, a region the reference data lack or a world the player cannot return to;
    /// otherwise the player and its record take it (sub_4E0410, BackupData 0x80).
    /// </summary>
    /// <remarks>
    /// CGameWorldMgr::OnLoginInSiegeWorld only looks the fortress up
    /// (<see cref="World.Siege.SiegeFortressManager.FortressIDOfWorld"/>) and is not kept.
    /// </remarks>
    private bool EnterSiegeReturnPoint(PlayerCharacter player)
    {
        player.GetReturnPoint(Game, out ushort wRegion, out System.Numerics.Vector3 pos, out ushort wWorld);
        if (wRegion == 0 || _services.RefData.FindRegion(wRegion) == null || !Game.Worlds.CanReturnTo(wWorld))
            return false;
        player.SetLoginPosition(pos, wRegion, wWorld);
        Backup(player, PlayerCharacter.SaveParts.Record);
        return true;
    }

    private static void LogInvalidPosition(PlayerCharacter? player)
    {
        if (player is { CharID: not 0 })
            Diagnostics.Log(LogFlags.Fatal, $"Char Login Failed(Invalid Pos): {player.Name}");
    }

    /// <summary>
    /// 0x3012 (client): the client is ready; the player enters the game world and the 0x7803 relay of
    /// the shard manager gets its answer (or 0xB003 goes unrelayed without one).
    /// </summary>
    internal void OnReadyToPlay(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwRelayID = 0;
        byte byMode = 0;
        ushort wResult;
        LobbyEntry? entry = Lobby.Find(dwJID);
        if (entry != null)
        {
            byMode = entry.Mode;
            uint dwNow = HostTick;
            entry.LastTick = dwNow;
            uint dwElapsed = unchecked(dwNow - entry.PrepareTick);
            if (dwElapsed > 60000)
                Diagnostics.Log(LogFlags.Notify, $"[JID: {dwJID}]ElapsedTime Before ReadyToPlay: {dwElapsed}ms");
            dwRelayID = entry.RelayID;
            if (entry.State == LobbyState.CharDataSent)
            {
                if (Game.EnterWorld(entry))
                {
                    wResult = LoginResult.Ok;
                }
                else
                {
                    LogInvalidPosition(entry.Player);
                    Diagnostics.Log(LogFlags.Warning, $"SR_READY_TO_PLAY, Game::EnterWorld() failed!! [JID: {dwJID}]");
                    wResult = LoginResult.EnterWorldFailed;
                }
            }
            else
            {
                Diagnostics.Log(LogFlags.Warning, $"SR_READY_TO_PLAY, Invalid LOGIN sequence!! [JID: {dwJID}]");
                wResult = LoginResult.BadSequence;
            }
        }
        else
        {
            Diagnostics.Log(LogFlags.Warning, $"SR_READY_TO_PLAY, can't find LobbyEntry!! [JID: {dwJID}]");
            wResult = LoginResult.NoEntry;
        }
        Lobby.Remove(dwJID);
        Msg reply = wResult == LoginResult.Ok
            ? new Msg(GameOpcodes.EnterGameAck).WriteUInt32(dwJID).WriteByte(1).WriteByte(byMode)
            : LoginError(GameOpcodes.EnterGameAck, dwJID, wResult);
        if (dwRelayID != 0)
            ReplyToShardManager(dwRelayID, reply);
        else
            _host.SendToShardManager(reply);
    }

    /// <summary>
    /// 0x7804 (shard manager): logout. A player still in the lobby is dropped (0x7005 {JID, 4}); one in
    /// the world starts the logout countdown without the save flag (CGObjPC::Logout(FALSE): 5 s, 20 s
    /// when not safe, 60 s with trade goods; the trade and stall close) and the answer is 0xB004
    /// {JID, 1}. The countdown's end tells the shard manager and disconnects the player
    /// (<see cref="Game.FinishLogout"/>), so a character stays in the world for the countdown.
    /// </summary>
    internal void OnLogoutReq(Msg msg, uint dwRelayID)
    {
        uint dwJID = msg.ReadUInt32();
        Msg reply;
        if (Lobby.Detach(dwJID) is { } entry)
        {
            entry.Destroy(Game.RemoveObject, HostTick);
            reply = new Msg(GameOpcodes.LogoutLobbyAck).WriteUInt32(dwJID).WriteByte(LoginMode.Logout);
        }
        else
        {
            if (Game.FindPlayerByJID(dwJID) is { } player)
            {
                player.Logout(Game.SkillEngine, false);
                Game.CloseTradeAndStall(player);
            }
            reply = new Msg(GameOpcodes.LogoutAck).WriteUInt32(dwJID).WriteByte(1);
        }
        ReplyToShardManager(dwRelayID, reply);
    }

    /// <summary>0x6903 (shard manager): a DWORD of the player (+0x2300, <see cref="PlayerCharacter.BillingExtra"/>).</summary>
    internal void OnBillingExtra(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwValue = msg.ReadUInt32();
        if (Game.FindPlayerByJID(dwJID) is { } player)
            player.BillingExtra = dwValue;
    }

    /// <summary>0x3D02 (shard manager): a packet for the player's client, {DWORD JID, WORD opcode, payload}.</summary>
    internal void OnRelayMsgToClient(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        ushort wOpcode = msg.ReadUInt16();
        if (Game.FindPlayerByJID(dwJID) is not { } player || player.AllocClientMsg(wOpcode) is not { } outMsg)
        {
            msg.SkipRemaining();
            return;
        }
        outMsg.WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        player.SendClientMsg(outMsg);
    }

    /// <summary>0x3510 (shard manager): an item of the player's open market was sold (<see cref="Game.OnOpenMarketSoldItemNotice"/>).</summary>
    internal void OnOpenMarketSoldItemNotice(Msg msg) => Game.OnOpenMarketSoldItemNotice(msg);

    /// <summary>CMainProcess::SendRelayReply to the shard manager's session.</summary>
    private void ReplyToShardManager(uint dwRelayID, Msg reply) => _host.ReplyToShardManager(dwRelayID, reply);

    /// <summary>CMainProcess::GetBodySession (0x402bf0): the session of the cord to the running body, 0 otherwise.</summary>
    private static uint GetBodySession(ushort wBodyID)
    {
        if (ServerArch.FindBody(wBodyID) is not { State: 5 })
            return 0;
        return ServerArch.FindRoute(wBodyID)?.SessionId ?? 0;
    }

    /// <summary>
    /// AQ_CharDataSaver::Alloc + Init: the save job of the parts <paramref name="nMask"/> of the
    /// player, owned by the main task; null when there is nothing to save.
    /// </summary>
    internal CharDataSaveJob? CreateSaveJob(PlayerCharacter player, int nMask) =>
        CharDataSaveJob.Create(MainTask, Services.Queries, Lobby, Game.FindPlayerByJID,
                               player, nMask, Game.CountQuery);

    /// <inheritdoc/>
    public bool Backup(PlayerCharacter player, int nMask)
    {
        player.PrepareBackup();
        return CreateSaveJob(player, nMask) is { } job && PostSaveJob(job);
    }

    /// <summary>
    /// GameDBJob_Post (job, 1): the save job to the second overlap task (asserted without one); a
    /// job that is not posted goes back to its pool. CMainProcess::PostJobToTask calls the job's
    /// OnPost first: AQ_CharDataSaver::OnPost makes the player of the JID busy (async query 1)
    /// until the answer (<see cref="PlayerCharacter.OnAsyncQueryResult"/>).
    /// </summary>
    /// <remarks>
    /// Deviation: a job the task refuses frees the player again (the original leaves the flag set),
    /// as the port's other jobs do.
    /// </remarks>
    internal bool PostSaveJob(CharDataSaveJob job)
    {
        ProcessTask? task = OverlapTasks[1];
        if (task == null)
            Diagnostics.AssertFail("GameDBJob_Post: no overlap task 1");
        PlayerCharacter? player = task != null ? Game.FindPlayerByJID(job.JID) : null;
        player?.SetAsyncQueryPending(1);
        if (task != null && PostJobToTask(job, task))
            return true;
        player?.SetAsyncQueryPending(0);
        job.ReturnToPool();
        return false;
    }

    /// <summary>The lobby's view of the main process.</summary>
    private sealed class MainLobbyHost(GameMainProcess main) : ILobbyHost
    {
        private readonly IAgentLink _agentLink = new NetEngineAgentLink();

        public uint TickCount => TickNow();
        public DateTime LocalNow => main.Game.LocalNow();
        public IAgentLink? AgentLink => _agentLink;
        public uint GetAgentSession(ushort wAgentServerID) => GetBodySession(wAgentServerID);
        public bool IsPlaying(uint dwJID) => main.Game.Commands.Find(dwJID) != null || main.Game.FindPlayerByJID(dwJID) != null;

        /// <summary>
        /// CLobby::LoadCharData (sub_437710): the load job of the entry on the first overlap task, owned
        /// by the main task (asserted without one).
        /// </summary>
        public bool PostCharDataLoad(LobbyEntry entry)
        {
            if (main.MainTask == null)
                Diagnostics.AssertFail("CMainProcess::GetMainTask: no main task");
            CharacterLoader loader = new(main.Services.Queries, main.Services.RefData, main.Game.CountQuery);
            CharDataLoadJob job = CharDataLoadJob.Create(main.MainTask, loader, main.Lobby, entry.Info.JID, entry.Info.CharID);
            ProcessTask? task = main.OverlapTasks[0];
            if (task == null)
                Diagnostics.AssertFail("CLobby::LoadCharData: no overlap task");
            if (main.PostJobToTask(job, task))
                return true;
            job.ReturnToPool();
            return false;
        }

        /// <summary>
        /// The save of sub_437BC0: an AQ_CharDataSaver of every part of the player; none when there
        /// is nothing to save, else posted to the second overlap task. The running cool times go to
        /// the same task before it, so their rows are there before the next load.
        /// </summary>
        public SaveJobPost PostCharDataSave(PlayerCharacter player)
        {
            player.CoolTimes.SaveRunningCoolTimes(main.Game, player);
            CharDataSaveJob? job = main.CreateSaveJob(player, PlayerCharacter.SaveParts.All);
            if (job == null)
                return SaveJobPost.NotFilled;
            return main.PostSaveJob(job) ? SaveJobPost.Posted : SaveJobPost.Failed;
        }

        public PlayerCharacter? CreatePlayer(LobbyEntry entry, CharacterData data) =>
            data.Record != null ? main.Game.CreatePlayer(entry.Info.JID, data, entry.Request) : null;

        public void RemovePlayer(PlayerCharacter player) => main.Game.RemoveObject(player);
        /// <summary>CGObjPC::BackupData (-1, 0): the ExpOffset check, then a save of every part.</summary>
        public void BackupPlayer(PlayerCharacter player) => main.Backup(player, PlayerCharacter.SaveParts.All);
        public void ReplyToSession(uint dwSession, uint dwRelayID, Msg reply) => main.SendRelayReply(dwSession, dwRelayID, reply);
        public void ReplyToShardManager(uint dwRelayID, Msg reply) => main.SendRelayReply(main.ShardManagerSession, dwRelayID, reply);
        public void SendToShardManager(Msg msg) => main.SendToShardManager(msg);
    }
}
