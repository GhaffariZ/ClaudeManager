using System.Diagnostics;
using System.Runtime.Versioning;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Platform;

[SupportedOSPlatform("linux")]
public sealed class LinuxPlatformAdapter : IPlatformAdapter
{
    private static readonly string[] DirectProcessNames =
    [
        "claude-desktop", "claude", "chrome-native-host",
        "claude-ssh-broker", "claude-ssh-proxy", "claude-ssh-askpass",
        "github-mcp-server"
    ];

    public OsKind Os => OsKind.Linux;

    public async Task<NetworkSnapshot> InspectNetworkAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var raw = NetworkClassifier.EnumerateSystemAdapters();
        var proxy = NetworkClassifier.ReadEnvironmentProxy();
        if (!proxy.IsEnabled)
        {
            proxy = await ReadGnomeProxyAsync(cancellationToken).ConfigureAwait(false);
        }
        return NetworkClassifier.BuildSnapshot(raw, proxy, config.NetworkPolicy);
    }

    public Task<ClaudeInstallationInfo> LocateClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dataDir = Path.Combine(appData, "Claude");
        var logsDir = Path.Combine(dataDir, "logs");

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(config.ClaudePolicy.LinuxExecutableOverride))
        {
            candidates.Add(config.ClaudePolicy.LinuxExecutableOverride);
        }
        candidates.Add("/usr/bin/claude-desktop");
        candidates.Add("/usr/local/bin/claude-desktop");
        candidates.Add("/usr/lib/claude-desktop/claude-desktop");

        var found = candidates.FirstOrDefault(File.Exists) ?? FindOnPath("claude-desktop");
        return Task.FromResult(new ClaudeInstallationInfo(
            IsInstalled: found is not null,
            Os: OsKind.Linux,
            LaunchTarget: found ?? "claude-desktop",
            DataDirectory: dataDir,
            LogsDirectory: logsDir,
            Detail: found ?? "claude-desktop binary not found; configure LinuxExecutableOverride if using an AppImage"));
    }

    public async Task<ClaudeRuntimeSnapshot> InspectRuntimeAsync(AppConfig config, bool sampleActivity, CancellationToken cancellationToken)
    {
        var install = await LocateClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        var procs = await CollectLinuxProcessesAsync(sampleActivity, cancellationToken).ConfigureAwait(false);
        var units = await InspectSystemdUserUnitsAsync(cancellationToken).ConfigureAwait(false);
        var anythingRunning = procs.Count > 0 || units.Any(u => u.IsRunning);
        var autoStartRisk = units.Any(u => u.IsAutoStart);
        return new ClaudeRuntimeSnapshot(install, procs, units, false, anythingRunning, autoStartRisk);
    }

    public async Task<ActivityReport> InspectActiveJobsAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var runtime = await InspectRuntimeAsync(config, sampleActivity: true, cancellationToken).ConfigureAwait(false);
        var pidSet = runtime.RunningProcesses.Select(p => p.Pid).ToHashSet();
        var tcpPids = GetEstablishedTcpPidsFromProc(pidSet);
        return ActivityEvaluationHelper.Evaluate(runtime, tcpPids, config.ClaudePolicy.ActivityFreshnessSeconds, DateTimeOffset.UtcNow);
    }

    public async Task<OperationOutcome> LaunchClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var install = await LocateClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        if (!install.IsInstalled)
        {
            return new OperationOutcome(false, 3, "Claude Not Found", install.Detail ?? "Claude Desktop not found.");
        }

        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = install.LaunchTarget,
                UseShellExecute = false
            });
            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            return new OperationOutcome(true, 0, "Claude Launched Safely", $"Started {install.LaunchTarget}.");
        }
        catch (Exception ex)
        {
            return new OperationOutcome(false, 3, "Launch Failed", ex.Message);
        }
    }

    public async Task<OperationOutcome> ShutdownClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var initial = await CollectLinuxProcessesAsync(false, cancellationToken).ConfigureAwait(false);
        foreach (var pid in initial.Where(p => p.IsMainUi).Select(p => p.Pid))
        {
            _ = await CommandRunner.RunAsync("kill", $"-TERM {pid}", TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        }

        var deadline = DateTime.UtcNow.AddSeconds(config.ClaudePolicy.GracefulWaitSeconds);
        while (DateTime.UtcNow < deadline)
        {
            var cur = await CollectLinuxProcessesAsync(false, cancellationToken).ConfigureAwait(false);
            if (cur.Count == 0) break;
            await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        }

        var remaining = await CollectLinuxProcessesAsync(false, cancellationToken).ConfigureAwait(false);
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

        var units = await InspectSystemdUserUnitsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var unit in units.Where(u => u.IsRunning))
        {
            _ = await CommandRunner.RunAsync("systemctl", $"--user stop {unit.Name}", TimeSpan.FromSeconds(3), cancellationToken)
                .ConfigureAwait(false);
        }

        var verify = await InspectRuntimeAsync(config, false, cancellationToken).ConfigureAwait(false);
        return !verify.IsAnythingRunning
            ? new OperationOutcome(true, 0, "SAFE TO TURN OFF VPN", "Verified: 0 Claude/QEMU child processes and 0 systemd user units running.")
            : new OperationOutcome(false, 3, "DO NOT TURN OFF VPN YET",
                $"Remaining: {string.Join(", ", verify.RunningProcesses.Select(p => $"{p.Name}({p.Pid})"))}");
    }

    public async Task<OperationOutcome> HardenStartupAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var units = await InspectSystemdUserUnitsAsync(cancellationToken).ConfigureAwait(false);
        if (units.Count == 0)
        {
            return new OperationOutcome(true, 0, "Already Clean", "No Claude systemd --user units found.");
        }

        foreach (var unit in units)
        {
            _ = await CommandRunner.RunAsync("systemctl", $"--user disable --now {unit.Name}", TimeSpan.FromSeconds(3), cancellationToken)
                .ConfigureAwait(false);
        }

        return new OperationOutcome(true, 0, "Units Disabled", "Disabled Claude systemd --user units.");
    }

    private static async Task<IReadOnlyList<ClaudeProcessInfo>> CollectLinuxProcessesAsync(bool sampleActivity, CancellationToken ct)
    {
        var all = ReadProcEntries();
        var parentMap = all.ToDictionary(x => x.Pid, x => x.ParentPid);
        var matched = new Dictionary<int, (string Name, string? Exe, bool IsMain, bool IsChild)>();

        foreach (var e in all)
        {
            var isName = Array.Exists(DirectProcessNames, n => n.Equals(e.Name, StringComparison.OrdinalIgnoreCase));
            var isPath = e.Exe is not null &&
                (e.Exe.Contains("claude-desktop", StringComparison.OrdinalIgnoreCase) ||
                 e.Exe.Contains(".config/Claude", StringComparison.OrdinalIgnoreCase));

            if (isName || isPath)
            {
                var isMain = e.Name.Equals("claude-desktop", StringComparison.OrdinalIgnoreCase) ||
                             e.Name.Equals("claude", StringComparison.OrdinalIgnoreCase);
                matched[e.Pid] = (e.Name, e.Exe, isMain, !isMain);
            }
        }

        var added = true;
        while (added)
        {
            added = false;
            foreach (var e in all)
            {
                if (!matched.ContainsKey(e.Pid) && matched.ContainsKey(e.ParentPid))
                {
                    matched[e.Pid] = (e.Name, e.Exe, false, true);
                    added = true;
                }
            }
        }

        Dictionary<int, (double Cpu, long Io)>? samples = null;
        if (sampleActivity && matched.Count > 0)
        {
            samples = await ActivityEvaluationHelper.SampleCpuAndIoAsync(matched.Keys.ToArray(), ReadProcIoBytes, ct)
                .ConfigureAwait(false);
        }

        return matched.Select(kv =>
        {
            var (cpu, io) = samples is not null && samples.TryGetValue(kv.Key, out var s) ? s : (0.0, 0L);
            return new ClaudeProcessInfo(kv.Key, parentMap.GetValueOrDefault(kv.Key, 0), kv.Value.Name, kv.Value.Exe, kv.Value.IsMain, kv.Value.IsChild, cpu, io);
        }).ToArray();
    }

    private static List<(int Pid, int ParentPid, string Name, string? Exe)> ReadProcEntries()
    {
        var list = new List<(int, int, string, string?)>();
        if (!Directory.Exists("/proc")) return list;

        foreach (var dir in Directory.EnumerateDirectories("/proc"))
        {
            var folder = Path.GetFileName(dir);
            if (!int.TryParse(folder, out var pid)) continue;

            try
            {
                var stat = File.ReadAllText(Path.Combine(dir, "stat"));
                var openParen = stat.IndexOf('(');
                var closeParen = stat.LastIndexOf(')');
                if (openParen < 0 || closeParen <= openParen) continue;

                var comm = stat[(openParen + 1)..closeParen];
                var rest = stat[(closeParen + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var ppid = rest.Length >= 2 && int.TryParse(rest[1], out var p) ? p : 0;

                string? exe = null;
                try { exe = File.ResolveLinkTarget(Path.Combine(dir, "exe"), returnFinalTarget: true)?.FullName; } catch { }
                list.Add((pid, ppid, comm, exe));
            }
            catch
            {
                // Process exited while scanning
            }
        }
        return list;
    }

    private static long ReadProcIoBytes(int pid)
    {
        try
        {
            var ioPath = $"/proc/{pid}/io";
            if (!File.Exists(ioPath)) return 0L;
            long total = 0;
            foreach (var line in File.ReadLines(ioPath))
            {
                if (line.StartsWith("read_bytes:", StringComparison.Ordinal) ||
                    line.StartsWith("write_bytes:", StringComparison.Ordinal))
                {
                    var valStr = line[(line.IndexOf(':') + 1)..].Trim();
                    if (long.TryParse(valStr, out var v)) total += v;
                }
            }
            return total;
        }
        catch
        {
            return 0L;
        }
    }

    private static HashSet<int> GetEstablishedTcpPidsFromProc(HashSet<int> targetPids)
    {
        var pids = new HashSet<int>();
        if (targetPids.Count == 0) return pids;

        var establishedInodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tcpFile in new[] { "/proc/net/tcp", "/proc/net/tcp6" })
        {
            if (!File.Exists(tcpFile)) continue;
            try
            {
                foreach (var inode in PlatformParsers.ParseLinuxEstablishedTcpInodes(File.ReadAllText(tcpFile)))
                {
                    establishedInodes.Add(inode);
                }
            }
            catch
            {
                // Ignore read issues
            }
        }

        if (establishedInodes.Count == 0) return pids;

        foreach (var pid in targetPids)
        {
            var fdDir = $"/proc/{pid}/fd";
            if (!Directory.Exists(fdDir)) continue;
            try
            {
                foreach (var fd in Directory.EnumerateFiles(fdDir))
                {
                    var target = File.ResolveLinkTarget(fd, false)?.Name ?? string.Empty;
                    if (target.StartsWith("socket:[", StringComparison.Ordinal) && target.EndsWith(']'))
                    {
                        var inode = target[8..^1];
                        if (establishedInodes.Contains(inode))
                        {
                            pids.Add(pid);
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Permission denied or exited
            }
        }

        return pids;
    }

    private static async Task<IReadOnlyList<BackgroundServiceInfo>> InspectSystemdUserUnitsAsync(CancellationToken ct)
    {
        var res = await CommandRunner.RunAsync("systemctl", "--user list-units --type=service --all --no-legend", TimeSpan.FromSeconds(2), ct)
            .ConfigureAwait(false);
        if (res.ExitCode != 0) return [];

        return PlatformParsers.ParseSystemdUserClaudeUnits(res.StdOut)
            .Select(u => new BackgroundServiceInfo(u, u, "Active", "systemd-user", true, true))
            .ToArray();
    }

    private static async Task<ProxyInfo> ReadGnomeProxyAsync(CancellationToken ct)
    {
        var modeRes = await CommandRunner.RunAsync("gsettings", "get org.gnome.system.proxy mode", TimeSpan.FromSeconds(1), ct)
            .ConfigureAwait(false);
        if (modeRes.ExitCode != 0 || !modeRes.StdOut.Contains("manual", StringComparison.OrdinalIgnoreCase))
        {
            return new ProxyInfo(false, null, null, "None");
        }

        var host = (await CommandRunner.RunAsync("gsettings", "get org.gnome.system.proxy.https host", TimeSpan.FromSeconds(1), ct).ConfigureAwait(false)).StdOut.Trim().Trim('\'');
        var port = (await CommandRunner.RunAsync("gsettings", "get org.gnome.system.proxy.https port", TimeSpan.FromSeconds(1), ct).ConfigureAwait(false)).StdOut.Trim();
        return !string.IsNullOrWhiteSpace(host)
            ? new ProxyInfo(true, $"{host}:{port}", null, "GNOME Proxy")
            : new ProxyInfo(false, null, null, "None");
    }

    private static string? FindOnPath(string exeName)
    {
        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVar)) return null;
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var full = Path.Combine(dir, exeName);
            if (File.Exists(full)) return full;
        }
        return null;
    }
}
