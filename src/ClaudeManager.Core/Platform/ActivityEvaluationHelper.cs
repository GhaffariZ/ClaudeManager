using System.Diagnostics;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Platform;

/// <summary>
/// Evaluates active downloads, Cowork/child tool activity, active TCP/CPU/IO streaming,
/// and recent session/log writes so teardown avoids interrupting in-flight work.
/// </summary>
public static class ActivityEvaluationHelper
{
    private static readonly string[] ActiveToolNames =
    [
        "claude-ssh-proxy", "claude-ssh-broker", "claude-ssh-askpass",
        "powershell", "pwsh", "cmd", "bash", "zsh", "sh", "git",
        "qemu-system", "virtiofsd"
    ];

    public static ActivityReport Evaluate(
        ClaudeRuntimeSnapshot runtime,
        IReadOnlySet<int> establishedTcpPids,
        int freshnessSeconds,
        DateTimeOffset nowUtc)
    {
        var signals = new List<BusySignal>();

        // 1. Check active downloads under downloads-under-way (ignore static last-save-folder.json metadata)
        var dataDir = runtime.Installation.DataDirectory;
        if (!string.IsNullOrWhiteSpace(dataDir) && Directory.Exists(dataDir))
        {
            var downloadsDir = Path.Combine(dataDir, "downloads-under-way");
            if (Directory.Exists(downloadsDir))
            {
                try
                {
                    var hasActiveDownloads = Directory.EnumerateFiles(downloadsDir, "*", SearchOption.AllDirectories)
                        .Where(file => !Path.GetFileName(file).Equals("last-save-folder.json", StringComparison.OrdinalIgnoreCase))
                        .Any(file => (nowUtc - new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero)).TotalMinutes <= 10);
                    if (hasActiveDownloads)
                    {
                        signals.Add(new BusySignal("Download", "High", "Active download detected in downloads-under-way."));
                    }
                }
                catch
                {
                    // Ignore transient enumeration errors
                }
            }

            // 2. Check recent session writes
            foreach (var sessionSub in new[] { "local-agent-mode-sessions", "claude-code-sessions" })
            {
                var subPath = Path.Combine(dataDir, sessionSub);
                var latest = GetMostRecentWriteUtc(subPath);
                if (latest.HasValue && (nowUtc - latest.Value).TotalSeconds <= freshnessSeconds)
                {
                    var age = Math.Max(0, (int)(nowUtc - latest.Value).TotalSeconds);
                    signals.Add(new BusySignal("Session", "Medium", $"Recent session activity in {sessionSub} ({age}s ago)."));
                }
            }
        }

        // 3. Check recent Cowork VM / MCP log writes (main.log has routine updater heartbeats while idle)
        var logsDir = runtime.Installation.LogsDirectory;
        if (!string.IsNullOrWhiteSpace(logsDir) && Directory.Exists(logsDir))
        {
            foreach (var logName in new[] { "cowork_vm_node.log", "mcp.log" })
            {
                var full = Path.Combine(logsDir, logName);
                if (!File.Exists(full)) continue;
                try
                {
                    var writeTime = new DateTimeOffset(File.GetLastWriteTimeUtc(full), TimeSpan.Zero);
                    if ((nowUtc - writeTime).TotalSeconds <= freshnessSeconds)
                    {
                        var age = Math.Max(0, (int)(nowUtc - writeTime).TotalSeconds);
                        signals.Add(new BusySignal("Log", "Medium", $"Active log write in {logName} ({age}s ago)."));
                    }
                }
                catch
                {
                    // Ignore locked file metadata issues
                }
            }
        }

        // 4. Active child tool processes or measurable CPU/IO + established network stream
        foreach (var proc in runtime.RunningProcesses)
        {
            if (proc.IsChildHelper && IsActiveToolProcessName(proc.Name))
            {
                signals.Add(new BusySignal("ChildTool", "High", $"Active helper/tool subprocess: {proc.Name} (PID {proc.Pid})."));
                continue;
            }

            var hasTcp = establishedTcpPids.Contains(proc.Pid);
            if (hasTcp && (proc.CpuPercentSample >= 1.5 || proc.IoBytesDelta >= 4096))
            {
                signals.Add(new BusySignal(
                    "Stream",
                    "High",
                    $"Active network & compute activity on {proc.Name} (PID {proc.Pid}, CPU {proc.CpuPercentSample:F1}%)."));
            }
            else if (proc.IsChildHelper && (proc.CpuPercentSample >= 2.0 || proc.IoBytesDelta >= 16384))
            {
                signals.Add(new BusySignal(
                    "Worker",
                    "High",
                    $"Active worker process {proc.Name} (PID {proc.Pid}, CPU {proc.CpuPercentSample:F1}%)."));
            }
        }

        var summary = signals.Count == 0
            ? "Idle — no active downloads, sessions, or streaming jobs detected."
            : $"{signals.Count} active signal(s): {signals[0].Description}";

        return new ActivityReport(signals.Count > 0, summary, signals, nowUtc);
    }

    public static async Task<Dictionary<int, (double CpuPercent, long IoBytes)>> SampleCpuAndIoAsync(
        IReadOnlyList<int> pids,
        Func<int, long>? readIoBytes,
        CancellationToken cancellationToken)
    {
        var results = new Dictionary<int, (double, long)>();
        if (pids.Count == 0) return results;

        var startSamples = new Dictionary<int, (TimeSpan Cpu, long Io)>();
        var sw = Stopwatch.StartNew();

        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                var io = readIoBytes?.Invoke(pid) ?? 0L;
                startSamples[pid] = (p.TotalProcessorTime, io);
            }
            catch
            {
                // Process may have exited or denied access
            }
        }

        await Task.Delay(400, cancellationToken).ConfigureAwait(false);
        sw.Stop();
        var elapsedMs = Math.Max(1.0, sw.Elapsed.TotalMilliseconds) * Environment.ProcessorCount;

        foreach (var (pid, before) in startSamples)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                var cpuDeltaMs = Math.Max(0.0, (p.TotalProcessorTime - before.Cpu).TotalMilliseconds);
                var cpuPct = (cpuDeltaMs / elapsedMs) * 100.0;
                var afterIo = readIoBytes?.Invoke(pid) ?? 0L;
                var ioDelta = Math.Max(0L, afterIo - before.Io);
                results[pid] = (cpuPct, ioDelta);
            }
            catch
            {
                results[pid] = (0, 0);
            }
        }

        return results;
    }

    private static DateTimeOffset? GetMostRecentWriteUtc(string directoryPath)
    {
        if (!Directory.Exists(directoryPath)) return null;
        DateTime? latest = null;
        try
        {
            foreach (var file in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
            {
                var wt = File.GetLastWriteTimeUtc(file);
                if (!latest.HasValue || wt > latest.Value)
                {
                    latest = wt;
                }
            }
        }
        catch
        {
            // Ignore access errors
        }

        return latest.HasValue ? new DateTimeOffset(latest.Value, TimeSpan.Zero) : null;
    }

    private static bool IsActiveToolProcessName(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        return Array.Exists(ActiveToolNames, t =>
            stem.Equals(t, StringComparison.OrdinalIgnoreCase) ||
            (t == "qemu-system" && stem.StartsWith("qemu-system", StringComparison.OrdinalIgnoreCase)));
    }
}
