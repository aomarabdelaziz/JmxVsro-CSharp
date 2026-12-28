using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;

namespace JmxVsro.ServerCommon.Billing;

/// <summary>
/// HTTP calls to the billing web server of a multi-farm setup (CCgiCallForMuiltiFarmMgr,
/// ServerCommon\CgiCallForMuiltiFarmMgr.cpp; g_pCgiCallForMuiltiFarmMgr). The main process sets
/// <see cref="BaseUrl"/> (the directory of the .asp pages, with a trailing '/'): the shard manager
/// from BILLING_SERVER_URL, the game server from the shard information (0x3C06). The game server
/// reads the silk of a player with <see cref="GetSilkData"/>.
/// </summary>
/// <remarks>One object per server instead of the static singleton.</remarks>
public sealed class CgiCallForMultiFarmManager
{
    private static readonly HttpClient s_client = CreateClient();

    /// <summary>+04 m_strBaseURL.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>The page reader (<see cref="HttpGet"/>; tests replace it).</summary>
    public Func<string, string?> Get { get; init; } = url => HttpGet(url, out _);

    /// <summary>
    /// The page reader with the time it took (<see cref="HttpGet"/>; the silk call logs a slow
    /// answer). Tests replace it.
    /// </summary>
    public Func<string, (string? Page, uint Elapsed)> GetTimed { get; init; } = url => (HttpGet(url, out uint dwElapsed), dwElapsed);

    /// <summary>
    /// The key of the silk answer's MD5 (SilkDataHashKey). Not in the original, which has it in the
    /// binary: the rewrite reads it from the SilkDataHashKey line of the module's Server.cfg block;
    /// without it every silk answer fails the check.
    /// </summary>
    public string SilkDataHashKey { get; set; } = string.Empty;

    private static HttpClient CreateClient()
    {
        HttpClient client = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SR_GameServer", null));
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        return client;
    }

    /// <summary>
    /// CCgiCallForMuiltiFarmMgr::HttpGet (0x48c6e0): the page at the URL (at most 255 bytes) and
    /// the time it took; null when the page cannot be opened, is empty or does not fit.
    /// </summary>
    public static string? HttpGet(string url, out uint dwElapsed)
    {
        dwElapsed = 0;
        if (url.Length < 1)
            return null;
        Stopwatch watch = Stopwatch.StartNew();
        byte[] body;
        try
        {
            body = s_client.GetByteArrayAsync(url).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            return null;
        }
        if (body.Length >= 0x100 || body.Length == 0)
            return null;
        dwElapsed = (uint)watch.ElapsedMilliseconds;
        return Encoding.ASCII.GetString(body);
    }

    /// <summary>
    /// CCgiCallForMuiltiFarmMgr::CheckBillingServerState (0x48c830): GET
    /// &lt;base&gt;billing_serverstate.asp; true when the page answers "1" (atol).
    /// </summary>
    public bool CheckBillingServerState()
    {
        if (BaseUrl.Length == 0)
        {
            Log.Printf(LogFlags.Fatal, "Failed to getting silk data: Empty URL!!!");
            return false;
        }
        string? answer = Get($"{BaseUrl}billing_serverstate.asp");
        if (answer == null)
        {
            Log.Printf(LogFlags.Fatal, "Failed to initialize billing server: can't open URL!");
            return false;
        }
        int nTerminator = answer.IndexOf('\0');
        if (nTerminator >= 0)
            answer = answer[..nTerminator];
        if (answer.Length == 0)
        {
            Log.Printf(LogFlags.Fatal, "Failed to initialize billing server: return value is empty!");
            return false;
        }
        int nState = ServerConfig.Atol(answer);
        if (nState != 1)
        {
            Log.Printf(LogFlags.Fatal, $"Failed to initialize billing server: invalid return value ({nState})");
            return false;
        }
        return true;
    }

    /// <summary>
    /// CCgiCallForMuiltiFarmMgr::SplitAt (sub_6A1330): the text before the first
    /// <paramref name="chDelim"/> and the text after it; false (both untouched) without the delimiter.
    /// </summary>
    public static bool SplitAt(string text, char chDelim, ref string left, ref string right)
    {
        int nPos = text.IndexOf(chDelim);
        if (nPos < 0)
            return false;
        left = text[..nPos];
        right = text[(nPos + 1)..];
        return true;
    }

