using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class GeoConsensusTests
{
    private static NetworkSnapshot SafeTunNetwork() => new(
        ActiveVpnAdapters: [new VpnAdapterInfo("ExpressVPN", "ExpressVPN Tunnel", "Unknown", true, ["10.99.0.2"])],
        OtherAdapters: [],
        SystemProxy: new ProxyInfo(false, null, null, "None"),
        HasActiveVpnOrProxy: true,
        IsProxyOnlyMode: false);

    [Fact]
    public void PrimarySafeCountryWithNoIpv6Leak_ReturnsSafe()
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var geo = new GeoCheckBatch(
            Probes: [new GeoProbeResult("ipcheck.ing", true, "146.70.255.7", 4, "AE", "United Arab Emirates", "M247", null)],
            UsedFallback: false,
            PrimaryError: null,
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "IPv6 unreachable"));

        var report = guard.Evaluate(SafeTunNetwork(), geo, cfg);

        Assert.Equal(SafetyVerdict.Safe, report.Verdict);
        Assert.Equal("AE", report.CountryCode);
        Assert.Empty(report.BlockReasons);
    }

    [Theory]
    [InlineData("IR")]
    [InlineData("RU")]
    [InlineData("KP")]
    [InlineData("SY")]
    [InlineData("CU")]
    [InlineData("BY")]
    public void PrimaryBlockedCountry_FailsClosed(string blockedCode)
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var geo = new GeoCheckBatch(
            Probes: [new GeoProbeResult("ipcheck.ing", true, "198.51.100.5", 4, blockedCode, "Blocked", null, null)],
            UsedFallback: false,
            PrimaryError: null,
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "IPv6 unreachable"));

        var report = guard.Evaluate(SafeTunNetwork(), geo, cfg);

        Assert.Equal(SafetyVerdict.Blocked, report.Verdict);
        Assert.NotEmpty(report.BlockReasons);
    }

    [Fact]
    public void FallbackProvidersDisagree_FailsClosed()
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var geo = new GeoCheckBatch(
            Probes:
            [
                new GeoProbeResult("Cloudflare Trace", true, "198.51.100.1", 4, "DE", "Germany", null, null),
                new GeoProbeResult("ipwho.is", true, "198.51.100.2", 4, "NL", "Netherlands", null, null)
            ],
            UsedFallback: true,
            PrimaryError: "Timeout",
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6"));

        var report = guard.Evaluate(SafeTunNetwork(), geo, cfg);

        Assert.Equal(SafetyVerdict.Blocked, report.Verdict);
        Assert.Contains(report.BlockReasons, r => r.Contains("disagree", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ipv6LeakInBlockedCountry_FailsClosedEvenIfIpv4IsSafe()
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var geo = new GeoCheckBatch(
            Probes: [new GeoProbeResult("ipcheck.ing", true, "146.70.255.7", 4, "AE", "UAE", null, null)],
            UsedFallback: false,
            PrimaryError: null,
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.BlockedLeak, "2001:db8::1", "IR", "IPv6 leaked IR"));

        var report = guard.Evaluate(SafeTunNetwork(), geo, cfg);

        Assert.Equal(SafetyVerdict.Blocked, report.Verdict);
        Assert.Contains(report.BlockReasons, r => r.Contains("IPv6", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProxyOnlyWithoutTun_ReturnsSafeWithWarningsWhenAllowed()
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var proxyNetwork = new NetworkSnapshot(
            ActiveVpnAdapters: [],
            OtherAdapters: [],
            SystemProxy: new ProxyInfo(true, "127.0.0.1:10809", null, "Windows HKCU Proxy"),
            HasActiveVpnOrProxy: true,
            IsProxyOnlyMode: true);
        var geo = new GeoCheckBatch(
            Probes: [new GeoProbeResult("ipcheck.ing", true, "146.70.255.7", 4, "AE", "UAE", null, null)],
            UsedFallback: false,
            PrimaryError: null,
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6"));

        var report = guard.Evaluate(proxyNetwork, geo, cfg);

        Assert.Equal(SafetyVerdict.SafeWithWarnings, report.Verdict);
        Assert.NotEmpty(report.Warnings);
    }

    [Fact]
    public void NoAdapterAndNoProxyWhenRequired_FailsClosed()
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var rawNet = new NetworkSnapshot([], [], new ProxyInfo(false, null, null, "None"), false, false);
        var geo = new GeoCheckBatch(
            Probes: [new GeoProbeResult("ipcheck.ing", true, "146.70.255.7", 4, "AE", "UAE", null, null)],
            UsedFallback: false,
            PrimaryError: null,
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6"));

        var report = guard.Evaluate(rawNet, geo, cfg);

        Assert.Equal(SafetyVerdict.Blocked, report.Verdict);
    }

    [Fact]
    public void FallbackConsensusSucceedsAfter429_ReturnsSafeWithoutWarningBanner()
    {
        var guard = new SafetyGuardService();
        var cfg = AppConfig.CreateDefault();
        var geo = new GeoCheckBatch(
            Probes:
            [
                new GeoProbeResult("ipcheck.ing", false, null, 0, null, null, null, "HTTP 429"),
                new GeoProbeResult("Cloudflare Trace", true, "146.70.255.10", 4, "AE", null, null, null),
                new GeoProbeResult("ipwho.is", true, "146.70.255.10", 4, "AE", "United Arab Emirates", null, null)
            ],
            UsedFallback: true,
            PrimaryError: "HTTP 429",
            Ipv6Check: new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6"));

        var report = guard.Evaluate(SafeTunNetwork(), geo, cfg);

        Assert.Equal(SafetyVerdict.Safe, report.Verdict);
        Assert.Equal("AE", report.CountryCode);
        Assert.Empty(report.Warnings);
    }
}
