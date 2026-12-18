using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The users logged in to the division (content users). An AgentServer registers a user with
// 0x6201 after the client's login (GlobalManagerMainProcess.OnMsg_6201) and removes it with
// 0x6202. Users are kept by JID and grouped by client address; the number of users per address
// may be limited (Server.cfg "MaxUserForNonePCBangIP", unlimited for the franchise addresses of
// SK_gamebang_ip and for two official networks).

// Play time of a user: the time the count was last restarted and the play time of the day
// before that (seconds, from the AgentServer's login message).
public struct ContentUserPlayTime
{
    public int Time;            // __time32_t
    public ushort PlayTime;

    public void Clear()
    {
        Time = 0;
        PlayTime = 0;
    }

    // Restarts the count now.
    public void SetNow()
    {
        Time = GmUtil.Now32();
        PlayTime = 0;
    }

    // Seconds since Time plus PlayTime.
    public readonly int GetPlayTime() => GmUtil.Now32() - Time + PlayTime;
}

// sContentUser.
public sealed class ContentUser
{
    public uint IP;                 // client address (network order)
    public uint JID;
    public string ID = string.Empty;    // account name
    public byte ContentId;
    public ushort ShardId;
    public ushort AgentBodyId;      // AgentServer the user came through
    public byte IPType;             // 3 franchise address, 4 other
    public DateTime Login;          // local time of the registration
    public string MAC = string.Empty;   // "XX-XX-XX-XX-XX-XX"
    public byte B5C;                // billing data (StandardBillingMgr)
    public byte B5D;
    public ushort W5E;
    public uint Dw60;
    public uint Dw64;
    public uint Tick68;
    public uint RelayId;            // of the last 0x6201 / 0x6900
    public uint SessionId;          // AgentServer session of that message
    public ContentUserPlayTime PlayTime;

    // A user with a play time count gets an UpdatePlayTimeOfUser job.
    public void UpdatePlayTime()
    {
        if (PlayTime.Time == 0)
            return;
        OverlapJobUpdatePlayTimeOfUser job = OverlapJobUpdatePlayTimeOfUser.Alloc();
        job.Setup(JID, (ushort)PlayTime.GetPlayTime());
        GlobalManagerMainProcess.Instance?.SendOverlapJob(job, null);
    }
}

// The users of one client address (CSingleIPContentUserMap).
public sealed class SingleIPContentUserMap : SortedDictionary<uint, ContentUser>
{
    public int Limit;       // -1 unlimited
    public bool Franchise;  // address of SK_gamebang_ip

    // True when another user may log in from the address.
    public bool CanAddUser() => Limit == -1 || (uint)Count < (uint)Limit;

    // Asserts in the original when the limit is below the current number of users.
    public void SetLimit(int nLimit) => Limit = nLimit;
}

// CContentUserManager (g_ContentUserManager).
public sealed class ContentUserManager
{
    public static readonly ContentUserManager Instance = new();

    // Server.cfg "MaxUserForNonePCBangIP", -1 (unlimited) by default.
    public static int MaxUserPerIP = -1;

    public readonly object Sync = new();
    public readonly SortedDictionary<uint, SingleIPContentUserMap> IPMap = [];
    public readonly SortedDictionary<uint, ContentUser> UserMap = [];
    public bool Changed;            // users came or went (never cleared)
    public readonly HashSet<uint> DailyJID = [];
    public readonly HashSet<uint> TotalJID = [];
    public DateTime LastLogin;
    public uint Registered;         // since the monitor graph read it
    public uint Unregistered;       // since the monitor graph read it
    public int DailyVisited;
    public int TotalVisited;
    public int UserCount;
    public int OccupiedIPCount;
    public int FranchiseIPCount;

    // True (and logged) for the two official networks, whose addresses have no user limit.
    public static bool IsOfficialIP(uint dwIP)
    {
        uint dwNet = dwIP & 0xFFFFFF;
        if (dwNet != 0xAC95DD && dwNet != 0x82093B)
            return false;
        Log.Printf(0x2000001, $"[GlobalManager] Official IP Detected, Official IP Pass the Max User per IP Limit Check ({GmUtil.FormatIP(dwIP)})");
        return true;
    }

