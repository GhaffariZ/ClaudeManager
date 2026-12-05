using System.Net.NetworkInformation;
using System.Net.Sockets;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Platform;

public sealed record RawAdapterInfo(
    string Name,
    string Description,
    string InterfaceType,
    bool IsUp,
    IReadOnlyList<string> UnicastIps);

/// <summary>
/// Shared adapter and proxy classification across Windows, macOS, and Linux.
/// </summary>
public static class NetworkClassifier
{
    private static readonly string[] AlwaysExcludedFilterKeywords =
    [
        "packet filter", "lightweight filter", "winpkfilter", "npcap", "qos packet", "wfp ", "mac layer"
    ];

    public static IReadOnlyList<RawAdapterInfo> EnumerateSystemAdapters()
    {
        var list = new List<RawAdapterInfo>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

            var ips = new List<string>();
            try
            {
                foreach (var uni in nic.GetIPProperties().UnicastAddresses)
                {
                    if (uni.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6 &&
                        !uni.Address.IsIPv6LinkLocal)
                    {
                        ips.Add(uni.Address.ToString());
                    }
                }
            }
            catch
            {
                // Some virtual adapters restrict IP property queries
            }

            list.Add(new RawAdapterInfo(
                nic.Name,
                nic.Description,
                nic.NetworkInterfaceType.ToString(),
                IsUp: true,
                ips));
        }

        return list;
    }

    public static NetworkSnapshot BuildSnapshot(
        IEnumerable<RawAdapterInfo> rawAdapters,
        ProxyInfo proxy,
        NetworkPolicy policy,
        Func<RawAdapterInfo, bool>? extraVpnMatcher = null)
    {
        var vpnAdapters = new List<VpnAdapterInfo>();
        var otherAdapters = new List<VpnAdapterInfo>();

        foreach (var nic in rawAdapters)
        {
            if (!nic.IsUp) continue;

            var combined = $"{nic.Name} {nic.Description}".ToLowerInvariant();
            if (AlwaysExcludedFilterKeywords.Any(k => combined.Contains(k, StringComparison.OrdinalIgnoreCase)) ||
                policy.ExcludedAdapterKeywords.Any(k => combined.Contains(k, StringComparison.OrdinalIgnoreCase)))
            {
                otherAdapters.Add(new VpnAdapterInfo(nic.Name, nic.Description, nic.InterfaceType, false, nic.UnicastIps));
                continue;
            }

            var isVpn = extraVpnMatcher?.Invoke(nic) ?? DefaultIsVpnAdapter(nic, combined, policy);
            var info = new VpnAdapterInfo(nic.Name, nic.Description, nic.InterfaceType, isVpn, nic.UnicastIps);
            if (isVpn)
            {
                vpnAdapters.Add(info);
            }
            else
            {
                otherAdapters.Add(info);
            }
        }

        var hasVpnAdapter = vpnAdapters.Count > 0;
        var hasAny = hasVpnAdapter || proxy.IsEnabled;
        var isProxyOnly = !hasVpnAdapter && proxy.IsEnabled;

        return new NetworkSnapshot(vpnAdapters, otherAdapters, proxy, hasAny, isProxyOnly);
    }

    public static bool DefaultIsVpnAdapter(RawAdapterInfo nic, string combinedLower, NetworkPolicy policy)
    {
        if (nic.InterfaceType is "Ppp" or "Tunnel")
        {
            return true;
        }

        return policy.VpnAdapterKeywords.Any(k => combinedLower.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    public static ProxyInfo ReadEnvironmentProxy()
    {
        foreach (var varName in new[] { "HTTPS_PROXY", "https_proxy", "ALL_PROXY", "all_proxy", "HTTP_PROXY", "http_proxy" })
        {
            var val = Environment.GetEnvironmentVariable(varName);
            if (!string.IsNullOrWhiteSpace(val))
            {
                return new ProxyInfo(true, val.Trim(), null, $"Env ({varName})");
            }
        }

        return new ProxyInfo(false, null, null, "None");
    }
}
