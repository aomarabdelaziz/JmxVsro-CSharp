using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Users;

/// <summary>Why a login is refused (the error byte of 0xA200 / 0xA201).</summary>
public enum LoginRefusal : byte
{
    None = 0,
    AlreadyLoggedIn = 1,
    AddressFull = 2,
    AlreadyOnAddress = 5,
    /// <summary>The billing server refused the user or is not ready.</summary>
    BillingRefused = 6,
}

/// <summary>Counters of the registry for the module window.</summary>
public sealed record ContentUserStatistics(
    int Online, int Addresses, int FranchiseAddresses, int VisitedToday, int VisitedTotal,
    DateTime LastLogin, long Registered, long Unregistered);

/// <summary>
/// The users logged in to the division. An AgentServer registers a user after the client's login
/// (0x6201) and removes it at logout (0x6202).
/// </summary>
/// <remarks>
/// Users are kept by JID and grouped by client address. The users per address may be limited
/// (<c>MaxUserForNonePCBangIP</c>); franchise (PC bang) addresses have their own capacity, and
/// two official networks have no limit.
/// <para>
/// Thread-safe: every member locks. The main process changes the users; the window reads.
/// </para>
/// </remarks>
public sealed class ContentUserRegistry(int? maxUsersPerAddress, Action<ContentUser> onRemoved)
{
    private const int Unlimited = -1;

    /// <summary>The users of one client address and how many may log in from it.</summary>
    private sealed class AddressSlot(int limit, bool franchise)
    {
        public readonly HashSet<uint> Users = [];
        public int Limit = limit;               // -1 unlimited
        public bool Franchise = franchise;

        public bool IsFull => Limit != Unlimited && (uint)Users.Count >= (uint)Limit;
    }

    private readonly object _sync = new();
    private readonly Dictionary<uint, ContentUser> _usersByJid = [];
    private readonly Dictionary<string, ContentUser> _usersByAccount = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, AddressSlot> _addresses = [];
    private readonly Dictionary<ushort, int> _usersPerShard = [];
    private readonly HashSet<uint> _visitorsToday = [];
    private readonly HashSet<uint> _visitorsTotal = [];
    private DateTime _lastLogin;
    private long _registered;
    private long _unregistered;
    private int _franchiseAddresses;
    private long _version;

    /// <summary>Users per address outside the franchise addresses; -1 for no limit.</summary>
    public int MaxUsersPerAddress { get; } = maxUsersPerAddress ?? Unlimited;

    /// <summary>Changes on every login and logout (the window rebuilds its list only then).</summary>
    public long Version => Interlocked.Read(ref _version);

    public int Count
    {
        get { lock (_sync) return _usersByJid.Count; }
    }

    // ---------------------------------------------------------------------------------------
    // Login and logout

    /// <summary>0x6200: may the user log in from the address?</summary>
    public LoginRefusal CheckLogin(uint jid, uint ip)
    {
        lock (_sync)
            return CheckLoginLocked(jid, ip);
    }

    /// <summary>
    /// Registers the user (with the login time and address kind set here). Refused like
    /// <see cref="CheckLogin"/>; <paramref name="registered"/> is the stored user.
    /// </summary>
    public LoginRefusal Register(ContentUser user, out ContentUser? registered)
    {
        registered = null;
        lock (_sync)
        {
            LoginRefusal refusal = CheckLoginLocked(user.JID, user.IP);
            if (refusal != LoginRefusal.None)
                return refusal;

            AddressSlot slot = GetOrAddAddress(user.IP);
            if (slot.IsFull)
                return LoginRefusal.AddressFull;

            DateTime now = DateTime.Now;
            user.LoginTime = now;
            user.AddressKind = slot.Franchise ? AddressKind.Franchise : AddressKind.Other;
            slot.Users.Add(user.JID);
            _usersByJid[user.JID] = user;
            _usersByAccount.TryAdd(user.ID, user);
            AddToShard(user);

            _registered++;
            if (now.Date != _lastLogin.Date)
                _visitorsToday.Clear();
            _lastLogin = now;
            _visitorsToday.Add(user.JID);
            _visitorsTotal.Add(user.JID);
            registered = user;
            Interlocked.Increment(ref _version);
            return LoginRefusal.None;
        }
    }

    /// <summary>Removes the user (its play time is saved); false when it is not logged in.</summary>
    public bool Unregister(uint jid)
    {
        ContentUser? user;
        lock (_sync)
        {
            if (!_usersByJid.TryGetValue(jid, out user))
                return false;
            RemoveLocked(user);
        }
        onRemoved(user);
        return true;
    }

    /// <summary>Removes every user of the AgentServer (it left service); the number removed.</summary>
    public int UnregisterByAgent(ushort agentBodyId)
    {
        List<ContentUser> removed = [];
        lock (_sync)
        {
            foreach (ContentUser user in _usersByJid.Values)
            {
                if (user.AgentBodyId == agentBodyId)
                    removed.Add(user);
            }
            foreach (ContentUser user in removed)
                RemoveLocked(user);
        }
        foreach (ContentUser user in removed)
            onRemoved(user);
        return removed.Count;
    }