    // Wildcard match of text against pattern ('*' any run, '?' any character, case-sensitive).
    public static bool WildcardMatch(string pattern, string text)
    {
        int p = 0;
        int t = 0;
        int nRetryPattern = -1;
        int nRetryText = -1;
        char P(int i) => i >= 0 && i < pattern.Length ? pattern[i] : '\0';
        while (t < text.Length && P(p) != '*')
        {
            if (P(p) != text[t] && P(p) != '?')
                return false;
            ++p;
            ++t;
        }
        while (t < text.Length)
        {
            if (P(p) == '*')
            {
                if (P(++p) == '\0')
                    return true;
                nRetryPattern = p;
                nRetryText = t + 1;
            }
            else if (P(p) == text[t] || P(p) == '?')
            {
                ++p;
                ++t;
            }
            else
            {
                // The original dereferences a NULL retry pointer here when no '*' came yet;
                // that is no match.
                if (nRetryPattern < 0)
                    return false;
                p = nRetryPattern;
                t = nRetryText++;
            }
        }
        while (P(p) == '*')
            ++p;
        return P(p) == '\0';
    }

    public uint TakeUnregisteredCount()
    {
        lock (Sync)
        {
            uint dw = Unregistered;
            Unregistered = 0;
            return dw;
        }
    }

    public uint TakeRegisteredCount()
    {
        lock (Sync)
        {
            uint dw = Registered;
            Registered = 0;
            return dw;
        }
    }

    // The user map of the address, null if none. Not locked.
    public SingleIPContentUserMap? FindIP(uint dwIP) => IPMap.GetValueOrDefault(dwIP);

    // The user map of the address; a new one gets the limit of MaxUserPerIP (unlimited for
    // franchise and official addresses). Not locked.
    public SingleIPContentUserMap AddIP(uint dwIP, bool bFranchise)
    {
        if (IPMap.TryGetValue(dwIP, out SingleIPContentUserMap? existing))
            return existing;
        SingleIPContentUserMap map = new();
        if (bFranchise)
        {
            map.SetLimit(-1);
            map.Franchise = true;
        }
        else
        {
            map.SetLimit(MaxUserPerIP);
            map.Franchise = false;
        }
        if (IsOfficialIP(dwIP))
            map.SetLimit(-1);
        IPMap[dwIP] = map;
        OccupiedIPCount = IPMap.Count;
        return map;
    }

    // 0 when the user may log in; 1 JID logged in already, 2 too many users from the address,
    // 5 JID registered for the address.
    public byte CheckLogin(uint dwJID, uint dwIP)
    {
        lock (Sync)
        {
            if (UserMap.ContainsKey(dwJID))
                return 1;
            SingleIPContentUserMap? map = FindIP(dwIP);
            if (map != null)
            {
                if (!map.CanAddUser())
                    return 2;
                if (map.ContainsKey(dwJID))
                    return 5;
            }
            return 0;
        }
    }

    private void ResetDailyVisitorsIfNeeded(DateTime st)
    {
        if (st.Date != LastLogin.Date)
        {
            DailyJID.Clear();
            DailyVisited = 0;
        }
    }

