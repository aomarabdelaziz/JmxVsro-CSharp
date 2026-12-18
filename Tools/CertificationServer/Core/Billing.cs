using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using OpenVSRO.Certification.Data;

namespace OpenVSRO.Certification;

public readonly record struct SilkData(int SilkOwn, int SilkGift, int Mileage);

public enum SilkError
{
    None,
    Connection,
    Query,
    UserNotFound,
}

// Where silk data comes from: the account database, or a fixed table in tests.
public interface ISilkSource
{
    Task<(SilkData Data, SilkError Error, string Message)> GetSilkAsync(int jid);
}

// _GetSilkDataForGameServer of the account database.
public sealed class SqlSilkSource(SqlDatabase db) : ISilkSource
{
    private const string LogName = "BillingManager";

    public Task<(SilkData, SilkError, string)> GetSilkAsync(int jid) => Task.Run(() =>
    {
        int[] r;
        try
        {
            r = CertificationDb.GetSilkData(db, jid);
        }
        catch (OdbcException e)
        {
            // A failure to open the connection reads as a connection error, a failed query as a
            // query error.
            bool connect = e.Message.Contains("08001") || e.Message.Contains("08S01") || e.Message.Contains("28000")
                           || e.Message.Contains("SQLDriverConnect") || e.Message.Contains("IM002");
            return (default(SilkData), connect ? SilkError.Connection : SilkError.Query, e.Message);
        }
        Log.Trace(LogName, $"_GetSilkDataForGameServer ({jid}): {r[0]} {r[1]} {r[2]} {r[3]}");
        return r[0] != 0
            ? (default, SilkError.UserNotFound, "")
            : (new SilkData(r[1], r[2], r[3]), SilkError.None, "");
    });
}

public sealed record BillingResponse(int Status, string Reason, string Body);

// The billing web pages the game servers call (ServerCommon/CgiCallForMuiltiFarmMgr.cpp, based on
// florian0/MiniBillingServer like Replace.Certification's billing part):
//  * GET /billing_serverstate.asp -> 1;
//  * GET /billing_silkdatacall.asp?JID=<n> -> 1:<silk own>,<silk gift>,<mileage>,<md5> where md5 is
//    the lower-case hex MD5 of <JID>.<own>.<gift>.<mileage>.<key>, or an error code the game server
//    knows: -1 DB connection failed, -2 JID missing, -3 query failed, -4 user not found, -5 no key.
// Requests from addresses outside the white lists get 403, unknown pages 500 (both with the HTML
// bodies of the original).
public sealed class BillingServer
{
    private const string LogName = "BillingManager";

    private readonly List<string> _whitelistHosts;
    private readonly List<IPAddress> _whitelistIPs;
    private readonly string? _silkHashKey;
    private readonly ISilkSource _source;
    private long _requests;
    private long _denied;
    private long _silkCalls;

    public BillingServer(IEnumerable<string> whitelistHosts, IEnumerable<IPAddress> whitelistIPs, string? silkHashKey,
                         ISilkSource source)
    {
        _whitelistHosts = [.. whitelistHosts];
        _whitelistIPs = [.. whitelistIPs];
        _silkHashKey = silkHashKey;
        _source = source;
    }

    public bool HasSilkHashKey => _silkHashKey != null;
    public long Requests => Interlocked.Read(ref _requests);
    public long Denied => Interlocked.Read(ref _denied);
    public long SilkCalls => Interlocked.Read(ref _silkCalls);

    // Raised after every answered request: peer, target, status, body.
    public event Action<IPAddress, string, int, string>? Answered;

