using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Parties;

/// <summary>The party matching board (0x7866 subtypes 10..13, the list pages and the expiry; 0x4504c0..0x451630).</summary>
public sealed partial class PartyManager
{
    /// <summary>The entries of one list page.</summary>
    public const int MatchEntriesPerPage = 23;

    /// <summary>The minutes after which an entry without a pending join expires (more than 60).</summary>
    public const int MatchEntryExpiryMinutes = 60;

    /// <summary>+0x90 m_mapMatchEntry: the entries by ID (ordered: the list pages follow the ID order).</summary>
    private readonly SortedDictionary<uint, PartyRegData> _matchEntries = [];
    /// <summary>+0xF8 m_vecMatchListCache: the list pages, each the entry count and the written entries.</summary>
    private readonly List<(byte Count, byte[] Payload)> _matchListPages = [];
    private uint _matchSerial;

    /// <summary>The entries of the board by ID.</summary>
    public IReadOnlyDictionary<uint, PartyRegData> MatchEntries => _matchEntries;

    /// <summary>The cached list pages (entry count and the written entries).</summary>
    public IReadOnlyList<(byte Count, byte[] Payload)> MatchListPages => _matchListPages;

    /// <summary>CPartyManager_NextMatchSerial (0x44def0): the next entry ID, 0 skipped.</summary>
    private uint NextMatchSerial()
    {
        if (++_matchSerial == 0)
            _matchSerial = 1;
        return _matchSerial;
    }

    /// <summary>CPartyManager::FindMatchEntry (0x44df10).</summary>
    public PartyRegData? FindMatchEntry(uint dwEntryID) => _matchEntries.GetValueOrDefault(dwEntryID);

    /// <summary>
    /// CPartyManager::ExpireMatchEntries (CMainProcess_TickPartyMatchExpiry, every minute, 0x4504c0):
    /// entries without a pending join that are older than an hour are removed; their master gets
    /// 0x386F {JID}. An entry whose master is gone asserts and stays. The board is rebuilt when
    /// one expired.
    /// </summary>
    public void ExpireMatchEntries()
    {
        uint dwNow = Now();
        List<PartyRegData>? expired = null;
        foreach (PartyRegData entry in _matchEntries.Values)
        {
            if (!IsMatchEntryExpired(entry, dwNow))
                continue;
            expired ??= [];
            expired.Add(entry);
        }
        if (expired == null)
            return;
        foreach (PartyRegData entry in expired)
        {
            User? master = Users.FindUserByJID(entry.MasterJID);
            if (master == null)
            {
                Diagnostics.AssertFail("CPartyManager::ExpireMatchEntries: no master");
                continue;
            }
            Send(master.SessionID, PartyMessages.MatchExpired(master.JID));
            RemoveMatchEntry(master, entry.ID);
        }
        RebuildMatchListCache();
    }

    /// <summary>
    /// The expiry test of ExpireMatchEntries: no pending join and more than 60 whole minutes
    /// (CTimeSpan::GetTotalMinutes of the signed difference) since the registration.
    /// </summary>
    public static bool IsMatchEntryExpired(PartyRegData entry, uint dwNow) =>
        !entry.JoinPending && (int)(dwNow - entry.RegTime) / 60 > MatchEntryExpiryMinutes;

