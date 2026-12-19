using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Users;

/// <summary>A user as the module window shows it.</summary>
public readonly record struct UserView(uint JID, string Account, uint CharID, string CharName, uint State,
                                       ushort AgentBodyID, ushort GameServerBodyID, ushort PlayTime);

/// <summary>
/// The users of the shard (CClientManager, ClientManager.cpp / ClientManagerWorld1.cpp;
/// CMainProcess + 0x421B8). Owned by the main process thread; the module window reads a
/// snapshot (<see cref="GetSnapshot"/>).
/// </summary>
public sealed class ClientManager(ShardServices services)
{
    /// <summary>The client sessions of one 0x2206 message.</summary>
    public const int KickPerMsg = 500;

    private readonly Dictionary<uint, User> _byJID = [];        // +0BC
    private readonly Dictionary<string, User> _byName = new(StringComparer.Ordinal);    // +0E4
    private readonly Dictionary<uint, User> _byCharID = [];     // +10C
    private readonly HashSet<User> _users = [];                 // +134 every user
    private readonly Lock _viewLock = new();

    /// <summary>The number of users (the size of the JID map).</summary>
    public int Count => _byJID.Count;

    /// <summary>The users by JID.</summary>
    public IReadOnlyDictionary<uint, User> ByJID => _byJID;

    /// <summary>CClientManager::FindUserByJID (0x404380).</summary>
    public User? FindUserByJID(uint dwJID) => _byJID.GetValueOrDefault(dwJID);

