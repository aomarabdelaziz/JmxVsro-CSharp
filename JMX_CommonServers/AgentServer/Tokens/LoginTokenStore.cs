using System.Globalization;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer.Tokens;

/// <summary>
/// A login handed over by the GatewayServer (0x6203): the client must log in here (0x6103) with
/// the token's ID, from the same address, with the same account and password.
/// </summary>
public sealed class LoginToken
{
    public uint TokenId { get; init; }
    public long CreatedAt { get; init; }
    public uint ClientIP { get; init; }             // network order
    public string Account { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public uint JID { get; init; }
    public byte SecurityPrimary { get; init; }
    public byte SecurityContent { get; init; }
    /// <summary>Extras of the gateway's certification row, passed on to the GlobalManager in 0x6201.</summary>
    public ushort Extra1 { get; init; }
    public uint Extra2 { get; init; }
}

/// <summary>What a redeemed token grants.</summary>
public readonly record struct LoginGrant(uint JID, byte SecurityPrimary, byte SecurityContent);

/// <summary>
/// The login tokens by ID (CTokenManager). A token is used up by the first login attempt, right
/// or wrong, or dropped after <see cref="TimeoutMs"/>. Used by the main process thread only.
/// </summary>
public sealed class LoginTokenStore
{
    public const uint TimeoutMs = 10000;
    private const int IdBatch = 500;

    private readonly Dictionary<uint, LoginToken> _tokens = [];
    // The token IDs: from 1, refilled in batches of 500; freed IDs are used again last.
    private readonly Queue<uint> _freeIds = new();
    private uint _nextId = 1;

    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    public int Count => _tokens.Count;

    /// <summary>The next token ID of the pool.</summary>
    public uint NextId()
    {
        if (_freeIds.Count == 0)
        {
            for (int i = 0; i < IdBatch; i++)
                _freeIds.Enqueue(_nextId++);
        }
        return _freeIds.Dequeue();
    }

    /// <summary>Stores the token; false when its ID is taken.</summary>
    public bool Add(LoginToken token) => _tokens.TryAdd(token.TokenId, token);

    /// <summary>The token's extras; false for an unknown ID.</summary>
    public bool TryGetExtras(uint tokenId, out ushort extra1, out uint extra2)
    {
        bool found = _tokens.TryGetValue(tokenId, out LoginToken? token);
        extra1 = token?.Extra1 ?? 0;
        extra2 = token?.Extra2 ?? 0;
        return found;
    }

    /// <summary>
    /// Uses the token up and checks the address, account and password (case-sensitive, as the
    /// original's CompareStringA). Null for an unknown ID or a mismatch. Without
    /// <paramref name="checkAddress"/> (Server.cfg login_ip_check off) the client may come from
    /// another address than the one it logged in from at the Gateway.
    /// </summary>
    public LoginGrant? Redeem(uint tokenId, uint clientIP, string account, string password, bool checkAddress = true)
    {
        if (!_tokens.Remove(tokenId, out LoginToken? token))
            return null;
        _freeIds.Enqueue(token.TokenId);
        bool match = (!checkAddress || token.ClientIP == clientIP) && SameText(token.Account, account) && SameText(token.Password, password);
        return match ? new LoginGrant(token.JID, token.SecurityPrimary, token.SecurityContent) : null;
    }

    private static bool SameText(string a, string b) =>
        CultureInfo.CurrentCulture.CompareInfo.Compare(a, b, CompareOptions.None) == 0;

    /// <summary>Drops (and logs) the tokens older than <see cref="TimeoutMs"/>.</summary>
    public void ExpireOld()
    {
        if (_tokens.Count == 0)
            return;
        long now = Clock();
        List<LoginToken>? expired = null;
        foreach (LoginToken token in _tokens.Values)
        {
            if (now - token.CreatedAt > TimeoutMs)
                (expired ??= []).Add(token);
        }
        foreach (LoginToken token in expired ?? [])
        {
            long elapsed = now - token.CreatedAt;
            Log.Warning($"Token Timeout! [token id: {token.TokenId}, jid: {token.JID}, elapsed: {(uint)elapsed} ms (created: {(uint)token.CreatedAt}, cur: {(uint)now})]");
            _tokens.Remove(token.TokenId);
            _freeIds.Enqueue(token.TokenId);
        }
    }

    public void Clear()
    {
        foreach (uint id in _tokens.Keys)
            _freeIds.Enqueue(id);
        _tokens.Clear();
    }
}