    /// <summary>
    /// CPartyManager::OnRegisterPartyMatch (subtype 10, 0x450680): {request, JID, settings[, name
    /// without party]}: a new entry for the user's party (the user must be its master and the
    /// type must match) or for the user alone. {request, 1, entry} or {request, 2, WORD code}.
    /// </summary>
    private void OnRegisterPartyMatch(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        PartyRegData settings = new();

        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoUser);
            return;
        }
        if (user.MatchEntryID != 0)
        {
            PartyRegData? existing = FindMatchEntry(user.MatchEntryID);
            if (existing != null && existing.MasterJID == dwJID)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.EntryExists);
                return;
            }
            user.MatchEntryID = 0;
        }
        settings.ReadFromMsg(msg);

        ushort wResult;
        uint dwEntryID = 0;
        uint dwPartyID = user.PartyMember.PartyID;
        if (dwPartyID != 0)
        {
            // A party ID without party answers 0x2C0D (the original reads through null).
            Party? party = FindParty(dwPartyID);
            if (party == null)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoParty);
                return;
            }
            if (party.Type != settings.PartyType)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.MatchType);
                return;
            }
            wResult = RegisterMatchEntryForParty(out dwEntryID, user, settings);
        }
        else
        {
            string name = msg.ReadString();
            wResult = AddMatchEntry(out dwEntryID, settings, user, name);
        }
        if (wResult != PartyResults.Ok)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, wResult);
            return;
        }
        Send(dwSessionID, PartyMessages.ReplyOk(dwRequestID, dwEntryID));
        RebuildMatchListCache();
    }

    /// <summary>CPartyManager::OnModifyPartyMatch (subtype 11, 0x450990): {request, JID, settings}: the user's entry changes.</summary>
    private void OnModifyPartyMatch(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        PartyRegData settings = new();

        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoUser);
            return;
        }
        if (user.MatchEntryID == 0)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoMatchEntry);
            return;
        }
        settings.ReadFromMsg(msg);
        ushort wResult = ModifyMatchEntry(settings, user);
        if (wResult != PartyResults.Ok)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, wResult);
            return;
        }
        Send(dwSessionID, PartyMessages.ReplyOk(dwRequestID, user.MatchEntryID));
        RebuildMatchListCache();
    }

    /// <summary>CPartyManager::OnDeletePartyMatch (subtype 12, 0x450ba0): {request, JID, entry}.</summary>
    private void OnDeletePartyMatch(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwEntryID = msg.ReadUInt32();

        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoUser);
            return;
        }
        ushort wResult = RemoveMatchEntry(user, dwEntryID);
        if (wResult != PartyResults.Ok)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, wResult);
            return;
        }
        Send(dwSessionID, PartyMessages.ReplyOk(dwRequestID, dwEntryID));
        RebuildMatchListCache();
    }

    /// <summary>
    /// CPartyManager::OnPartyMatchList (subtype 13, 0x450d20): {request, JID, BYTE page}: {request,
    /// 1, BYTE pages, BYTE page, BYTE count, [the entry of the user or of his party's master],
    /// the entries of the page} (a page past the end shows page 0; no entries: {1, 0, 0, 0}).
    /// </summary>
    private void OnPartyMatchList(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        byte byPage = msg.ReadByte();
        PartyRegData? ownEntry = null;

        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
        {
            SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoUser);
            return;
        }

        // Rebuilding can discard stale listings. Resolve the user's entry afterwards.
        if (_matchListPages.Count == 0 && _matchEntries.Count != 0)
        {
            RebuildMatchListCache();
            if (_matchListPages.Count == 0 && _matchEntries.Count != 0)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.Failed);
                return;
            }
        }

        // The entry of the user, or the one of its party's master, goes in front of the page.
        uint dwEntryID = user.MatchEntryID;
        if (dwEntryID == 0 && user.PartyMember.PartyID != 0)
        {
            // A party ID without party answers 0x2C0D (the original reads through null).
            Party? party = FindParty(user.PartyMember.PartyID);
            if (party == null)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoParty);
                return;
            }
            User? master = Users.FindUserByJID(party.MasterJID);
            if (master == null)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoMaster);
                return;
            }
            dwEntryID = master.MatchEntryID;
        }
        if (dwEntryID != 0)
        {
            ownEntry = FindMatchEntry(dwEntryID);
            if (ownEntry == null)
            {
                SendMatchError(msg, dwSessionID, dwRequestID, PartyResults.NoParty);
                return;
            }
        }

        Msg reply = PartyMessages.Reply(dwRequestID);
        int nPages = _matchListPages.Count;
        if (nPages == 0)
        {
            reply.WriteByte(1).WriteByte(0).WriteByte(0).WriteByte(0);
        }
        else
        {
            if (nPages >= 0xFF)
                Diagnostics.AssertFail("CPartyManager::OnPartyMatchList: too many pages");
            if (nPages <= byPage)
                byPage = 0;
            (byte byCount, byte[] payload) = _matchListPages[byPage];
            reply.WriteByte(1).WriteByte((byte)nPages).WriteByte(byPage);
            int nCountPos = reply.WritePos;
            reply.WriteByte(byCount);
            if (ownEntry != null && ownEntry.WriteToMsg(reply, Users))
                reply.Data[nCountPos] = (byte)(byCount + 1);
            reply.WriteBytes(payload);
        }
        Send(dwSessionID, reply);
    }

    /// <summary>SendMatchError (PartyManager.cpp): the rest of the request is dropped, then {request, 2, WORD code}.</summary>
    private void SendMatchError(Msg msg, uint dwSessionID, uint dwRequestID, ushort wCode)
    {
        msg.SkipRemaining();
        Send(dwSessionID, PartyMessages.ReplyError(dwRequestID, wCode));
    }

    /// <summary>
    /// CPartyManager::RegisterMatchEntryForParty (0x451110): the entry of the user's party (the
    /// user must be its master; a full party cannot register). 1 or an error code.
    /// </summary>
    public ushort RegisterMatchEntryForParty(out uint dwEntryID, User user, PartyRegData settings)
    {
        dwEntryID = 0;
        uint dwPartyID = user.PartyMember.PartyID;
        if (dwPartyID == 0)
            return PartyResults.NoParty;
        Party? party = FindParty(dwPartyID);
        if (party == null)
            return PartyResults.NoParty;
        if (party.MasterJID != user.JID)
            return PartyResults.NotEntryMaster;
        if (party.IsFull())
            return PartyResults.MatchPartyFull;
        dwEntryID = NextMatchSerial();
        if (_matchEntries.ContainsKey(dwEntryID))
            return PartyResults.EntryExists;

        PartyRegData entry = new()
        {
            PartyType = party.Type,
            Purpose = settings.Purpose,
            MinLevel = settings.MinLevel,
            MaxLevel = settings.MaxLevel,
            Title = settings.Title,
            PartyID = user.PartyMember.PartyID,
            ID = dwEntryID,
            MasterJID = user.JID,
            Party = party,
            RegTime = Now(),
            JoinPending = false,
        };
        user.MatchEntryID = dwEntryID;
        _matchEntries.Add(dwEntryID, entry);
        return PartyResults.Ok;
    }

    /// <summary>CPartyManager::AddMatchEntry (0x451290): the entry of a user without party; the name goes to the user (his matching name).</summary>
    public ushort AddMatchEntry(out uint dwEntryID, PartyRegData settings, User user, string name)
    {
        dwEntryID = NextMatchSerial();
        if (_matchEntries.ContainsKey(dwEntryID))
            return PartyResults.EntryExists;

        PartyRegData entry = new()
        {
            PartyType = settings.PartyType,
            Purpose = settings.Purpose,
            MinLevel = settings.MinLevel,
            MaxLevel = settings.MaxLevel,
            Title = settings.Title,
            PartyID = 0,
            ID = dwEntryID,
            MasterJID = user.JID,
            Party = null,
            RegTime = Now(),
            JoinPending = false,
        };
        user.MatchEntryID = dwEntryID;
        user.MatchName = name;
        _matchEntries.Add(dwEntryID, entry);
        return PartyResults.Ok;
    }

    /// <summary>
    /// CPartyManager::ModifyMatchEntry (0x4513c0): the entry of the settings' ID (the user must be
    /// its master; another party type gives 5): purpose, levels, title and a new registration time.
    /// </summary>
    public ushort ModifyMatchEntry(PartyRegData settings, User user)
    {
        if (!_matchEntries.TryGetValue(settings.ID, out PartyRegData? entry))
            return PartyResults.NoMatchEntry;
        if (entry.MasterJID != user.JID)
            return PartyResults.NotEntryMaster;
        if (entry.PartyType != settings.PartyType)
            return PartyResults.ModifyTypeMismatch;
        entry.Purpose = settings.Purpose;
        entry.MinLevel = settings.MinLevel;
        entry.MaxLevel = settings.MaxLevel;
        entry.Title = settings.Title;
        entry.RegTime = Now();
        return PartyResults.Ok;
    }

    /// <summary>
    /// CPartyManager::RemoveMatchEntry (0x451490): the entry of the user (its master; a party entry
    /// only while the user is in that party). 1 or an error code. The board is not rebuilt.
    /// </summary>
    public ushort RemoveMatchEntry(User user, uint dwEntryID)
    {
        if (!_matchEntries.TryGetValue(dwEntryID, out PartyRegData? entry))
            return PartyResults.NoMatchEntry;
        if (user.JID != entry.MasterJID)
            return PartyResults.NotEntryMaster;
        if (entry.Party != null && entry.Party.ID != user.PartyMember.PartyID)
            return PartyResults.NoParty;
        user.MatchEntryID = 0;
        entry.Reset();
        _matchEntries.Remove(dwEntryID);
        return PartyResults.Ok;
    }

    /// <summary>
    /// CPartyManager::OnCharLogout (CUser::Reset, 0x451590): the entry of the user goes (when he is
    /// its master) and the board is rebuilt.
    /// </summary>
    public void OnCharLogout(User user, uint dwEntryID)
    {
        if (dwEntryID == 0)
            return;
        if (!_matchEntries.TryGetValue(dwEntryID, out PartyRegData? entry))
            return;
        if (user.JID != entry.MasterJID)
            return;
        user.MatchEntryID = 0;
        entry.Reset();
        _matchEntries.Remove(dwEntryID);
        RebuildMatchListCache();
    }

    /// <summary>
    /// CPartyManager::RebuildMatchListCache (0x451630): the list pages of the board, 23 entries per
    /// page in ID order. An entry that can no longer be written (master or party changed) is
    /// removed, and a master who still points at it loses the entry ID.
    /// </summary>
    public void RebuildMatchListCache()
    {
        _matchListPages.Clear();
        if (_matchEntries.Count == 0)
            return;

        List<PartyRegData>? stale = null;
        Msg page = new();
        int nPageStart = page.WritePos;
        byte byCount = 0;
        int nLeft = _matchEntries.Count;
        foreach (PartyRegData entry in _matchEntries.Values)
        {
            if (entry.WriteToMsg(page, Users))
            {
                ++byCount;
            }
            else
            {
                stale ??= [];
                stale.Add(entry);
            }
            --nLeft;
            if (byCount == MatchEntriesPerPage || nLeft == 0)
            {
                if (byCount != 0)
                    _matchListPages.Add((byCount, page.Data.AsSpan(nPageStart, page.WritePos - nPageStart).ToArray()));
                page.WritePos = nPageStart;
                byCount = 0;
            }
        }
        if (stale == null)
            return;
        // A stale listing must not block the owner from registering again.
        foreach (PartyRegData entry in stale)
        {
            User? master = Users.FindUserByJID(entry.MasterJID);
            if (master != null && master.MatchEntryID == entry.ID)
                master.MatchEntryID = 0;
            uint dwEntryID = entry.ID;
            entry.Reset();
            _matchEntries.Remove(dwEntryID);
        }
    }
}
