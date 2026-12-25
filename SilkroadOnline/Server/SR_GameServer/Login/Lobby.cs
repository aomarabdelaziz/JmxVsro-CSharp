using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Login;

/// <summary>
/// The loaded data of a character (PCData, PCData.cpp): what AQ_CharDataLoader read for the
/// lobby. This step has the <c>_Char</c> record; the inventories, skills, masteries, quests and the
/// rest of the loader come with the next step of part 2.
/// </summary>
public sealed class CharacterData
{
    /// <summary>m_pRecord: the <c>_Char</c> row, null when the load produced none.</summary>
    public InstancePC? Record { get; set; }

    /// <summary>PCData::Clear: the character took the data.</summary>
    public void Clear() => Record = null;
}

/// <summary>What became of a save job (CLobby::OnPCLeftWorld).</summary>
public enum SaveJobPost
{
    /// <summary>The job is on its task; it completes the save later.</summary>
    Posted,
    /// <summary>The job could not be filled: the save completes at once (as succeeded).</summary>
    NotFilled,
    /// <summary>The task refused the job.</summary>
    Failed,
}

/// <summary>
/// What the lobby needs from the game server around it: the cords, the jobs, the game. The main
/// process provides it (<see cref="GameMainProcess"/>); tests use a fake.
/// </summary>
public interface ILobbyHost
{
    /// <summary>GetTickCount.</summary>
    uint TickCount { get; }
    /// <summary>GM_GetLocalTimestamp: the local time.</summary>
    DateTime LocalNow { get; }
    /// <summary>The agent link the players' client messages go out on.</summary>
    IAgentLink? AgentLink { get; }
    /// <summary>CMainProcess::GetBodySession (0x402bf0): the session to the running agent server, 0 without one.</summary>
    uint GetAgentSession(ushort wAgentServerID);
    /// <summary>The JID has a command source, or a player in the world (CLobby::CanEnter).</summary>
    bool IsPlaying(uint dwJID);
    /// <summary>
    /// CLobby::LoadCharData (sub_437710): the AQ_CharDataLoader job of the entry on the first overlap
    /// task; it ends in <see cref="Lobby.OnCharDataLoadingCompleted"/>. False when it is not posted.
    /// </summary>
    bool PostCharDataLoad(LobbyEntry entry);
    /// <summary>AQ_CharDataSaver on the second overlap task; it ends in <see cref="Lobby.OnCharDataSaved"/>.</summary>
    SaveJobPost PostCharDataSave(PlayerCharacter player);
    /// <summary>CGObjFactory::CreateNPC (0x00010001): the character of the loaded data, null when it fails.</summary>
    PlayerCharacter? CreatePlayer(LobbyEntry entry, CharacterData data);
    /// <summary>CGame::RemoveObject (sub_417090): the character leaves the game and lets its game ID go.</summary>
    void RemovePlayer(PlayerCharacter player);
    /// <summary>CGObj::BackupData (-1, 0): the character's data is kept for a later save.</summary>
    void BackupPlayer(PlayerCharacter player);
    /// <summary>CMainProcess::SendRelayReply to a session (the agent server of 0x6208).</summary>
    void ReplyToSession(uint dwSession, uint dwRelayID, Msg reply);
    /// <summary>CMainProcess::SendRelayReply to the shard manager.</summary>
    void ReplyToShardManager(uint dwRelayID, Msg reply);
    /// <summary>CMainProcess::SendToShardManager.</summary>
    void SendToShardManager(Msg msg);
}

/// <summary>
/// The lobby of the game server (CLobby, Lobby.cpp; a member of CMainProcess): the players the shard
/// manager sent here (0x7802) until they are in the game world (0x3012) or logged out, and the
/// players that left the world while their data is saved.
/// </summary>
/// <remarks>
/// The original catches exceptions while an entry is deleted (stale entries, the end of a save) and
/// erases the entry anyway; an exception here is a bug of the port and is not caught.
/// </remarks>
public sealed class Lobby(ILobbyHost host)
{
    private readonly Dictionary<uint, LobbyEntry> _entries = [];

    /// <summary>The players in the lobby.</summary>
    public int Count => _entries.Count;
    /// <summary>The entries (the GUI lists them).</summary>
    public IReadOnlyCollection<LobbyEntry> Entries => _entries.Values;

