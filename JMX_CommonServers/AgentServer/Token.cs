using System.Globalization;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// A login token. The GatewayServer hands a certified login over with 0x6203 (relayed): the
// AgentServer keeps it as a token and answers 0xA203 with the token ID, which the gateway gives
// the client. The client then logs in here (0x6103) with that ID, its account name and password;
// the token is used up by the first attempt, or dropped after 10 s.
public sealed class Token
{
    public uint TokenId { get; init; }
    public uint ClientIP;               // the 0x6103 must come from this address (network order)
    public string Id = string.Empty;    // account name
    public string Password = string.Empty;
    public uint JID;
    public byte SecPrimary;
    public byte SecContent;
    public long CreateTick { get; init; } = Environment.TickCount64;
    public ushort W50;                  // extras of the gateway's certification row, passed on
    public uint Dw54;                   // to the GlobalManager in 0x6201
}

// The tokens by ID (CTokenManager), with the token ID pool. Used by the main process only.
public sealed class TokenManager
{
    public const uint TimeoutMs = 10000;
    public const byte TimerId = 2;          // process timer of the timeout check
    public const uint TimerPeriod = 3000;

    public static readonly TokenManager Instance = new();

    private readonly SortedDictionary<uint, Token> _tokens = [];
    // The token IDs (the overlap job ID pool class of the original): from 1, refilled in steps
    // of 500, freed IDs are used again last.
    private readonly Queue<uint> _freeIds = new();
    private uint _nextId = 1;

    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    public int Count => _tokens.Count;

    // A new token with an ID of the pool and the creation tick.
    public Token Create()
    {
        if (_freeIds.Count == 0)
        {
            for (int i = 0; i < 500; ++i)
                _freeIds.Enqueue(_nextId++);
        }
        return new Token { TokenId = _freeIds.Dequeue(), CreateTick = Clock() };
    }

    private void Delete(Token token) => _freeIds.Enqueue(token.TokenId);

    // False when the ID is taken (the token is not stored).
    public bool Add(Token token) => _tokens.TryAdd(token.TokenId, token);

    // The extras of a token (both 0 first). False for unknown IDs.
    public bool GetExtra(uint dwTokenId, out ushort w50, out uint dw54)
    {
        w50 = 0;
        dw54 = 0;
        if (!_tokens.TryGetValue(dwTokenId, out Token? token))
            return false;
        w50 = token.W50;
        dw54 = token.Dw54;
        return true;
    }

    // Removes the token and checks it: the address, the name and the password (case-sensitive,
    // CompareStringA with flags 0). On a match the JID and the security groups are returned and
    // the result is true. The token is deleted either way; false for unknown IDs.
    public bool Consume(uint dwTokenId, uint dwClientIP, string id, string password,
                        out uint dwJID, out byte bySecPrimary, out byte bySecContent)
    {
        dwJID = 0;
        bySecPrimary = 0;
        bySecContent = 0;
        if (!_tokens.Remove(dwTokenId, out Token? token))
            return false;
        bool bResult = false;
        if (token.ClientIP == dwClientIP && CompareExact(token.Id, id) && CompareExact(token.Password, password))
        {
            dwJID = token.JID;
            bySecPrimary = token.SecPrimary;
            bySecContent = token.SecContent;
            bResult = true;
        }
        Delete(token);
        return bResult;
    }

    // CompareStringA(LOCALE_USER_DEFAULT, 0, ...) == CSTR_EQUAL.
    private static bool CompareExact(string a, string b) =>
        CultureInfo.CurrentCulture.CompareInfo.Compare(a, b, CompareOptions.None) == 0;

    public void RemoveAll()
    {
        foreach (Token token in _tokens.Values)
            Delete(token);
        _tokens.Clear();
    }

    // Deletes (and logs) the tokens older than TimeoutMs.
    public void CheckTimeout()
    {
        if (_tokens.Count == 0)
            return;
        long qwNow = Clock();
        foreach (Token token in _tokens.Values.ToList())
        {
            long qwElapsed = qwNow - token.CreateTick;
            if (qwElapsed <= TimeoutMs)
                continue;
            Log.Printf(0x1000000, $"Token Timeout! [token id: {token.TokenId}, jid: {token.JID}, elapsed: {(uint)qwElapsed} ms (created: {(uint)token.CreateTick}, cur: {(uint)qwNow})]");
            _tokens.Remove(token.TokenId);
            Delete(token);
        }
    }
}
