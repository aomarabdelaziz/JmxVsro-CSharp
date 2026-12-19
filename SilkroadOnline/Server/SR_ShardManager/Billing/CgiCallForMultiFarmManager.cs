using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;

namespace OpenVSRO.ShardManager.Billing;

/// <summary>
/// HTTP calls to the billing web server of a multi-farm setup (CCgiCallForMuiltiFarmMgr,
/// CgiCallForMuiltiFarmMgr.cpp; g_pCgiCallForMuiltiFarmMgr). The main process sets
/// <see cref="BaseUrl"/> (the directory of the .asp pages, with a trailing '/') from
/// BILLING_SERVER_URL.
/// </summary>
public sealed class CgiCallForMultiFarmManager
{
    private static readonly HttpClient s_client = CreateClient();

    /// <summary>+04 m_strBaseURL.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>The page reader (<see cref="HttpGet"/>; tests replace it).</summary>
    public Func<string, string?> Get { get; init; } = url => HttpGet(url, out _);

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
}

/// <summary>
/// The task that watches the billing server of a multi-farm shard
/// (CMultifarmBillingServerActivatedChecker, MultifarmBillingChecker.cpp; task 0x01000010). It is
/// registered with the other tasks and started by InitGameWorld.
/// </summary>
public sealed class MultifarmBillingChecker(CgiCallForMultiFarmManager billing) : ServiceObject
{
    private readonly ManualResetEventSlim _stop = new();

    /// <summary>
    /// vf03 (0x41c720): asks the billing web every 60 s. A dead billing server stops the process
    /// on purpose (the original writes to address 0; here <see cref="Environment.FailFast(string)"/>).
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        if (task.IsStopping)
            return;
        for (;;)
        {
            if (!billing.CheckBillingServerState())
            {
                Log.Printf(LogFlags.FatalToFile, "BillingServer is Dead!!");
                Log.AppendFatalLine("BillingServer is Dead!!");
                Environment.FailFast("BillingServer is Dead!!");
                break;
            }
            _stop.Wait(60000);
            if (task.IsStopping)
                break;
        }
        Log.Printf(LogFlags.Fatal, "CMultifarmBillingServerActivatedChecker Thread Closed!");
    }

    /// <summary>Not in the original (its Sleep(60000) delays the stop): the wait ends at once.</summary>
    public override void SignalStop() => _stop.Set();
}