    /// <summary>sub_4024B0: the entry of the JID, null without one.</summary>
    public LobbyEntry? Find(uint dwJID) => _entries.GetValueOrDefault(dwJID);

    /// <summary>sub_402510: the entry of the JID taken out of the lobby (not destroyed), null without one.</summary>
    public LobbyEntry? Detach(uint dwJID) => _entries.Remove(dwJID, out LobbyEntry? entry) ? entry : null;

    /// <summary>sub_4372C0: every entry is destroyed.</summary>
    public void Clear()
    {
        foreach (LobbyEntry entry in _entries.Values)
            DestroyEntry(entry);
        _entries.Clear();
    }

    /// <summary>sub_437370: the entry of the JID is destroyed; false without one.</summary>
    public bool Remove(uint dwJID)
    {
        if (!_entries.Remove(dwJID, out LobbyEntry? entry))
            return false;
        DestroyEntry(entry);
        return true;
    }

    /// <summary>
    /// sub_437410: <see cref="LoginResult.Ok"/>, or <see cref="LoginResult.Duplicated"/> when the JID
    /// is in the lobby already or playing.
    /// </summary>
    public ushort CanEnter(uint dwJID)
    {
        if (_entries.ContainsKey(dwJID))
        {
            Diagnostics.Log(LogFlags.Fatal, $"Lobby Entry LOGIN Duplicated!!. [JID: {dwJID}]");
            return LoginResult.Duplicated;
        }
        if (host.IsPlaying(dwJID))
        {
            Diagnostics.Log(LogFlags.Fatal, $"On playing user is trying to enter lobby!!. [JID: {dwJID}]");
            return LoginResult.Duplicated;
        }
        return LoginResult.Ok;
    }

    /// <summary>sub_4376A0: false when the JID has an entry already.</summary>
    public bool Enter(LobbyEntry entry) => _entries.TryAdd(entry.Info.JID, entry);

    /// <summary>
    /// sub_4374C0: the 0x7802 request after its mode: the entry is made and its character data
    /// requested (<see cref="LoginResult.Ok"/>), otherwise the error; <paramref name="dwJID"/> gets the
    /// JID of the request. On every error but a failed entry the JID's entry is removed (also the one
    /// already in the lobby when the JID was refused).
    /// </summary>
    public ushort OnPrepareUser(Msg msg, byte byMode, uint dwRelayID, out uint dwJID)
    {
        GameUserInfo info = new();
        info.Read(msg);
        info.AgentSession = host.GetAgentSession(info.AgentServerID);
        dwJID = info.JID;

        ushort wResult;
        if (info.AgentSession == 0)
        {
            Diagnostics.Log(LogFlags.Warning, $"PrepareForUserLogin:: AgentServerSessionID doesn't exsist! [JID: {info.JID}]");
            wResult = LoginResult.NoAgentSession;
        }
        else if ((wResult = CanEnter(info.JID)) != LoginResult.Ok)
        {
            Diagnostics.Log(LogFlags.Warning, $"PrepareForUserLogin:: CanEnterLobby Failed!! [JID: {dwJID}]");
        }
        else
        {
            LobbyEntry entry = new();
            string? error = null;
            if (!entry.Create(msg, info, byMode, host.TickCount))
                error = "PrepareForUserLogin:: LobbyEntry::Create Failed!! [JID: {0}]";
            else if (!Enter(entry))
                error = "PrepareForUserLogin:: EnterLobby Failed! [JID: {0}]";
            if (error != null)
            {
                Diagnostics.Log(LogFlags.Warning, string.Format(error, dwJID));
                DestroyEntry(entry);
                return LoginResult.EntryFailed;
            }
            entry.RelayID = dwRelayID;
            if (Find(dwJID) is { } entered && host.PostCharDataLoad(entered))
                return LoginResult.Ok;
            Diagnostics.Log(LogFlags.Warning, $"PrepareForUserLogin:: _LoadCharData Failed!!! [JID: {dwJID}]");
            wResult = LoginResult.LoadFailed;
        }
        Remove(info.JID);
        return wResult;
    }

