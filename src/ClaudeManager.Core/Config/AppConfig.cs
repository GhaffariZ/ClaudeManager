using System.Text.Json.Serialization;

namespace ClaudeManager.Core.Config;

[JsonConverter(typeof(JsonStringEnumConverter<CountryPolicyMode>))]
public enum CountryPolicyMode
{
    Blocklist,
    Allowlist
}

[JsonConverter(typeof(JsonStringEnumConverter<GeoStrategyMode>))]
public enum GeoStrategyMode
{
    PrimaryFirstWithFallback,
    StrictMultiSource
}

public sealed record CountryPolicy(
    CountryPolicyMode Mode,
    IReadOnlyList<string> BlockedCountries,
    IReadOnlyList<string> AllowedCountries);

public sealed record NetworkPolicy(
    GeoStrategyMode GeoStrategy,
    bool RequireAdapterOrProxy,
    bool AllowProxyOnlyMode,
    bool CheckIpv6Leak,
    int FallbackMinConsensus,
    int HttpTimeoutMs,
    IReadOnlyList<string> VpnAdapterKeywords,
    IReadOnlyList<string> ExcludedAdapterKeywords);

public sealed record ClaudePolicy(
    string WindowsPackageFamilyName,
    string MacBundleId,
    string LinuxExecutableOverride,
    int GracefulWaitSeconds,
    int VerifyCleanWaitSeconds,
    int WatchIntervalSeconds,
    int WatchFailureThreshold,
    bool WatchForceCloseOnDrop,
    int ActivityFreshnessSeconds);

public sealed record UiPolicy(
    bool MinimizeToTray,
    bool StartWatchOnLaunch);

/// <summary>
/// Cross-platform configuration controlling country eligibility, network/Geo-IP verification,
/// Claude Desktop lifecycle timeouts, and GUI/Watch behavior.
/// </summary>
public sealed record AppConfig(
    CountryPolicy CountryPolicy,
    NetworkPolicy NetworkPolicy,
    ClaudePolicy ClaudePolicy,
    UiPolicy UiPolicy)
{
    public static AppConfig CreateDefault() => new(
        CountryPolicy: new CountryPolicy(
            Mode: CountryPolicyMode.Blocklist,
            BlockedCountries: ["IR", "RU", "BY", "KP", "CU", "SY", "CN", "HK", "MO"],
            AllowedCountries: []),
        NetworkPolicy: new NetworkPolicy(
            GeoStrategy: GeoStrategyMode.PrimaryFirstWithFallback,
            RequireAdapterOrProxy: true,
            AllowProxyOnlyMode: true,
            CheckIpv6Leak: true,
            FallbackMinConsensus: 2,
            HttpTimeoutMs: 3500,
            VpnAdapterKeywords:
            [
                "expressvpn", "wireguard", "wintun", "openvpn", "tap-windows",
                "nordlynx", "proton", "mullvad", "surfshark", "tailscale",
                "zerotier", "clash", "mihomo", "sing-box", "singbox", "v2ray",
                "xray", "happ", "nekoray", "tun", "wg", "utun", "ipsec", "ppp", "vpn"
            ],
            ExcludedAdapterKeywords:
            [
                "wsl", "hyper-v", "vmware", "virtualbox", "loopback",
                "bluetooth", "teredo", "isatap", "docker", "br-", "veth",
                "packet filter", "lightweight filter", "winpkfilter", "npcap", "qos packet", "wfp "
            ]),
        ClaudePolicy: new ClaudePolicy(
            WindowsPackageFamilyName: "Claude_pzs8sxrjxfjjc",
            MacBundleId: "com.anthropic.claudefordesktop",
            LinuxExecutableOverride: string.Empty,
            GracefulWaitSeconds: 6,
            VerifyCleanWaitSeconds: 3,
            WatchIntervalSeconds: 5,
            WatchFailureThreshold: 2,
            WatchForceCloseOnDrop: true,
            ActivityFreshnessSeconds: 8),
        UiPolicy: new UiPolicy(
            MinimizeToTray: true,
            StartWatchOnLaunch: false));
}