    // Registers a copy of the user (its IPType is set); 0 or the error of CheckLogin.
    public byte Register(ContentUser user)
    {
        lock (Sync)
        {
            byte byResult = CheckLogin(user.JID, user.IP);
            if (byResult != 0)
                return byResult;
            DateTime st = DateTime.Now;
            SingleIPContentUserMap? map = FindIP(user.IP);
            if (map == null)
            {
                map = AddIP(user.IP, false);
                byResult = CheckLogin(user.JID, user.IP);
                if (byResult != 0)
                    return byResult;
            }
            user.IPType = map.Franchise ? (byte)3 : (byte)4;
            ContentUser created = new()
            {
                IP = user.IP,
                JID = user.JID,
                ID = user.ID,
                ContentId = user.ContentId,
                ShardId = user.ShardId,
                AgentBodyId = user.AgentBodyId,
                Login = st,
                MAC = user.MAC,
                IPType = user.IPType,
                PlayTime = user.PlayTime,
            };
            map[created.JID] = created;
            UserMap[created.JID] = created;
            UserCount = UserMap.Count;

            ++Registered;
            Changed = true;
            ResetDailyVisitorsIfNeeded(st);
            LastLogin = st;
            if (DailyJID.Add(created.JID))
                DailyVisited = DailyJID.Count;
            if (TotalJID.Add(created.JID))
                TotalVisited = TotalJID.Count;
            return 0;
        }
    }

    // Removes the user (its play time goes to the account DB); false when the JID is not
    // registered. ip gets the user's address (0 if none).
    public bool Unregister(uint dwJID, out uint dwIP)
    {
        lock (Sync)
        {
            dwIP = 0;
            if (!UserMap.TryGetValue(dwJID, out ContentUser? user))
                return false;
            SingleIPContentUserMap? map = FindIP(user.IP);
            dwIP = user.IP;
            user.UpdatePlayTime();
            map?.Remove(dwJID);
            UserMap.Remove(dwJID);
            ++Unregistered;
            UserCount = UserMap.Count;
            Changed = true;
            return true;
        }
    }

    // Removes every user of the AgentServer body; returns their number.
    public int UnregisterByAgent(ushort wAgentBodyId)
    {
        int nCount = 0;
        lock (Sync)
        {
            foreach (ContentUser user in UserMap.Values.ToArray())
            {
                if (user.AgentBodyId != wAgentBodyId)
                    continue;
                user.UpdatePlayTime();
                FindIP(user.IP)?.Remove(user.JID);
                UserMap.Remove(user.JID);
                ++nCount;
            }
            Unregistered += (uint)nCount;
            UserCount = UserMap.Count;
            Changed = true;
        }
        return nCount;
    }

    public ContentUser? Find(uint dwJID)
    {
        lock (Sync)
            return UserMap.GetValueOrDefault(dwJID);
    }

    // The first user (by JID) whose account name equals id (case-sensitive), null if none.
    public ContentUser? FindByID(string id)
    {
        lock (Sync)
        {
            foreach (ContentUser user in UserMap.Values)
            {
                if (string.Equals(user.ID, id, StringComparison.CurrentCulture))
                    return user;
            }
            return null;
        }
    }

    // Every user whose account name matches the pattern ("*" alone matches all) as BYTE 1,
    // DWORD IP, DWORD JID, BYTE IP type, WORD length, name, BYTE content, WORD shard,
    // SYSTEMTIME; then BYTE 0.
    public bool WriteUserQuery(MassiveMsg msg, string pattern)
    {
        bool bAll = string.Equals(pattern, "*", StringComparison.CurrentCultureIgnoreCase);
        lock (Sync)
        {
            foreach (ContentUser user in UserMap.Values)
            {
                if (!bAll && !WildcardMatch(pattern, user.ID))
                    continue;
                msg.WriteByte(1);
                msg.WriteUInt32(user.IP);
                msg.WriteUInt32(user.JID);
                msg.WriteByte(user.IPType);
                GmUtil.WriteMassiveString(msg, user.ID);
                msg.WriteByte(user.ContentId);
                msg.WriteUInt16(user.ShardId);
                msg.Write(GmUtil.SystemTimeBytes(user.Login));
            }
            msg.WriteByte(0);
        }
        return true;
    }

    // When users were registered or removed since the start, counts the users of each shard
    // again.
    public void RecountShardUsers()
    {
        lock (Sync)
        {
            if (!Changed)
                return;
            foreach (CertShard shard in ServerArch.Shards ?? [])
                shard.CurrentUsers = 0;
            foreach (ContentUser user in UserMap.Values)
            {
                CertShard? shard = ServerArch.FindShard(user.ShardId);
                if (shard != null)
                    ++shard.CurrentUsers;
                else
                    Log.Printf(0x2000000, $"이상한 shard에 들어 있는 놈들 : {user.ID}({user.ShardId})");
            }
        }
    }