    public static string Md5Hex(string text) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.ASCII.GetBytes(text)));

    // Body of the silk data answer.
    public static string SilkAnswer(int jid, SilkData d, string key) =>
        $"1:{d.SilkOwn},{d.SilkGift},{d.Mileage},{Md5Hex($"{jid}.{d.SilkOwn}.{d.SilkGift}.{d.Mileage}.{key}")}";

    private async Task<bool> AllowedAsync(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        if (_whitelistIPs.Contains(ip))
            return true;
        foreach (string host in _whitelistHosts)
        {
            try
            {
                foreach (IPAddress a in await Dns.GetHostAddressesAsync(host).ConfigureAwait(false))
                {
                    if ((a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).Equals(ip))
                        return true;
                }
            }
            catch (SocketException)
            {
            }
        }
        return false;
    }

    // Answers one request target (path and query) from a peer.
    public async Task<BillingResponse> RespondAsync(IPAddress peer, string target)
    {
        Interlocked.Increment(ref _requests);
        Log.Trace(LogName, "REQUEST: " + target);
        if (!await AllowedAsync(peer).ConfigureAwait(false))
        {
            Interlocked.Increment(ref _denied);
            Log.Error(LogName, $"Access Denied: {target} from {peer}");
            return new BillingResponse(403, "Access denied", "<HTML><BODY>Access denied</BODY></HTML>");
        }
        int q = target.IndexOf('?');
        string path = PercentDecode(q < 0 ? target : target[..q]).ToLowerInvariant();
        string query = q < 0 ? "" : target[(q + 1)..];
        switch (path)
        {
            case "/billing_serverstate.asp":
                return Ok("1");
            case "/billing_silkdatacall.asp":
            {
                Interlocked.Increment(ref _silkCalls);
                if (QueryParam(query, "JID") is not { } j || !int.TryParse(j.Trim(), out int jid))
                {
                    Log.Warn(LogName, "Handle: Invalid JID format");
                    return Ok("-2");
                }
                if (_silkHashKey is not { } key)
                {
                    Log.Error(LogName, $"silk data for JID {jid}: no silk hash key configured");
                    return Ok("-5");
                }
                (SilkData d, SilkError err, string msg) = await _source.GetSilkAsync(jid).ConfigureAwait(false);
                switch (err)
                {
                    case SilkError.None:
                        return Ok(SilkAnswer(jid, d, key));
                    case SilkError.Connection:
                        Log.Error(LogName, "account DB connection failed: " + msg);
                        return Ok("-1");
                    case SilkError.Query:
                        Log.Error(LogName, $"_GetSilkDataForGameServer ({jid}) failed: {msg}");
                        return Ok("-3");
                    default:
                        Log.Warn(LogName, $"_GetSilkDataForGameServer ({jid}): user not found");
                        return Ok("-4");
                }
            }
            default:
                Log.Error(LogName, "Unhandled Request");
                return new BillingResponse(500, "Internal Server error", "<HTML><BODY>Unhandled Request</BODY></HTML>");
        }
    }

    private static BillingResponse Ok(string body) => new(200, "OK", body);

    private static string? QueryParam(string query, string name)
    {
        foreach (string pair in query.Split('&'))
        {
            int eq = pair.IndexOf('=');
            string k = eq < 0 ? pair : pair[..eq];
            if (k.Equals(name, StringComparison.OrdinalIgnoreCase))
                return PercentDecode(eq < 0 ? "" : pair[(eq + 1)..]);
        }
        return null;
    }

    public static string PercentDecode(string s)
    {
        List<byte> o = new(s.Length);
        for (int i = 0; i < s.Length; ++i)
        {
            char c = s[i];
            if (c == '+')
            {
                o.Add((byte)' ');
            }
            else if (c == '%' && i + 2 < s.Length && Uri.IsHexDigit(s[i + 1]) && Uri.IsHexDigit(s[i + 2]))
            {
                o.Add(Convert.ToByte(s.Substring(i + 1, 2), 16));
                i += 2;
            }
            else
            {
                o.AddRange(Encoding.UTF8.GetBytes(c.ToString()));
            }
        }
        return Encoding.UTF8.GetString([.. o]);
    }

    // Accepts HTTP connections until the token is cancelled.
    public async Task RunAsync(TcpListener listener, CancellationToken ct)
    {
        Log.Info(LogName, $"Listening on http://{listener.LocalEndpoint}/");
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException e)
            {
                Log.Error(LogName, "accept failed: " + e.Message);
                await Task.Delay(100, CancellationToken.None).ConfigureAwait(false);
                continue;
            }
            _ = ServeAsync(client, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                IPAddress peer = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                NetworkStream stream = client.GetStream();
                byte[] chunk = new byte[1024];
                List<byte> head = [];
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                // Request head only (the pages are GET requests without a body).
                while (true)
                {
                    int n = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false);
                    if (n == 0)
                        return;
                    head.AddRange(chunk.AsSpan(0, n));
                    string so = Encoding.ASCII.GetString([.. head]);
                    if (so.Contains("\r\n\r\n") || so.Contains("\n\n"))
                        break;
                    if (head.Count > 16 * 1024)
                        return;
                }
                string text = Encoding.ASCII.GetString([.. head]);
                string line = text.Split('\n')[0].Trim();
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string method = parts.Length > 0 ? parts[0] : "";
                string target = parts.Length > 1 ? parts[1] : "/";
                int scheme = target.IndexOf("://", StringComparison.Ordinal);
                if (scheme >= 0)
                {
                    // absolute form: drop scheme and authority
                    int slash = target.IndexOf('/', scheme + 3);
                    target = slash < 0 ? "/" : target[slash..];
                }
                bool head_ = method.Equals("HEAD", StringComparison.OrdinalIgnoreCase);
                BillingResponse resp = method.ToUpperInvariant() is "GET" or "POST" or "HEAD"
                    ? await RespondAsync(peer, target).ConfigureAwait(false)
                    : new BillingResponse(405, "Method Not Allowed", "");
                Answered?.Invoke(peer, target, resp.Status, resp.Body);
                byte[] body = Encoding.UTF8.GetBytes(resp.Body);
                string header = $"HTTP/1.1 {resp.Status} {resp.Reason}\r\nContent-Type: text/html; charset=utf-8\r\n" +
                                $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header), ct).ConfigureAwait(false);
                if (!head_)
                    await stream.WriteAsync(body, ct).ConfigureAwait(false);
                client.Client.Shutdown(SocketShutdown.Both);
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
            }
        }
    }
}
