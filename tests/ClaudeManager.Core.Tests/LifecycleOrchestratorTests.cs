using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using ClaudeManager.Core.Orchestration;
using ClaudeManager.Core.Platform;
using Xunit;

namespace ClaudeManager.Core.Tests;

internal sealed class FakePlatformAdapter : IPlatformAdapter
{
    public OsKind Os => OsKind.Windows;
    public NetworkSnapshot Network { get; set; } = new(
        [new VpnAdapterInfo("ExpressVPN", "ExpressVPN Tunnel", "Unknown", true, ["10.0.0.2"])],
        [],
        new ProxyInfo(false, null, null, "None"),
        true,
        false);
    public ClaudeRuntimeSnapshot Runtime { get; set; } = new(
        new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", "", "", "MSIX"),
        [],
        [],
        false,
        false,
        false);
    public ActivityReport Activity { get; set; } = new(false, "Idle", [], DateTimeOffset.UtcNow);
    public int LaunchCalls { get; private set; }
    public int ShutdownCalls { get; private set; }
    public OperationOutcome ShutdownResult { get; set; } = new(true, 0, "SAFE TO TURN OFF VPN", "Clean");

    public Task<NetworkSnapshot> InspectNetworkAsync(AppConfig config, CancellationToken ct) => Task.FromResult(Network);
    public Task<ClaudeInstallationInfo> LocateClaudeAsync(AppConfig config, CancellationToken ct) => Task.FromResult(Runtime.Installation);
    public Task<ClaudeRuntimeSnapshot> InspectRuntimeAsync(AppConfig config, bool sampleActivity, CancellationToken ct) => Task.FromResult(Runtime);
    public Task<ActivityReport> InspectActiveJobsAsync(AppConfig config, CancellationToken ct) => Task.FromResult(Activity);

    public Task<OperationOutcome> LaunchClaudeAsync(AppConfig config, CancellationToken ct)
    {
        LaunchCalls++;
        return Task.FromResult(new OperationOutcome(true, 0, "Launched", "OK"));
    }

    public Task<OperationOutcome> ShutdownClaudeAsync(AppConfig config, CancellationToken ct)
    {
        ShutdownCalls++;
        if (ShutdownResult.Success)
        {
            Runtime = Runtime with { RunningProcesses = [], BackgroundServices = [], HasNamedPipeActive = false, IsAnythingRunning = false };
        }
        return Task.FromResult(ShutdownResult);
    }

    public Task<OperationOutcome> HardenStartupAsync(AppConfig config, CancellationToken ct) =>
        Task.FromResult(new OperationOutcome(true, 0, "Hardened", "Manual"));
}

internal sealed class FakeGeoClient(Func<GeoCheckBatch> factory) : IGeoIpClient
{
    public Task<GeoCheckBatch> CheckAsync(AppConfig config, CancellationToken ct) => Task.FromResult(factory());
}

public class LifecycleOrchestratorTests : IDisposable
{
    private readonly string _cfgPath = Path.Combine(Path.GetTempPath(), $"cm-orch-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_cfgPath)) File.Delete(_cfgPath);
    }

    private static GeoCheckBatch BatchForCountry(string code) => new(
        [new GeoProbeResult("ipcheck.ing", true, "146.70.255.7", 4, code, code, null, null)],
        false,
        null,
        new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No IPv6"));

    [Fact]
    public async Task OpenSafelyAsync_RefusesLaunchWhenCountryIsIran()
    {
        var plat = new FakePlatformAdapter();
        var geo = new FakeGeoClient(() => BatchForCountry("IR"));
        var svc = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());

        var outcome = await svc.OpenSafelyAsync(_cfgPath);

        Assert.False(outcome.Success);
        Assert.Equal(1, outcome.ExitCode);
        Assert.Equal(0, plat.LaunchCalls);
    }

    [Fact]
    public async Task OpenSafelyAsync_LaunchesWhenVpnAndCountryAreSafe()
    {
        var plat = new FakePlatformAdapter();
        var geo = new FakeGeoClient(() => BatchForCountry("DE"));
        var svc = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());

        var outcome = await svc.OpenSafelyAsync(_cfgPath);

        Assert.True(outcome.Success);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(1, plat.LaunchCalls);
    }

    [Fact]
    public async Task CloseSafelyAsync_DoesNotShutdownWhenBusyAndNoForce()
    {
        var plat = new FakePlatformAdapter
        {
            Runtime = new ClaudeRuntimeSnapshot(
                new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", "", "", "MSIX"),
                [new ClaudeProcessInfo(100, 1, "claude", null, true, false, 15.0, 8192)],
                [],
                false,
                true,
                false),
            Activity = new ActivityReport(true, "Busy stream", [new BusySignal("Stream", "High", "Active stream")], DateTimeOffset.UtcNow)
        };
        var geo = new FakeGeoClient(() => BatchForCountry("DE"));
        var svc = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());

        var outcome = await svc.CloseSafelyAsync(force: false, onBusy: null, configPath: _cfgPath);

        Assert.False(outcome.Success);
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(0, plat.ShutdownCalls);
        Assert.NotNull(outcome.BusyReport);
    }

    [Fact]
    public async Task CloseSafelyAsync_ShutdownProceedsWhenForceCloseChosenInBusyCallback()
    {
        var plat = new FakePlatformAdapter
        {
            Runtime = new ClaudeRuntimeSnapshot(
                new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", "", "", "MSIX"),
                [new ClaudeProcessInfo(100, 1, "claude", null, true, false, 15.0, 8192)],
                [],
                false,
                true,
                false),
            Activity = new ActivityReport(true, "Busy", [new BusySignal("Download", "High", "Downloading")], DateTimeOffset.UtcNow)
        };
        var geo = new FakeGeoClient(() => BatchForCountry("DE"));
        var svc = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());

        var outcome = await svc.CloseSafelyAsync(
            force: false,
            onBusy: _ => Task.FromResult(BusyAction.ForceClose),
            configPath: _cfgPath);

        Assert.True(outcome.Success);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(1, plat.ShutdownCalls);
    }

    [Fact]
    public async Task CloseSafelyAsync_ReportsIncompleteIfPlatformTeardownFails()
    {
        var plat = new FakePlatformAdapter
        {
            Runtime = new ClaudeRuntimeSnapshot(
                new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", "", "", "MSIX"),
                [],
                [new BackgroundServiceInfo("CoworkVMService", "Claude", "Running", "Automatic", true, true)],
                true,
                true,
                true),
            ShutdownResult = new OperationOutcome(false, 3, "DO NOT TURN OFF VPN YET", "CoworkVMService still running")
        };
        var geo = new FakeGeoClient(() => BatchForCountry("DE"));
        var svc = new ClaudeManagerService(new ConfigStore(), plat, geo, new SafetyGuardService());

        var outcome = await svc.CloseSafelyAsync(force: true, configPath: _cfgPath);

        Assert.False(outcome.Success);
        Assert.Equal(3, outcome.ExitCode);
        Assert.Contains("DO NOT TURN OFF VPN", outcome.Title);
    }
}
