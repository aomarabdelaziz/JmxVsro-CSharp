using System.Runtime.InteropServices;
using System.Text;
using OpenVSRO.GlobalManager.Users;

namespace OpenVSRO.GlobalManager.Billing;

/// <summary>What the billing manager decided about a request.</summary>
public enum BillingDecision
{
    Rejected = 0,
    Accepted = 1,
    /// <summary>Sent to the billing server; its answer replies to the AgentServer later.</summary>
    Pending = 2,
}

/// <summary>
/// The billing of the division. Without a billing server (<see cref="DummyBillingManager"/>)
/// every request is accepted; <see cref="StandardBillingManager"/> asks the external billing
/// server. All calls come from the main process thread.
/// </summary>
public interface IBillingManager : IDisposable
{
    string Name { get; }

    /// <summary>The billing server accepted this server (always true without one).</summary>
    bool IsReady { get; }

    bool Initialize(BillingSettings settings);
    bool Start();
    void Stop();

    /// <summary>0x6201: a user logged in.</summary>
    BillingDecision UserLoggedIn(ContentUser user);

    /// <summary>0x6202: users logged out (one, or a part of up to 1000).</summary>
    void UsersLoggedOut(ReadOnlySpan<uint> jids, bool single);

    /// <summary>0x620C: a shard re-registered its users (after a GlobalManager restart).</summary>
    void ShardUsersAdded();

    /// <summary>0x6900: the billing information of a logged-in user.</summary>
    BillingDecision RequestUserInfo(uint jid);

    /// <summary>0x6904 {DWORD, DWORD, DWORD}: forwarded to the billing server as 0x800A.</summary>
    BillingDecision ForwardUserEvent(uint first, uint second, uint third);
}

/// <summary>No billing server: every request is accepted.</summary>
public sealed class DummyBillingManager : IBillingManager
{
    public string Name => "none (no billing server)";
    public bool IsReady => true;
    public bool Initialize(BillingSettings settings) => true;
    public bool Start() => true;
    public void Stop() { }
    public void Dispose() { }
    public BillingDecision UserLoggedIn(ContentUser user) => BillingDecision.Accepted;
    public void UsersLoggedOut(ReadOnlySpan<uint> jids, bool single) { }
    public void ShardUsersAdded() { }
    public BillingDecision RequestUserInfo(uint jid) => BillingDecision.Accepted;
    public BillingDecision ForwardUserEvent(uint first, uint second, uint third) => BillingDecision.Accepted;
}

/// <summary>The [billing] section of billing.ini next to the exe (defaults without the file).</summary>
public sealed partial record BillingSettings(int Type, string Address, ushort Port, ushort PoolSize)
{
    public const string FileName = "./billing.ini";

    /// <summary>Type 1: the standard billing server; anything else: none.</summary>
    public bool UsesBillingServer => Type == 1;

    public static BillingSettings Load(string path = FileName)
    {
        StringBuilder address = new(16);
        GetPrivateProfileString("billing", "ip", "127.0.0.1", address, 16, path);
        return new BillingSettings(
            (int)GetPrivateProfileInt("billing", "type", 0, path),
            address.ToString(),
            (ushort)GetPrivateProfileInt("billing", "port", 18810, path),
            (ushort)GetPrivateProfileInt("billing", "poolsize", 0x2000, path));
    }

    /// <summary>The manager of the settings (not initialised yet).</summary>
    public IBillingManager CreateManager(Func<IBillingManager> standard) =>
        UsesBillingServer ? standard() : new DummyBillingManager();

    [LibraryImport("kernel32.dll", EntryPoint = "GetPrivateProfileIntW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetPrivateProfileInt(string section, string key, int defaultValue, string file);

    [DllImport("kernel32.dll", EntryPoint = "GetPrivateProfileStringW", CharSet = CharSet.Unicode)]
    private static extern uint GetPrivateProfileString(string section, string key, string defaultValue,
                                                       StringBuilder buffer, uint size, string file);
}