    // BYTE shard count, then WORD shard, WORD users for every shard.
    public void WriteShardUserCount(Msg msg)
    {
        RecountShardUsers();
        WriteShardCounts(msg);
    }

    private static void WriteShardCounts(Msg msg)
    {
        List<CertShard> shards = ServerArch.Shards ?? [];
        msg.WriteByte((byte)shards.Count);
        foreach (CertShard shard in shards)
        {
            msg.WriteUInt16(shard.Id);
            msg.WriteUInt16(shard.CurrentUsers);
        }
    }

    // The users for the billing server.
    public void WriteBillingUserList(MassiveMsg msg)
    {
        lock (Sync)
        {
            msg.WriteUInt16((ushort)UserMap.Count);
            uint dwTick = (uint)Environment.TickCount;
            foreach (ContentUser user in UserMap.Values)
            {
                msg.WriteUInt32(user.IP);
                msg.WriteUInt32(user.JID);
                msg.WriteUInt32(user.ContentId);
                msg.WriteUInt32(user.ShardId);
                msg.WriteByte(user.B5C);
                msg.WriteUInt32(user.Dw64);
                msg.WriteUInt32(user.Tick68 != 0 ? dwTick - user.Tick68 : 0);
                GmUtil.WriteMassiveString(msg, user.MAC);
            }
        }
    }

    // Restarts the play time count of every user.
    public void ResetPlayTimes()
    {
        lock (Sync)
        {
            // A login may already have rolled the visit set over before the midnight timer ran.
            ResetDailyVisitorsIfNeeded(DateTime.Now);
            foreach (ContentUser user in UserMap.Values)
                user.PlayTime.SetNow();
        }
    }

    // Releases every user and address map and empties the visit sets.
    public void RemoveAll()
    {
        lock (Sync)
        {
            IPMap.Clear();
            UserMap.Clear();
            DailyJID.Clear();
            TotalJID.Clear();
        }
    }

    // DB_Select_SK_gamebang_ip: loads the franchise addresses and their user limits ("select ip,
    // capacity from SK_gamebang_ip" on the account DB). The number of addresses, -1 when the
    // query fails (the active limits stay then).
    public static int LoadFranchiseIPs()
    {
        ContentUserManager manager = Instance;
        lock (manager.Sync)
        {
            List<(uint IP, short Capacity)> rows = [];
            DBQuery query = new(GmDB.Account, 1, 6)
            {
                Query = "select ip, capacity from SK_gamebang_ip",
            };
            query.Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                rows.Add((row.ReadUInt32(), row.ReadInt16()));
                return true;
            };
            if (query.ExecuteSingleSelect() < 0)
                return -1;
            foreach ((uint dwIP, SingleIPContentUserMap map) in manager.IPMap)
            {
                if (map.Franchise)
                {
                    // Existing users stay connected when the new limit is below occupancy.
                    map.Limit = IsOfficialIP(dwIP) ? -1 : MaxUserPerIP;
                    map.Franchise = false;
                }
            }
            foreach ((uint dwIP, short nCapacity) in rows)
            {
                SingleIPContentUserMap map = manager.AddIP(dwIP, true);
                map.Limit = nCapacity;
                map.Franchise = true;
            }
            manager.FranchiseIPCount = rows.Count;
            Log.Printf(0, $"franchied ip refreshed : {manager.FranchiseIPCount}");
            return manager.FranchiseIPCount;
        }
    }

    // The main process timer (once a second): 0x6105 {shard user counts} to every
    // GatewayServer in state 4 or 5.
    public static void BroadcastShardUserCount()
    {
        Instance.RecountShardUsers();
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway || (body.State != 5 && body.State != 4))
                continue;
            Msg msg = new(0x6105);
            WriteShardCounts(msg);
            ServerArch.SendToBody(body.Id, msg);
        }
    }
}
