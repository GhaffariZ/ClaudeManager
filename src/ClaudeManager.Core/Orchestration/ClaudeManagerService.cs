using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using ClaudeManager.Core.Platform;

namespace ClaudeManager.Core.Orchestration;

/// <summary>
/// Unified cross-platform lifecycle coordinator consumed by both GUI and CLI commands.
/// </summary>
public sealed class ClaudeManagerService(
    ConfigStore configStore,
    IPlatformAdapter platform,
    IGeoIpClient geoClient,
    SafetyGuardService safetyGuard)
{
    public static ClaudeManagerService CreateDefault() => new(
        new ConfigStore(),
        PlatformAdapterFactory.Create(),
        new PrimaryFirstGeoIpClient(new SystemHttpEndpointClient()),
        new SafetyGuardService());

    public ConfigStore ConfigStore => configStore;
    public IPlatformAdapter Platform => platform;

    public async Task<ManagerStatusSnapshot> GetStatusAsync(
        string? configPath = null,
        bool sampleJobs = false,
        CancellationToken cancellationToken = default) =>
        await GetStatusInternalAsync(configPath, sampleJobs, bypassGeoCache: false, cancellationToken).ConfigureAwait(false);

    private async Task<ManagerStatusSnapshot> GetStatusInternalAsync(
        string? configPath,
        bool sampleJobs,
        bool bypassGeoCache,
        CancellationToken cancellationToken)
    {
        var config = await configStore.LoadAsync(configPath, cancellationToken).ConfigureAwait(false);

        var network = await platform.InspectNetworkAsync(config, cancellationToken).ConfigureAwait(false);
        var fingerprint = BuildNetworkFingerprint(network);

        var geoTask = geoClient.CheckAsync(config, fingerprint, bypassGeoCache, cancellationToken);
        var runtimeTask = platform.InspectRuntimeAsync(config, sampleActivity: false, cancellationToken);

        await Task.WhenAll(geoTask, runtimeTask).ConfigureAwait(false);

        var safety = safetyGuard.Evaluate(network, geoTask.Result, config);
        var runtime = runtimeTask.Result;
        ActivityReport? activity = null;

        if (sampleJobs && runtime.RunningProcesses.Count > 0)
        {
            activity = await platform.InspectActiveJobsAsync(config, cancellationToken).ConfigureAwait(false);
        }

        return BuildStatusSnapshot(platform.Os, safety, runtime, activity);
    }

    public async Task<OperationOutcome> OpenSafelyAsync(
        string? configPath = null,
        CancellationToken cancellationToken = default)
    {
        var status = await GetStatusInternalAsync(configPath, sampleJobs: false, bypassGeoCache: true, cancellationToken)
            .ConfigureAwait(false);
        if (status.Safety.Verdict == SafetyVerdict.Blocked)
        {
            return new OperationOutcome(
                Success: false,
                ExitCode: 1,
                Title: "Launch Blocked — Unsafe Network",
                Message: status.Safety.Summary,
                Status: status);
        }

        if (status.Runtime.RunningProcesses.Any(p => p.IsMainUi))
        {
            return new OperationOutcome(
                Success: true,
                ExitCode: 0,
                Title: "Claude Already Running Safely",
                Message: $"Claude Desktop is already active under protected VPN ({status.Safety.CountryCode} / {status.Safety.PublicIpv4}).",
                Status: status);
        }

        var launchOutcome = await platform.LaunchClaudeAsync(
            await configStore.LoadAsync(configPath, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        var updated = await GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);
        return launchOutcome with { Status = updated };
    }

    public async Task<OperationOutcome> CloseSafelyAsync(
        bool force = false,
        Func<ActivityReport, Task<BusyAction>>? onBusy = null,
        string? configPath = null,
        CancellationToken cancellationToken = default)
    {
        var config = await configStore.LoadAsync(configPath, cancellationToken).ConfigureAwait(false);

        while (true)
        {
            var runtime = await platform.InspectRuntimeAsync(config, sampleActivity: false, cancellationToken)
                .ConfigureAwait(false);
            if (!runtime.IsAnythingRunning)
            {
                var cleanStatus = await GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);
                return new OperationOutcome(
                    Success: true,
                    ExitCode: 0,
                    Title: "SAFE TO TURN OFF VPN",
                    Message: "All Claude processes and background services are completely stopped.",
                    Status: cleanStatus);
            }

            if (!force && runtime.RunningProcesses.Count > 0)
            {
                var activity = await platform.InspectActiveJobsAsync(config, cancellationToken).ConfigureAwait(false);
                if (activity.IsBusy)
                {
                    if (onBusy is null)
                    {
                        var busyStatus = await GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);
                        return new OperationOutcome(
                            Success: false,
                            ExitCode: 2,
                            Title: "Claude Has Active Jobs",
                            Message: activity.Summary,
                            Status: busyStatus with { Activity = activity },
                            BusyReport: activity);
                    }

                    var decision = await onBusy(activity).ConfigureAwait(false);
                    if (decision == BusyAction.Cancel)
                    {
                        var cancelStatus = await GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);
                        return new OperationOutcome(
                            Success: false,
                            ExitCode: 2,
                            Title: "Safe Close Cancelled",
                            Message: "Kept Claude running so active work is not interrupted.",
                            Status: cancelStatus with { Activity = activity },
                            BusyReport: activity);
                    }

                    if (decision == BusyAction.WaitAndRecheck)
                    {
                        await Task.Delay(2000, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                }
            }

            break;
        }

        var shutdownOutcome = await platform.ShutdownClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        var finalStatus = await GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);
        return shutdownOutcome with { Status = finalStatus };
    }

    public async Task<OperationOutcome> HardenStartupAsync(
        string? configPath = null,
        CancellationToken cancellationToken = default)
    {
        var config = await configStore.LoadAsync(configPath, cancellationToken).ConfigureAwait(false);
        var outcome = await platform.HardenStartupAsync(config, cancellationToken).ConfigureAwait(false);
        var updated = await GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);
        return outcome with { Status = updated };
    }

    private static ManagerStatusSnapshot BuildStatusSnapshot(
        OsKind os,
        SafetyCheckReport safety,
        ClaudeRuntimeSnapshot runtime,
        ActivityReport? activity)
    {
        OverallSafetyState state;
        string headline;
        string guidance;

        if (runtime.IsAnythingRunning)
        {
            if (safety.Verdict == SafetyVerdict.Blocked)
            {
                state = OverallSafetyState.UnsafeExposeRisk;
                headline = "DANGER — CLAUDE RUNNING WITHOUT SAFE VPN";
                guidance = $"{safety.Summary}. Close Claude immediately or restore VPN.";
            }
            else
            {
                state = OverallSafetyState.RunningProtected;
                headline = "CLAUDE RUNNING — VPN PROTECTED";
                guidance = $"Protected via {safety.CountryCode} ({safety.PublicIpv4}). Turn off VPN only after Safe Close.";
            }
        }
        else if (safety.Verdict == SafetyVerdict.Blocked)
        {
            state = OverallSafetyState.SafeForVpnOff;
            headline = "SAFE FOR VPN OFF — ALL CLAUDE STOPPED";
            guidance = $"0 Claude processes and 0 background services running. Connect VPN before opening Claude ({safety.Summary}).";
        }
        else
        {
            state = OverallSafetyState.SafeToOpen;
            headline = "VPN SAFE — READY TO OPEN CLAUDE";
            guidance = $"Verified {safety.CountryCode} ({safety.PublicIpv4}). Everything Claude-related is currently stopped.";
        }

        return new ManagerStatusSnapshot(
            Os: os,
            OverallState: state,
            Headline: headline,
            Guidance: guidance,
            Safety: safety,
            Runtime: runtime,
            Activity: activity,
            CapturedAtUtc: DateTimeOffset.UtcNow);
    }

    private static string BuildNetworkFingerprint(NetworkSnapshot network)
    {
        var vpns = string.Join("|", network.ActiveVpnAdapters
            .OrderBy(a => a.Name, StringComparer.Ordinal)
            .Select(a => $"{a.Name}:{string.Join(",", a.UnicastIps.OrderBy(i => i, StringComparer.Ordinal))}"));
        var proxy = network.SystemProxy.IsEnabled
            ? $"{network.SystemProxy.ProxyServer ?? ""}:{network.SystemProxy.AutoConfigUrl ?? ""}"
            : "none";
        return $"{vpns}#{proxy}";
    }
}