    /// <summary>CClientManager::FindUserByCharName (0x4043f0).</summary>
    public User? FindUserByCharName(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The CharID map (filled by <see cref="RegisterCharacter"/>).</summary>
    public User? FindUserByCharID(uint dwCharID) => _byCharID.GetValueOrDefault(dwCharID);

    /// <summary>
    /// A user in the JID, name and CharID maps (its login info set), as OnPrepareUser and
    /// RegisterCharacter would put it. Not in the original: a hook for the tests.
    /// </summary>
    internal void AddUserForTest(User user)
    {
        lock (_viewLock)
        {
            _byJID.Add(user.LoginInfo.JID, user);
            _users.Add(user);
            if (user.LoginInfo.CharName.Length != 0)
                _byName.TryAdd(user.LoginInfo.CharName, user);
            if (user.LoginInfo.CharID != 0)
                _byCharID.TryAdd(user.LoginInfo.CharID, user);
        }
    }

    /// <summary>GetUserField244ByJID: the character count, -1 without user.</summary>
    public int GetCharCountByJID(uint dwJID) => _byJID.TryGetValue(dwJID, out User? user) ? user.CharCount : -1;

    /// <summary>UserCall_42A6A0: CUser::DeleteCharTemporal of the user (asserts without user).</summary>
    public bool DeleteCharTemporal(uint dwJID, string name)
    {
        User? user = FindUserByJID(dwJID);
        if (user == null)
        {
            Diagnostics.AssertFail("CClientManager::DeleteCharTemporal: no user");
            return false;
        }
        return user.DeleteCharTemporal(name);
    }

    /// <summary>
    /// CClientManager::OnPrepareUser (0x404450): the 0x6204 request {DWORD JID, DWORD client
    /// session, BYTE, BYTE GM level, string account, DWORD, BYTE, 6 bytes, WORD play time}.
    /// 0x411 for a JID that is logged in, 0x40F when the session is not a running server body,
    /// 0x414 when the shard is full (GM levels allowed by the IP groups excepted), 0x412 when the
    /// characters do not load. The JID is returned in any case.
    /// </summary>
    public ushort OnPrepareUser(Msg msg, out uint dwJID)
    {
        dwJID = msg.ReadUInt32();
        if (_byJID.TryGetValue(dwJID, out User? existing))
        {
            uint dwState = existing.State;
            Log.Printf(LogFlags.Warning,
                $"DUPLICATED user is trying to LOGIN[jid: {dwJID}, name: {existing.LoginInfo.CharName}, state: {dwState}-{UserStates.Step(dwState)}]");
            return ShardResults.PrepareDuplicated;
        }

        UserLoginInfo info = new() { JID = dwJID, AgentSessionID = msg.SessionId };
        info.AgentBodyID = ShardMainProcess.GetServerBodyIDIfRunning(msg.SessionId);
        if (info.AgentBodyID == 0)
            return ShardResults.PrepareBody;
        info.ClientSessionID = msg.ReadUInt32();
        info.B014 = msg.ReadByte();
        info.GMLevel = msg.ReadByte();
        info.AccountID = msg.ReadString();
        info.Dw018 = msg.ReadUInt32();
        info.B016 = msg.ReadByte();
        msg.ReadBytes(info.AddressBlock);
        info.PlayTime = msg.ReadUInt16();

        ushort wMaxUser = ServerArch.SelfBody?.Shard?.MaxUser ?? 0;
        if (_byJID.Count >= wMaxUser && !services.GMLevels.HasGMLevelForIP(info.GMLevel))
            return ShardResults.PrepareMaxUser;

        List<InstanceUser?> charIds = [];
        if (ShardDbQueries.BindUserRecords(services.Db, charIds, dwJID) <= 0)
            ShardDbQueries.AddNewUser(services.Db, dwJID, info.AccountID, charIds);
        User user = new(services);
        bool bLoaded = user.LoadCharacters(charIds, info);
        ShardDbQueries.FreeUserRecords(services.Db, charIds);
        if (!bLoaded)
        {
            user.Reset();
            return ShardResults.PrepareCreate;
        }
        lock (_viewLock)
        {
            _byJID.Add(dwJID, user);
            _users.Add(user);
        }
        return ShardResults.Ok;
    }

    /// <summary>
    /// CClientManager::RegisterCharacter: selects the character for the 0x7802 enter; mode 1
    /// registers the name and the CharID.
    /// </summary>
    public bool RegisterCharacter(User user, string? name, byte byMode, Msg extra, out ushort wResult)
    {
        bool bResult = user.SelectCharacter(name, extra, byMode, out wResult);
        if (bResult && byMode == 1)
        {
            lock (_viewLock)
            {
                _byName.TryAdd(name ?? string.Empty, user);
                _byCharID.TryAdd(user.LoginInfo.CharID, user);
            }
        }
        return bResult;
    }

    /// <summary>CClientManager::RemoveUserByJID (0x404e60).</summary>
    public bool RemoveUserByJID(uint dwJID)
    {
        if (!_byJID.TryGetValue(dwJID, out User? user))
            return false;
        ReleaseUser(user);
        lock (_viewLock)
            _byJID.Remove(dwJID);
        return true;
    }

    /// <summary>
    /// CClientManager::ReleaseUser (0x404ee0): the logout of a user in game is logged (event 6);
    /// the user leaves the name, CharID and user maps and is reset (the JID map entry stays
    /// with the caller).
    /// </summary>
    public void ReleaseUser(User user)
    {
        if (user.LoginInfo.GameServerSession != 0)
            ShardDbQueries.AddLogChar(services.Db, (int)user.LoginInfo.CharID, 0, null, 6, (int)user.LoginInfo.Dw018);
        lock (_viewLock)
        {
            _byName.Remove(user.LoginInfo.CharName);
            _byCharID.Remove(user.LoginInfo.CharID);
        }
        user.Reset();
        bool bFound;
        lock (_viewLock)
            bFound = _users.Remove(user);
        if (!bFound)
            Diagnostics.AssertFail("CClientManager::ReleaseUser: unknown user");
    }

    /// <summary>
    /// CClientManager::OnServerDisconnected (0x405110, CMainProcess::vf42): a game server or an
    /// agent server went away.
    /// </summary>
    public void OnServerDisconnected(ServerCord cord, ServerBody? peer)
    {
        if (peer == null)
            return;
        if (peer.Module == ServerArch.FindModuleByName("SR_GameServer"))
            OnGameServerDown(cord);
        else if (peer.Module == ServerArch.FindModuleByName("AgentServer"))
            OnAgentServerDown(cord);
    }

    /// <summary>
    /// CClientManager::OnGameServerDown (0x405150): the users on the game server (or switching
    /// away from it) are released; their agents close the clients (0x2206, at most 500 sessions
    /// a message, the agents in session order).
    /// </summary>
    public void OnGameServerDown(ServerCord cord)
    {
        SortedDictionary<uint, List<uint>> kick = [];
        uint dwSession = cord.SessionId;
        List<uint> removed = [];
        foreach ((uint dwJID, User user) in _byJID)
        {
            if (user.LoginInfo.GameServerSession != dwSession
                && !(user.LoginInfo.PrevGameServerSession == dwSession && user.StateKind == 1))
            {
                continue;
            }
            uint dwAgent = user.LoginInfo.AgentSessionID;
            if (!kick.TryGetValue(dwAgent, out List<uint>? clients))
                kick.Add(dwAgent, clients = new List<uint>(1000));
            if (clients.Contains(user.LoginInfo.ClientSessionID))
                Diagnostics.AssertFail("CClientManager::OnGameServerDown: client twice");
            clients.Add(user.LoginInfo.ClientSessionID);
            ReleaseUser(user);
            removed.Add(dwJID);
        }
        RemoveFromJIDMap(removed);

        foreach ((uint dwAgent, List<uint> clients) in kick)
        {
            for (int i = 0; i < clients.Count;)
            {
                int nCount = Math.Min(clients.Count - i, KickPerMsg);
                Msg msg = BuildKick(clients, i, nCount);
                services.Main.SendToSession(dwAgent, msg);
                i += nCount;
            }
        }
    }

    /// <summary>0x2206 {WORD count, DWORD client sessions}.</summary>
    public static Msg BuildKick(IReadOnlyList<uint> clients, int nFirst, int nCount)
    {
        Msg msg = new Msg(ShardOpcodes.AgentKick).WriteUInt16((ushort)nCount);
        for (int i = 0; i < nCount; ++i)
            msg.WriteUInt32(clients[nFirst + i]);
        return msg;
    }

    /// <summary>
    /// CClientManager::OnAgentServerDown (0x405670): the users of the agent are logged out of
    /// their game servers (0x7804) and released.
    /// </summary>
    public void OnAgentServerDown(ServerCord cord)
    {
        uint dwSession = cord.SessionId;
        List<uint> removed = [];
        foreach ((uint dwJID, User user) in _byJID)
        {
            if (user.LoginInfo.AgentSessionID != dwSession)
                continue;
            user.SetState(UserStates.StepLogout);
            Msg msg = new Msg(ShardOpcodes.LogoutUserGs).WriteUInt32(user.LoginInfo.JID);
            services.Main.SendToServerBody(msg, user.LoginInfo.GameServerBodyID, user.LoginInfo.JID);
            ReleaseUser(user);
            removed.Add(dwJID);
        }
        RemoveFromJIDMap(removed);
    }

    private void RemoveFromJIDMap(List<uint> removed)
    {
        if (removed.Count == 0)
            return;
        lock (_viewLock)
        {
            foreach (uint dwJID in removed)
                _byJID.Remove(dwJID);
        }
    }

    /// <summary>
    /// CClientManager::TickUserTimeouts (0x405850, every 5 seconds): a user past the timeout of
    /// its state is disconnected (flags 5).
    /// </summary>
    public void TickUserTimeouts()
    {
        List<uint>? expired = null;
        foreach ((uint dwJID, User user) in _byJID)
        {
            int nTimeout = user.GetStateTimeoutMs();
            if (nTimeout == -1)
                continue;
            user.StateTime += 5000;
            if (user.StateTime > (uint)nTimeout)
                (expired ??= []).Add(dwJID);
        }
        if (expired == null)
            return;
        foreach (uint dwJID in expired)
            services.Main.DisconnectUser(dwJID, 5);
    }

    /// <summary>
    /// CClientManager::SerializeUserList (0x4058f0, CMainProcess::vf43): the users for the
    /// GlobalManager's 0x620C {WORD shard, WORD count, (DWORD, JID, account, WORD agent body,
    /// 6 bytes, WORD play time)}; false when there is nothing to send.
    /// </summary>
    public bool SerializeUserList(MassiveMsg msg, ushort wShardID)
    {
        ushort wCount = (ushort)_byJID.Count;
        if (wCount == 0)
            return false;
        msg.WriteUInt16(wShardID);
        msg.WriteUInt16(wCount);
        foreach (User user in _byJID.Values)
        {
            UserLoginInfo info = user.LoginInfo;
            msg.WriteUInt32(info.Dw018);
            msg.WriteUInt32(info.JID);
            msg.WriteString(info.AccountID);
            msg.WriteUInt16(info.AgentBodyID);
            msg.Write(info.AddressBlock);
            msg.WriteUInt16(info.PlayTime);
        }
        return true;
    }

    /// <summary>ForEachUser_Set231F (0x4059e0): every user gets the play time and sends it.</summary>
    public void SetPlayTimeFlag(ushort wFlag)
    {
        foreach (User user in _users)
            user.SetPlayTimeFlagAndSend(wFlag);
    }

    /// <summary>ForEachUser_42AC20 (0x405a50): the play time of every user advanced.</summary>
    public void AddPlayTime(byte bySeconds)
    {
        foreach (User user in _users)
            user.AddPlayTime(bySeconds);
    }

    /// <summary>The users for the module window (any thread).</summary>
    public UserView[] GetSnapshot()
    {
        lock (_viewLock)
        {
            UserView[] views = new UserView[_byJID.Count];
            int i = 0;
            foreach (User user in _byJID.Values)
            {
                UserLoginInfo info = user.LoginInfo;
                views[i++] = new UserView(info.JID, info.AccountID, info.CharID, info.CharName, user.State,
                                          info.AgentBodyID, info.GameServerBodyID, info.PlayTime);
            }
            return views;
        }
    }
}
