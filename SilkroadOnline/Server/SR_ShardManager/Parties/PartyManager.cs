using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Parties;

/// <summary>
/// The parties of the shard and the party matching board (CPartyManager, PartyManager.cpp; static
/// object 0x89a558, g_pPartyManager 0x8a892c). Requests come from the game servers with 0x7866
/// (answered with 0xB866) and 0x3864; changes go to every game server as 0x3864 notifications.
/// Everything runs on the main thread; nothing touches the DB.
/// </summary>
/// <remarks>
/// Split by topic: this file has the party table and the send helpers;
/// <c>PartyManager.Requests.cs</c> the party requests (create, join, leave, member info);
/// <c>PartyManager.MatchJoin.cs</c> the 0x7C00 transactions (matching join, summon);
/// <c>PartyManager.Matching.cs</c> the matching board.
/// </remarks>
public sealed partial class PartyManager(ShardServices services)
{
    private readonly Dictionary<uint, Party> _parties = [];
    private uint _partyIDCounter;

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    private ClientManager Users => services.Users;

    /// <summary>+0x08 m_hashParty: the parties by ID.</summary>
    public IReadOnlyDictionary<uint, Party> Parties => _parties;

    /// <summary>
    /// _time32: the seconds since 1970 of the matching board (registration times and expiry). Not
    /// in the original: settable for the tests.
    /// </summary>
    internal Func<uint> Now { get; set; } = () => (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>
    /// Every message the party code sends, with the session it goes to (0 for the broadcast to
    /// the game servers). Not in the original: an observer for the tests.
    /// </summary>
    internal Action<uint, Msg>? SentMessages { get; set; }

    /// <summary>SendAndRelease (PartyManager.cpp): the message to one session.</summary>
    internal void Send(uint dwSessionID, Msg msg)
    {
        SentMessages?.Invoke(dwSessionID, msg);
        if (services.HasMain)
            services.Main.SendToSession(dwSessionID, msg);
    }

    /// <summary>
    /// CPartyManager::SendToShardAndFree (0x44e380): BroadcastToGameServers, except the session
    /// <paramref name="dwExceptSession"/> (0: none).
    /// </summary>
    internal void Broadcast(Msg msg, uint dwExceptSession)
    {
        SentMessages?.Invoke(0, msg);
        if (services.HasMain)
            services.Main.BroadcastToGameServers(msg, dwExceptSession);
    }

    /// <summary>
    /// CPartyManager::CreateParty (0x44e9c0): a new party of the master and the invitee with the
    /// next ID (0 skipped); null with the result set on failure (2 for a used ID, else the
    /// result of <see cref="Party.InitWithTwoMembers"/>).
    /// </summary>
    public Party? CreateParty(User master, User invitee, byte byType, out ushort wResult)
    {
        if (_partyIDCounter++ == 0xFFFFFFFF)
            _partyIDCounter = 1;
        uint dwID = _partyIDCounter;
        if (dwID == 0 || _parties.ContainsKey(dwID))
        {
            wResult = PartyResults.Failed;
            return null;
        }
        Party party = new();
        wResult = party.InitWithTwoMembers(master, dwID, invitee, byType);
        if (wResult != PartyResults.Ok)
        {
            party.Clear();
            return null;
        }
        _parties.Add(dwID, party);
        return party;
    }

    /// <summary>CPartyManager::FindParty (0x44ead0).</summary>
    public Party? FindParty(uint dwPartyID) => _parties.GetValueOrDefault(dwPartyID);

    /// <summary>
    /// CPartyManager::DisbandParty (0x44eb30): 0x3864 {1, party, 0x2C0B} to every game server; the
    /// master's matching entry of this party is removed (a stale entry ID of the master is
    /// cleared), the members' party data cleared and the party dropped.
    /// </summary>
    public void DisbandParty(uint dwPartyID)
    {
        if (!_parties.TryGetValue(dwPartyID, out Party? party))
            return;
        Broadcast(PartyMessages.Disbanded(party.ID, PartyResults.Disbanded), 0);

        User? master = Users.FindUserByJID(party.MasterJID);
        PartyRegData? listing = master != null ? FindMatchEntry(master.MatchEntryID) : null;
        if (master != null && listing != null && listing.Party == party && listing.PartyID == dwPartyID && listing.MasterJID == master.JID)
            OnCharLogout(master, listing.ID);
        else if (master != null && listing == null)
            master.MatchEntryID = 0;
        party.Clear();
        if (master == null)
            RebuildMatchListCache();
        _parties.Remove(dwPartyID);
    }
}