    public ContentUser? Find(uint jid)
    {
        lock (_sync)
            return _usersByJid.GetValueOrDefault(jid);
    }

    /// <summary>The user with the account name (case-sensitive).</summary>
    public ContentUser? FindByAccount(string account)
    {
        lock (_sync)
            return _usersByAccount.GetValueOrDefault(account);
    }

    /// <summary>Restarts every user's play time count (the daily reset).</summary>
    public void ResetPlayTimes()
    {
        lock (_sync)
        {
            // A login may already have started the new day's visitor count.
            if (DateTime.Now.Date != _lastLogin.Date)
                _visitorsToday.Clear();
            foreach (ContentUser user in _usersByJid.Values)
                user.PlayTime.RestartNow();
        }
    }

    /// <summary>Forgets every user and address (shutdown).</summary>
    public void Clear()
    {
        lock (_sync)
        {
            _usersByJid.Clear();
            _usersByAccount.Clear();
            _addresses.Clear();
            _usersPerShard.Clear();
            _visitorsToday.Clear();
            _visitorsTotal.Clear();
            Interlocked.Increment(ref _version);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Franchise addresses

    /// <summary>
    /// Replaces the franchise addresses and their capacities (SK_gamebang_ip). Former franchise
    /// addresses get the normal limit; their users stay logged in even above it.
    /// </summary>
    public void ApplyFranchiseAddresses(IReadOnlyList<(uint IP, short Capacity)> addresses)
    {
        lock (_sync)
        {
            foreach ((uint ip, AddressSlot slot) in _addresses)
            {
                if (!slot.Franchise)
                    continue;
                slot.Limit = IsOfficialAddress(ip) ? Unlimited : MaxUsersPerAddress;
                slot.Franchise = false;
            }
            foreach ((uint ip, short capacity) in addresses)
            {
                AddressSlot slot = GetOrAddAddress(ip);
                slot.Limit = capacity;
                slot.Franchise = true;
            }
            RemoveEmptyAddresses();
            _franchiseAddresses = addresses.Count;
        }
        Log.Notify($"franchied ip refreshed : {addresses.Count}");
    }

    // ---------------------------------------------------------------------------------------
    // Shards

    /// <summary>Writes the user count of every shard into the certification data.</summary>
    public void UpdateShardCounts()
    {
        lock (_sync)
        {
            foreach (CertShard shard in ServerArch.Shards ?? [])
                shard.CurrentUsers = (ushort)_usersPerShard.GetValueOrDefault(shard.Id);
        }
    }

    /// <summary>
    /// BYTE shard count, then WORD shard, WORD users of every shard (0x6105, 0xB204), as last
    /// written by <see cref="UpdateShardCounts"/>.
    /// </summary>
    public static void WriteShardCounts(Msg msg)
    {
        List<CertShard> shards = ServerArch.Shards ?? [];
        msg.WriteByte((byte)shards.Count);
        foreach (CertShard shard in shards)
            msg.WriteUInt16(shard.Id).WriteUInt16(shard.CurrentUsers);
    }

    // ---------------------------------------------------------------------------------------
    // Lists

    public ContentUserStatistics GetStatistics()
    {
        lock (_sync)
        {
            int occupied = 0;
            foreach (AddressSlot slot in _addresses.Values)
            {
                if (slot.Users.Count != 0)
                    occupied++;
            }
            return new ContentUserStatistics(_usersByJid.Count, occupied, _franchiseAddresses,
                _visitorsToday.Count, _visitorsTotal.Count, _lastLogin, _registered, _unregistered);
        }
    }

    /// <summary>VisitedToday and VisitedTotal of the statistics, without counting addresses.</summary>
    public (int Online, int VisitedToday, int VisitedTotal) GetCounts()
    {
        lock (_sync)
            return (_usersByJid.Count, _visitorsToday.Count, _visitorsTotal.Count);
    }

    /// <summary>A copy of the users (for the window).</summary>
    public ContentUser[] GetUsers()
    {
        lock (_sync)
            return [.. _usersByJid.Values];
    }

    /// <summary>
    /// 0xB202: every user whose account matches the pattern ("*" all), by JID, as BYTE 1,
    /// DWORD IP, DWORD JID, BYTE address kind, name, BYTE content, WORD shard, SYSTEMTIME login;
    /// then BYTE 0.
    /// </summary>
    public void WriteUserQuery(MassiveMsg msg, string pattern)
    {
        bool all = string.Equals(pattern, "*", StringComparison.Ordinal);
        foreach (ContentUser user in SortedByJid())
        {
            if (!all && !WildcardMatch(pattern, user.ID))
                continue;
            msg.WriteByte(1).WriteUInt32(user.IP).WriteUInt32(user.JID).WriteByte((byte)user.AddressKind);
            GmUtil.WriteMassiveString(msg, user.ID);
            msg.WriteByte(user.ContentId).WriteUInt16(user.ShardId);
            msg.Write(GmUtil.SystemTimeBytes(user.LoginTime));
        }
        msg.WriteByte(0);
    }

    /// <summary>The users for the billing server (WORD count, then every user by JID).</summary>
    public void WriteBillingUserList(MassiveMsg msg)
    {
        ContentUser[] users = SortedByJid();
        msg.WriteUInt16((ushort)users.Length);
        uint now = (uint)Environment.TickCount;
        foreach (ContentUser user in users)
        {
            msg.WriteUInt32(user.IP).WriteUInt32(user.JID).WriteUInt32(user.ContentId).WriteUInt32(user.ShardId);
            msg.WriteByte(user.BillingKind).WriteUInt32(user.BillingExtra);
            msg.WriteUInt32(user.BillingSinceTick != 0 ? now - user.BillingSinceTick : 0);
            GmUtil.WriteMassiveString(msg, user.MAC);
        }
    }

    /// <summary>Wildcard match ('*' any run, '?' any character, case-sensitive).</summary>
    public static bool WildcardMatch(string pattern, string text)
    {
        int p = 0;
        int t = 0;
        int retryPattern = -1;
        int retryText = -1;
        char At(int i) => i < pattern.Length ? pattern[i] : '\0';
        while (t < text.Length && At(p) != '*')
        {
            if (At(p) != text[t] && At(p) != '?')
                return false;
            p++;
            t++;
        }
        while (t < text.Length)
        {
            if (At(p) == '*')
            {
                if (At(++p) == '\0')
                    return true;
                retryPattern = p;
                retryText = t + 1;
            }
            else if (At(p) == text[t] || At(p) == '?')
            {
                p++;
                t++;
            }
            else
            {
                // No '*' yet: no match (the original dereferenced a NULL retry pointer here).
                if (retryPattern < 0)
                    return false;
                p = retryPattern;
                t = retryText++;
            }
        }
        while (At(p) == '*')
            p++;
        return At(p) == '\0';
    }

    /// <summary>The two official networks, whose addresses have no user limit (logged).</summary>
    public static bool IsOfficialAddress(uint ip)
    {
        uint network = ip & 0xFFFFFF;
        if (network != 0xAC95DD && network != 0x82093B)
            return false;
        Log.Printf(Log.FatalToFileFlags, $"[GlobalManager] Official IP Detected, Official IP Pass the Max User per IP Limit Check ({GmUtil.FormatIP(ip)})");
        return true;
    }

    // ---------------------------------------------------------------------------------------

    private LoginRefusal CheckLoginLocked(uint jid, uint ip)
    {
        if (_usersByJid.ContainsKey(jid))
            return LoginRefusal.AlreadyLoggedIn;
        if (_addresses.TryGetValue(ip, out AddressSlot? slot))
        {
            if (slot.IsFull)
                return LoginRefusal.AddressFull;
            if (slot.Users.Contains(jid))
                return LoginRefusal.AlreadyOnAddress;
        }
        return LoginRefusal.None;
    }

    private AddressSlot GetOrAddAddress(uint ip)
    {
        if (_addresses.TryGetValue(ip, out AddressSlot? slot))
            return slot;
        slot = new AddressSlot(IsOfficialAddress(ip) ? Unlimited : MaxUsersPerAddress, franchise: false);
        _addresses[ip] = slot;
        return slot;
    }

    private void RemoveLocked(ContentUser user)
    {
        _usersByJid.Remove(user.JID);
        if (_usersByAccount.TryGetValue(user.ID, out ContentUser? byAccount) && ReferenceEquals(byAccount, user))
            _usersByAccount.Remove(user.ID);
        if (_addresses.TryGetValue(user.IP, out AddressSlot? slot))
        {
            slot.Users.Remove(user.JID);
            // The original kept an entry for every address ever seen.
            if (slot.Users.Count == 0 && !slot.Franchise)
                _addresses.Remove(user.IP);
        }
        RemoveFromShard(user);
        Interlocked.Increment(ref _version);
        _unregistered++;
    }

    private void RemoveEmptyAddresses()
    {
        List<uint> empty = [.. _addresses.Where(a => a.Value.Users.Count == 0 && !a.Value.Franchise).Select(a => a.Key)];
        foreach (uint ip in empty)
            _addresses.Remove(ip);
    }

    private void AddToShard(ContentUser user)
    {
        if (ServerArch.FindShard(user.ShardId) is null)
            Log.Fatal($"이상한 shard에 들어 있는 놈들 : {user.ID}({user.ShardId})");
        _usersPerShard[user.ShardId] = _usersPerShard.GetValueOrDefault(user.ShardId) + 1;
    }

    private void RemoveFromShard(ContentUser user)
    {
        int left = _usersPerShard.GetValueOrDefault(user.ShardId) - 1;
        if (left > 0)
            _usersPerShard[user.ShardId] = left;
        else
            _usersPerShard.Remove(user.ShardId);
    }

    private ContentUser[] SortedByJid()
    {
        ContentUser[] users = GetUsers();
        Array.Sort(users, static (a, b) => a.JID.CompareTo(b.JID));
        return users;
    }
}
