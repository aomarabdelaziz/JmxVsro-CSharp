using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace OpenVSRO.ServerFramework;

/// <summary>
/// The address this server gives the certification server (Net_GetPublicIPv4Address). IPv4
/// addresses as DWORDs are in network byte order: the first octet in the low byte.
/// </summary>
public static class PublicAddress
{
    /// <summary>10/8, 172.16/12, 192.168/16.</summary>
    public static bool IsPrivateIPv4(uint dwIP) =>
        (dwIP & 0xFF) == 10 || (dwIP & 0xF0FF) == 0x10AC || (dwIP & 0xFFFF) == 0xA8C0;

    /// <summary>169.254/16 (APIPA): the address of an adapter without a network.</summary>
    public static bool IsLinkLocalIPv4(uint dwIP) => (dwIP & 0xFFFF) == 0xFEA9;

    /// <summary>
    /// 100.64/10 (shared address space, RFC 6598): carrier-grade NAT and VPN overlays such as
    /// Tailscale. Not reachable from the internet, so it is treated like a private address.
    /// </summary>
    public static bool IsSharedIPv4(uint dwIP) => (dwIP & 0xFF) == 100 && ((dwIP >> 8) & 0xC0) == 0x40;

    /// <summary>
    /// The first address that is not loopback, 0 or private, else a private one. Differences to
    /// the original, whose address table (GetIpAddrTable) normally has no disconnected adapters:
    /// adapters that are not up and link-local addresses are skipped, shared (100.64/10: CGNAT,
    /// Tailscale) addresses count as private, and of the private
    /// addresses the one of an adapter with a default gateway is taken (the original took the last
    /// one, which can be a virtual switch). The text is the PublicIP of Server.cfg when it is set,
    /// else its BindIP.
    /// </summary>
    public static bool TryFind(out string ipText, out uint dwIP)
    {
        ipText = string.Empty;
        dwIP = 0;
        try
        {
            dwIP = FindAdapterAddress();
        }
        catch (NetworkInformationException)
        {
            return false;
        }
        if (dwIP == 0)
            return false;
        ipText = ConfiguredPublicIP()
            ?? (ServerGlobals.BindIP.Length != 0 ? ServerGlobals.BindIP : null)
            ?? $"{dwIP & 0xFF}.{(dwIP >> 8) & 0xFF}.{(dwIP >> 16) & 0xFF}.{dwIP >> 24}";
        return true;
    }

    private static uint FindAdapterAddress()
    {
        uint dwPrivate = 0;
        bool bPrivateHasGateway = false;
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            IPInterfaceProperties props = nic.GetIPProperties();
            bool bGateway = props.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (UnicastIPAddressInformation info in props.UnicastAddresses)
            {
                if (info.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                uint dwAddr = BitConverter.ToUInt32(info.Address.GetAddressBytes());
                if (dwAddr == 0x0100007F || dwAddr == 0 || IsLinkLocalIPv4(dwAddr))
                    continue;
                if (!IsPrivateIPv4(dwAddr) && !IsSharedIPv4(dwAddr))
                    return dwAddr;
                if (!bPrivateHasGateway)
                {
                    dwPrivate = dwAddr;
                    bPrivateHasGateway = bGateway;
                }
            }
        }
        return dwPrivate;
    }

    /// <summary>
    /// Not in the originals: the PublicIP line of Server.cfg ("common" block or the module's own
    /// block) replaces the address text (the detected address stays); null without a valid
    /// a.b.c.d value (four parts of 1-3 digits, each at most 255).
    /// </summary>
    private static string? ConfiguredPublicIP() =>
        ServerGlobals.FindExtraValue("PublicIP") is { } value && IsIPv4Text(value) ? value : null;

    /// <summary>An a.b.c.d address: four parts of 1-3 digits, each at most 255.</summary>
    public static bool IsIPv4Text(string value)
    {
        string[] parts = value.Split('.');
        return parts.Length == 4 && parts.All(part =>
            part.Length is >= 1 and <= 3 && part.All(char.IsAsciiDigit) && int.Parse(part) <= 255);
    }
}
