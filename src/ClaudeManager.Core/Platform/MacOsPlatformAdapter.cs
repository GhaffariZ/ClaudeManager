using System.Diagnostics;
using System.Runtime.Versioning;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Platform;

[SupportedOSPlatform("macos")]
public sealed class MacOsPlatformAdapter : IPlatformAdapter
{
    public OsKind Os => OsKind.MacOS;

    public async Task<NetworkSnapshot> InspectNetworkAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var raw = NetworkClassifier.EnumerateSystemAdapters();
        var nwi = await CommandRunner.RunAsync("scutil", "--nwi", TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        var activeTunnelSet = nwi.ExitCode == 0 ? PlatformParsers.ParseMacOsScutilNwiInterfaces(nwi.StdOut) : [];

        var proxyRes = await CommandRunner.RunAsync("scutil", "--proxy", TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        var proxy = proxyRes.ExitCode == 0 ? PlatformParsers.ParseMacOsScutilProxy(proxyRes.StdOut) : new ProxyInfo(false, null, null, "None");
        if (!proxy.IsEnabled)
        {
            proxy = NetworkClassifier.ReadEnvironmentProxy();
        }

        return NetworkClassifier.BuildSnapshot(
            raw,
            proxy,
            config.NetworkPolicy,
            nic =>
            {
                if (activeTunnelSet.Contains(nic.Name)) return true;
                if (nic.Name.StartsWith("utun", StringComparison.OrdinalIgnoreCase))
                {
                    // On macOS, idle system utun interfaces lack non-link-local routable tunnel IPs unless active in scutil --nwi
                    return false;
                }
                return NetworkClassifier.DefaultIsVpnAdapter(nic, $"{nic.Name} {nic.Description}".ToLowerInvariant(), config.NetworkPolicy);
            });
    }

    public Task<ClaudeInstallationInfo> LocateClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dataDir = Path.Combine(home, "Library", "Application Support", "Claude");
        var logsDir = Path.Combine(home, "Library", "Logs", "Claude");

        var systemApp = "/Applications/Claude.app";
        var userApp = Path.Combine(home, "Applications", "Claude.app");
        var appPath = Directory.Exists(systemApp) ? systemApp : Directory.Exists(userApp) ? userApp : null;

        return Task.FromResult(new ClaudeInstallationInfo(
            IsInstalled: appPath is not null,
            Os: OsKind.MacOS,
            LaunchTarget: appPath ?? config.ClaudePolicy.MacBundleId,
            DataDirectory: dataDir,
            LogsDirectory: logsDir,
            Detail: appPath ?? $"Bundle {config.ClaudePolicy.MacBundleId} not found in /Applications"));
    }

    public async Task<ClaudeRuntimeSnapshot> InspectRuntimeAsync(AppConfig config, bool sampleActivity, CancellationToken cancellationToken)
    {
        var install = await LocateClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        var procs = await CollectMacProcessesAsync(sampleActivity, cancellationToken).ConfigureAwait(false);
        var services = await InspectLaunchAgentsAsync(cancellationToken).ConfigureAwait(false);
        var anythingRunning = procs.Count > 0 || services.Any(s => s.IsRunning);
        var autoStartRisk = services.Any(s => s.IsAutoStart);
        return new ClaudeRuntimeSnapshot(install, procs, services, false, anythingRunning, autoStartRisk);
    }

