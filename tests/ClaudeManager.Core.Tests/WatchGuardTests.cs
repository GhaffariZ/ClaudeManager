using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using ClaudeManager.Core.Orchestration;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class WatchGuardTests : IDisposable
{
    private readonly string _cfgPath = Path.Combine(Path.GetTempPath(), $"cm-watch-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_cfgPath)) File.Delete(_cfgPath);
    }

    [Fact]
    public async Task EvaluateTick_ConfirmedBannedCountry_TriggersImmediateEmergencyShutdown()
    {
        var plat = new FakePlatformAdapter
        {
            Runtime = new ClaudeRuntimeSnapshot(
                new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", "", "", "MSIX"),
                [new ClaudeProcessInfo(100, 1, "claude", null, true, false, 0, 0)],
                [],
                false,
                true,
                false)
        };
        var geo = new FakeGeoClient(() => new GeoCheckBatch(
            [new GeoProbeResult("ipcheck.ing", true, "5.1.2.3", 4, "IR", "Iran", null, null)],
            false,
            null,
            new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6")));
        var mgr = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());
        var watch = new WatchGuardService(mgr);

        var tick = await watch.EvaluateOnceAsync(_cfgPath, CancellationToken.None);

        Assert.True(tick.EmergencyTriggered);
        Assert.Equal(1, plat.ShutdownCalls);
    }

    [Fact]
    public async Task EvaluateTick_TransientTimeoutWaitsForFailureThresholdBeforeShutdown()
    {
        var plat = new FakePlatformAdapter
        {
            Runtime = new ClaudeRuntimeSnapshot(
                new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", "", "", "MSIX"),
                [new ClaudeProcessInfo(100, 1, "claude", null, true, false, 0, 0)],
                [],
                false,
                true,
                false)
        };
        var geo = new FakeGeoClient(() => new GeoCheckBatch(
            [
                new GeoProbeResult("ipcheck.ing", false, null, 0, null, null, null, "Timed out"),
                new GeoProbeResult("Cloudflare Trace", false, null, 0, null, null, null, "Timed out")
            ],
            true,
            "Timed out",
            new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6")));
        var mgr = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());
        var watch = new WatchGuardService(mgr);

        var tick1 = await watch.EvaluateOnceAsync(_cfgPath, CancellationToken.None);
        Assert.False(tick1.EmergencyTriggered);
        Assert.Equal(0, plat.ShutdownCalls);

        var tick2 = await watch.EvaluateOnceAsync(_cfgPath, CancellationToken.None);
        Assert.True(tick2.EmergencyTriggered);
        Assert.Equal(1, plat.ShutdownCalls);
    }
}