    /// <summary>
    /// sub_437780 (AQ_CharDataLoader slots 7 / 8): the character of the loaded data with its command
    /// source (modes 2 and 3 read the party from the 0x7802 packet); 0xB002 {JID, 1} or
    /// {JID, 2, error} through the relay of the entry. An entry that failed is removed.
    /// </summary>
    public void OnCharDataLoadingCompleted(uint dwLoaderJID, uint dwCharID, CharacterData data, bool bSucceeded)
    {
        LobbyEntry? entry = Find(dwLoaderJID);
        if (entry == null)
            return;

        uint dwJID = entry.Info.JID;
        uint dwRelayID = entry.RelayID;
        ushort wResult;
        if (entry.State != LobbyState.Loading)
        {
            Diagnostics.Log(LogFlags.Warning, $"CharDataLoadingCompleted:: It's not working by LOGIN sequence [JID: {dwJID}]");
            wResult = LoginResult.BadSequence;
        }
        else if (!bSucceeded)
        {
            Diagnostics.Log(LogFlags.Warning, $"CharDataLoadingCompleted:: CharData loading failed![JID: {dwJID}, CharID: {dwCharID}]");
            wResult = LoginResult.LoadFailed;
        }
        else
        {
            wResult = CreatePlayer(entry, data, dwCharID);
        }

        Msg reply = new(GameOpcodes.PrepareUserAck);
        reply.WriteUInt32(dwJID);
        if (wResult == LoginResult.Ok)
            reply.WriteByte(1);
        else
            reply.WriteByte(2).WriteUInt16(wResult);
        host.ReplyToShardManager(dwRelayID, reply);
        if (wResult != LoginResult.Ok)
            Remove(dwJID);
    }

    // The success branch of sub_437780. (The command source cannot fail to initialise here; the
    // original's failure branches of CCmdSrcNet::Init are kept as the failed attach.)
    private ushort CreatePlayer(LobbyEntry entry, CharacterData data, uint dwCharID)
    {
        uint dwJID = entry.Info.JID;
        if (data.Record == null)
        {
            Diagnostics.Log(LogFlags.Warning, $"CharDataLoadingCompleted:: Char Loading is succeeded but pointer is NULL!! [JID: {dwJID}, CharID: {dwCharID}]");
            return LoginResult.LoadFailed;
        }
        PlayerCharacter? player = host.CreatePlayer(entry, data);
        if (player == null)
        {
            Diagnostics.Log(LogFlags.Warning, $"CharDataLoadingCompleted:: Create Char Instance failed!![JID: {dwJID}, CharID: {dwCharID}]");
            return LoginResult.LoadFailed;
        }
        if (entry.Mode is LoginMode.Move or LoginMode.MoveDirect && entry.Request is { } request)
        {
            entry.PartyID = request.ReadUInt32();
            entry.PartyMatchingID = request.ReadUInt32();
        }
        entry.Player = player;
        data.Clear();
        CommandSource source = new(player, entry.Info, host.TickCount);
        if (!player.AttachCommandSource(source, host.AgentLink))
        {
            Diagnostics.Log(LogFlags.Warning, $"CharDataLoadingCompleted:: Char CommandSource Attach failed![JID: {dwJID}, CharID: {dwCharID}]");
            return LoginResult.LoadFailed;
        }
        entry.State = LobbyState.Prepared;
        entry.Elapsed = 0f;
        return LoginResult.Ok;
    }

    /// <summary>
    /// CLobby::_RemoveStalePlayers (0x437A50): the entries that waited longer than 300 s for 0x3012
    /// (state 2) are destroyed.
    /// </summary>
    public void RemoveStalePlayers(float fElapsed)
    {
        List<uint>? stale = null;
        foreach ((uint dwJID, LobbyEntry entry) in _entries)
        {
            if (entry.State == LobbyState.CharDataSent && entry.AddElapsed(fElapsed))
                (stale ??= []).Add(dwJID);
        }
        if (stale == null)
            return;
        foreach (uint dwJID in stale)
        {
            Diagnostics.Log(LogFlags.Warning, $"CLobby::StalePlayer clear! [JID: {dwJID}]");
            Remove(dwJID);
        }
    }