    public async Task<ActivityReport> InspectActiveJobsAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var runtime = await InspectRuntimeAsync(config, sampleActivity: true, cancellationToken).ConfigureAwait(false);
        var tcpPids = await GetEstablishedTcpPidsAsync(cancellationToken).ConfigureAwait(false);
        return ActivityEvaluationHelper.Evaluate(runtime, tcpPids, config.ClaudePolicy.ActivityFreshnessSeconds, DateTimeOffset.UtcNow);
    }

    public async Task<OperationOutcome> LaunchClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var install = await LocateClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        if (!install.IsInstalled)
        {
            return new OperationOutcome(false, 3, "Claude Not Found", install.Detail ?? "Claude.app not installed.");
        }

        var res = await CommandRunner.RunAsync("open", $"-b {config.ClaudePolicy.MacBundleId}", TimeSpan.FromSeconds(5), cancellationToken)
            .ConfigureAwait(false);
        if (res.ExitCode != 0)
        {
            res = await CommandRunner.RunAsync("open", $"\"{install.LaunchTarget}\"", TimeSpan.FromSeconds(5), cancellationToken)
                .ConfigureAwait(false);
        }

        return res.ExitCode == 0
            ? new OperationOutcome(true, 0, "Claude Launched Safely", $"Launched {install.LaunchTarget}.")
            : new OperationOutcome(false, 3, "Launch Failed", res.StdErr);
    }

    public async Task<OperationOutcome> ShutdownClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        _ = await CommandRunner.RunAsync(
            "osascript",
            $"-e 'tell application id \"{config.ClaudePolicy.MacBundleId}\" to quit'",
            TimeSpan.FromSeconds(3),
            cancellationToken).ConfigureAwait(false);

        var deadline = DateTime.UtcNow.AddSeconds(config.ClaudePolicy.GracefulWaitSeconds);
        while (DateTime.UtcNow < deadline)
        {
            var cur = await CollectMacProcessesAsync(false, cancellationToken).ConfigureAwait(false);
            if (cur.Count == 0) break;
            await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        }

        var remaining = await CollectMacProcessesAsync(false, cancellationToken).ConfigureAwait(false);
        foreach (var proc in remaining.OrderByDescending(p => p.IsChildHelper))
        {
            try
            {
                using var p = Process.GetProcessById(proc.Pid);
                if (!p.HasExited) p.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best effort
            }
        }

        var agents = await InspectLaunchAgentsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var agent in agents.Where(a => a.IsRunning))
        {
            _ = await CommandRunner.RunAsync("launchctl", $"stop {agent.Name}", TimeSpan.FromSeconds(3), cancellationToken)
                .ConfigureAwait(false);
        }

        var verify = await InspectRuntimeAsync(config, false, cancellationToken).ConfigureAwait(false);
        return !verify.IsAnythingRunning
            ? new OperationOutcome(true, 0, "SAFE TO TURN OFF VPN", "Verified: 0 Claude processes and 0 active Claude LaunchAgents.")
            : new OperationOutcome(false, 3, "DO NOT TURN OFF VPN YET",
                $"Remaining: {string.Join(", ", verify.RunningProcesses.Select(p => $"{p.Name}({p.Pid})"))}");
    }

    public async Task<OperationOutcome> HardenStartupAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var agents = await InspectLaunchAgentsAsync(cancellationToken).ConfigureAwait(false);
        if (agents.Count == 0)
        {
            return new OperationOutcome(true, 0, "Already Clean", "No Claude LaunchAgents registered.");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var uidRes = await CommandRunner.RunAsync("id", "-u", TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        var uid = uidRes.StdOut.Trim();
        foreach (var agent in agents)
        {
            var plist = Path.Combine(home, "Library", "LaunchAgents", $"{agent.Name}.plist");
            if (File.Exists(plist) && !string.IsNullOrWhiteSpace(uid))
            {
                _ = await CommandRunner.RunAsync("launchctl", $"bootout gui/{uid} \"{plist}\"", TimeSpan.FromSeconds(3), cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return new OperationOutcome(true, 0, "LaunchAgents Disabled", "Stopped and unloaded Claude user LaunchAgents.");
    }

    private static async Task<IReadOnlyList<ClaudeProcessInfo>> CollectMacProcessesAsync(bool sampleActivity, CancellationToken ct)
    {
        var ps = await CommandRunner.RunAsync("ps", "-eo pid,ppid,comm,args", TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
        if (ps.ExitCode != 0) return [];

        var all = PlatformParsers.ParsePosixPs(ps.StdOut);
        var parentMap = all.ToDictionary(x => x.Pid, x => x.ParentPid);
        var matched = new Dictionary<int, PosixProcessEntry>();

        foreach (var entry in all)
        {
            var cmdName = Path.GetFileName(entry.Command);
            var isClaude =
                entry.Args.Contains("/Claude.app/", StringComparison.OrdinalIgnoreCase) ||
                entry.Args.Contains("Application Support/Claude", StringComparison.OrdinalIgnoreCase) ||
                cmdName.Equals("Claude", StringComparison.Ordinal) ||
                cmdName.StartsWith("Claude Helper", StringComparison.OrdinalIgnoreCase) ||
                cmdName.Contains("chrome-native-host", StringComparison.OrdinalIgnoreCase) ||
                cmdName.StartsWith("claude-ssh", StringComparison.OrdinalIgnoreCase) ||
                cmdName.Contains("github-mcp-server", StringComparison.OrdinalIgnoreCase);

            if (isClaude) matched[entry.Pid] = entry;
        }

        var added = true;
        while (added)
        {
            added = false;
            foreach (var entry in all)
            {
                if (!matched.ContainsKey(entry.Pid) && matched.ContainsKey(entry.ParentPid))
                {
                    matched[entry.Pid] = entry;
                    added = true;
                }
            }
        }

        Dictionary<int, (double Cpu, long Io)>? samples = null;
        if (sampleActivity && matched.Count > 0)
        {
            samples = await ActivityEvaluationHelper.SampleCpuAndIoAsync(matched.Keys.ToArray(), null, ct).ConfigureAwait(false);
        }

        return matched.Values.Select(e =>
        {
            var name = Path.GetFileName(e.Command);
            var isMain = name.Equals("Claude", StringComparison.Ordinal);
            var (cpu, io) = samples is not null && samples.TryGetValue(e.Pid, out var s) ? s : (0.0, 0L);
            return new ClaudeProcessInfo(e.Pid, parentMap.GetValueOrDefault(e.Pid, 0), name, e.Command, isMain, !isMain, cpu, io);
        }).ToArray();
    }

    private static async Task<IReadOnlyList<BackgroundServiceInfo>> InspectLaunchAgentsAsync(CancellationToken ct)
    {
        var listRes = await CommandRunner.RunAsync("launchctl", "list", TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        if (listRes.ExitCode != 0) return [];

        var labels = PlatformParsers.ParseLaunchctlClaudeLabels(listRes.StdOut);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return labels.Select(label =>
        {
            var plistExists = File.Exists(Path.Combine(home, "Library", "LaunchAgents", $"{label}.plist"));
            return new BackgroundServiceInfo(label, label, "Loaded", plistExists ? "LaunchAgent" : "Dynamic", true, plistExists);
        }).ToArray();
    }

    private static async Task<IReadOnlySet<int>> GetEstablishedTcpPidsAsync(CancellationToken ct)
    {
        var pids = new HashSet<int>();
        var res = await CommandRunner.RunAsync("lsof", "-iTCP -sTCP:ESTABLISHED -n -P -F p", TimeSpan.FromSeconds(2), ct)
            .ConfigureAwait(false);
        if (res.ExitCode != 0) return pids;

        foreach (var line in res.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith('p') && int.TryParse(line[1..], out var pid))
            {
                pids.Add(pid);
            }
        }
        return pids;
    }
}
