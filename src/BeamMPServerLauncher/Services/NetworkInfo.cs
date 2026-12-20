using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace BeamMPServerLauncher.Services;

/// <summary>
/// Works out the addresses players use to reach the server:
///  - local (LAN) IPv4: the address of the adapter that has the default gateway,
///    so virtual adapters (VirtualBox, Hyper-V, VPN tunnels without a gateway) are skipped;
///  - public (WAN) IPv4: asked from a public "what is my IP" service, because a PC behind
///    a router can't see its own public address. See docs/DECISIONS.md.
/// </summary>
public static class NetworkInfo
{
    // Plain-text IPv4 echo services, tried in order. Both are widely used and need no account.
    private static readonly string[] PublicIpServices =
    [
        "https://api.ipify.org",
        "https://ipv4.icanhazip.com",
    ];

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BeamMPServerLauncher"); // generic, no user details
        return client;
    }

    /// <summary>The LAN IPv4 address of the adapter used for internet traffic, or null if offline.</summary>
    public static string? GetLocalIPv4()
    {
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => (Props: n.GetIPProperties(), Nic: n))
            .Select(x => new
            {
                x.Nic,
                HasGateway = x.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                                                                && !g.Address.Equals(IPAddress.Any)),
                Address = x.Props.UnicastAddresses
                    .Select(u => u.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IsLinkLocal(a)),
            })
            .Where(x => x.Address is not null)
            .ToList();

        // Prefer the adapter with a default gateway (the real LAN), then anything else that's up.
        return (candidates.FirstOrDefault(c => c.HasGateway) ?? candidates.FirstOrDefault())?.Address?.ToString();
    }

    private static bool IsLinkLocal(IPAddress a)
    {
        byte[] b = a.GetAddressBytes();
        return b[0] == 169 && b[1] == 254;
    }

    /// <summary>Asks a public service for this network's internet-facing IPv4 address.</summary>
    public static async Task<string?> GetPublicIPv4Async(CancellationToken ct = default)
    {
        foreach (string url in PublicIpServices)
        {
            try
            {
                string text = (await Http.GetStringAsync(url, ct)).Trim();
                if (IPAddress.TryParse(text, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                    return ip.ToString();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        }
        return null;
    }
}