    /// <summary>
    /// sub_437BC0 (CGame::OnPCDisconnected): the player left the game world. It becomes an entry of
    /// state 3 (mode 2 / 3 from its transfer state, else 4) whose data is saved; true when the save
    /// was posted (or completed at once), false when the player was dropped with 0x7005 {JID, 4}.
    /// </summary>
    public bool OnPlayerLeftWorld(PlayerCharacter player)
    {
        uint dwJID = player.JID;
        byte byMode = player.WorldState switch
        {
            PlayerWorldState.Moving => LoginMode.Move,
            PlayerWorldState.MovingDirect => LoginMode.MoveDirect,
            _ => LoginMode.Logout,
        };

        LobbyEntry entry = new();
        bool bOwnEntry = true;     // destroyed below unless the lobby took it
        if (entry.CreateForPlayer(player, byMode, host.TickCount))
        {
            player.Record.LastLogout = DBTimestamp.FromDateTime(host.LocalNow) with { Fraction = 0 };
            if (CanEnter(dwJID) == LoginResult.Ok && Enter(entry))
            {
                bOwnEntry = false;
                switch (host.PostCharDataSave(player))
                {
                    case SaveJobPost.Posted:
                        return true;
                    case SaveJobPost.NotFilled:
                        OnCharDataSaved(dwJID, true);
                        return true;
                }
            }
        }

        host.BackupPlayer(player);
        host.SendToShardManager(new Msg(GameOpcodes.LogoutLobbyAck).WriteUInt32(dwJID).WriteByte(LoginMode.Logout));
        if (bOwnEntry)
        {
            // The entry of a repeated call can hold the same player already owned by the lobby.
            if (Find(dwJID)?.Player == player)
                entry.Player = null;
            DestroyEntry(entry);
        }
        else
        {
            Remove(dwJID);
        }
        return false;
    }

    /// <summary>
    /// sub_437DE0 (AQ_CharDataSaver slots 7 / 8): the data of the JID was saved. A player of mode 1 .. 3
    /// first gets 0x34B5 (reset the client; its answer 0x34B6 ends the save), the others end it at once.
    /// </summary>
    public void OnCharDataSaved(uint dwJID, bool bSucceeded)
    {
        LobbyEntry? entry = Find(dwJID);
        if (entry == null || entry.State == LobbyState.CharDataSent)
            return;
        if (entry.State != LobbyState.Saving)
            Diagnostics.Log(LogFlags.Fatal, $"CharDataSavingCompleted : Entry State is not LOBBYUSER_STATE_WAITFOR_DATA_SAVING [{(int)entry.State}]");
        PlayerCharacter? player = entry.Player;
        if (player == null || entry.Mode == LoginMode.Logout)
        {
            OnCharDataSavingCompleted(dwJID, bSucceeded);
            return;
        }
        Msg? msg = player.AllocClientMsg(GameOpcodes.ResetClient);
        if (msg == null)
            return;
        msg.WriteUInt16(unchecked((ushort)player.Record.LatestRegion));
        player.SendClientMsg(msg);
    }

    /// <summary>
    /// CharDataSavingCompleted (0x437E80): the entry leaves the lobby; 0x7005 {JID, mode} with the move
    /// state of the player (modes but 4), or {JID, 4}; then the entry is destroyed.
    /// </summary>
    public void OnCharDataSavingCompleted(uint dwJID, bool bSucceeded)
    {
        LobbyEntry? entry = Detach(dwJID);
        if (entry == null)
            return;
        PlayerCharacter? player = entry.Player;
        Msg msg = new(GameOpcodes.LogoutLobbyAck);
        msg.WriteUInt32(dwJID);
        if (bSucceeded && player != null)
        {
            byte byMode = entry.Mode;
            msg.WriteByte(byMode);
            if (byMode != LoginMode.Logout)
                player.WriteMoveState(msg, byMode);
        }
        else
        {
            msg.WriteByte(LoginMode.Logout);
        }
        host.SendToShardManager(msg);
        DestroyEntry(entry);
    }

    /// <summary>sub_437FC0: the entries of the agent server that are not players of the world (state 3) are destroyed.</summary>
    public void OnAgentServerClosed(ushort wAgentServerID)
    {
        List<uint>? lost = null;
        foreach ((uint dwJID, LobbyEntry entry) in _entries)
        {
            if (entry.State != LobbyState.Saving && entry.Info.AgentServerID == wAgentServerID)
                (lost ??= []).Add(dwJID);
        }
        if (lost == null)
            return;
        foreach (uint dwJID in lost)
            Remove(dwJID);
    }

    private void DestroyEntry(LobbyEntry entry) => entry.Destroy(host.RemovePlayer, host.TickCount);
}