    /// <summary>
    /// CCgiCallForMuiltiFarmMgr::ParseResult (sub_6A1450): an answer "1:&lt;a&gt;,&lt;b&gt;,&lt;c&gt;...";
    /// the code before ':' must be "1", then the three values (atol); <paramref name="text"/> keeps
    /// the text from the third value on. False (logged with <paramref name="what"/>) for another
    /// code or fewer than three values.
    /// </summary>
    public static bool ParseResult(ref string text, int[] values, string what)
    {
        string original = text;
        string code = string.Empty;
        string value = string.Empty;
        SplitAt(text, ':', ref code, ref text);
        if (code != "1")
        {
            Log.Printf(LogFlags.Fatal, $"Failed to {what}: unknown success code ({code})");
            return false;
        }
        for (int nIndex = 0; ; )
        {
            if (nIndex == 2)
            {
                value = text;
            }
            else if (!SplitAt(text, ',', ref value, ref text))
            {
                Log.Printf(LogFlags.Fatal, $"Failed to {what}: failed to parse result string [{original}]");
                return false;
            }
            values[nIndex++] = ServerConfig.Atol(value);
            if (nIndex >= 3)
                return true;
        }
    }

    /// <summary>
    /// CCgiCallForMuiltiFarmMgr::GetSilkData (sub_6A1750): GET
    /// &lt;base&gt;billing_silkdatacall.asp?JID=&lt;JID&gt;. A negative answer is an error code
    /// (logged); otherwise "1:&lt;silk&gt;,&lt;gift&gt;,&lt;point&gt;,&lt;md5&gt;" whose MD5 (lower-case hex
    /// of "&lt;JID&gt;.&lt;silk&gt;.&lt;gift&gt;.&lt;point&gt;.&lt;key&gt;") must match. The amounts are 0
    /// unless it succeeds; an answer slower than 0.5 s is logged.
    /// </summary>
    public bool GetSilkData(uint dwJID, out int nSilk, out int nSilkGift, out int nSilkPoint)
    {
        nSilk = 0;
        nSilkGift = 0;
        nSilkPoint = 0;
        (string? answer, uint dwElapsed) = GetTimed($"{BaseUrl}billing_silkdatacall.asp?JID={unchecked((int)dwJID)}");
        if (answer == null)
        {
            Log.Printf(LogFlags.Fatal, "Failed to getting silk data: can't open URL!");
            return false;
        }
        int nTerminator = answer.IndexOf('\0');
        if (nTerminator >= 0)
            answer = answer[..nTerminator];
        if (answer.Length == 0)
        {
            Log.Printf(LogFlags.Fatal, "Failed to getting silk data: return value is empty!");
            return false;
        }
        if (dwElapsed > 500)
            Log.Printf(LogFlags.Fatal, $"It takes time more than 0.5 sec [{dwElapsed} ms]");

        if (answer[0] == '-')
        {
            int nError = ServerConfig.Atol(answer);
            Log.Printf(LogFlags.Fatal, nError switch
            {
                -5 => "Failed to getting silk data: MD5 hashing error",
                -4 => $"Failed to getting silk data: can't find the user [JID: {unchecked((int)dwJID)}]",
                -3 => "Failed to getting silk data: query failed",
                -2 => "Failed to getting silk data: JID field is missing",
                -1 => "Failed to getting silk data: DB Connection Failed",
                _ => $"Failed to getting silk data: invalid error code ({nError})",
            });
            return false;
        }

        int[] values = new int[3];
        if (!ParseResult(ref answer, values, "getting silk data"))
            return false;
        // "<third>,<md5>": the MD5 is what remains after the third value.
        string third = string.Empty;
        SplitAt(answer, ',', ref third, ref answer);
        string hash = Convert.ToHexStringLower(MD5.HashData(Encoding.ASCII.GetBytes(
            $"{unchecked((int)dwJID)}.{values[0]}.{values[1]}.{values[2]}.{SilkDataHashKey}")));
        if (hash == answer)
        {
            nSilk = values[0];
            nSilkGift = values[1];
            nSilkPoint = values[2];
            return true;
        }
        // "recv" shows the received MD5 (the binary shows the text of the third value).
        Log.Printf(LogFlags.Fatal, $"Failed to getting silk data: received md5 string is invalid [recv: {answer}, gen: {hash}]");
        return false;
    }
}
