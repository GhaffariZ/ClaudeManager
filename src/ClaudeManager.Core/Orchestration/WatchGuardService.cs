using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Orchestration;

public sealed record WatchTickEvent(
    ManagerStatusSnapshot Status,
    bool EmergencyTriggered,
    OperationOutcome? EmergencyOutcome,
    string Note);

/// <summary>
/// Monitors VPN & Geo-IP safety periodically and automatically triggers full Claude teardown
/// if VPN drops or switches to a restricted country while Claude is running.
/// </summary>
public sealed class WatchGuardService(ClaudeManagerService manager)
{
    private int _consecutiveFailures;

    public async Task<WatchTickEvent> EvaluateOnceAsync(string? configPath = null, CancellationToken cancellationToken = default)
    {
        var config = await manager.ConfigStore.LoadAsync(configPath, cancellationToken).ConfigureAwait(false);
        var status = await manager.GetStatusAsync(configPath, sampleJobs: false, cancellationToken).ConfigureAwait(false);

        if (!status.Runtime.IsAnythingRunning)
        {
            _consecutiveFailures = 0;
            return new WatchTickEvent(status, false, null, "Claude stopped — safe.");
        }

        if (status.Safety.Verdict != SafetyVerdict.Blocked)
        {
            _consecutiveFailures = 0;
            return new WatchTickEvent(status, false, null, $"Protected ({status.Safety.CountryCode} / {status.Safety.PublicIpv4}).");
        }

        var confirmedRisk =
            status.Safety.CountryCode is not null ||
            status.Safety.Ipv6Check.Status == Ipv6LeakStatus.BlockedLeak ||
            (config.NetworkPolicy.RequireAdapterOrProxy && !status.Safety.Network.HasActiveVpnOrProxy);

        _consecutiveFailures++;
        var shouldTrigger = confirmedRisk || _consecutiveFailures >= config.ClaudePolicy.WatchFailureThreshold;

        if (!shouldTrigger)
        {
            return new WatchTickEvent(
                status,
                false,
                null,
                $"Transient check failure ({_consecutiveFailures}/{config.ClaudePolicy.WatchFailureThreshold}): {status.Safety.Summary}");
        }

        if (!config.ClaudePolicy.WatchForceCloseOnDrop)
        {
            return new WatchTickEvent(
                status,
                true,
                null,
                $"ALERT: {status.Safety.Summary} (WatchForceCloseOnDrop=false, close Claude manually!).");
        }

        var outcome = await manager.CloseSafelyAsync(force: true, onBusy: null, configPath, cancellationToken)
            .ConfigureAwait(false);
        _consecutiveFailures = 0;
        var updatedStatus = outcome.Status ?? status;
        return new WatchTickEvent(
            updatedStatus,
            true,
            outcome,
            $"Emergency teardown executed ({outcome.Title}): {status.Safety.Summary}");
    }

    public async Task RunLoopAsync(
        Func<WatchTickEvent, Task>? onTick,
        string? configPath = null,
        CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var tick = await EvaluateOnceAsync(configPath, cancellationToken).ConfigureAwait(false);
            if (onTick is not null)
            {
                await onTick(tick).ConfigureAwait(false);
            }

            var cfg = await manager.ConfigStore.LoadAsync(configPath, cancellationToken).ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromSeconds(cfg.ClaudePolicy.WatchIntervalSeconds), cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
