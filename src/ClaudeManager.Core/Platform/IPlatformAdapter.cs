using System.Diagnostics;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Platform;

public interface IPlatformAdapter
{
    OsKind Os { get; }

    Task<NetworkSnapshot> InspectNetworkAsync(AppConfig config, CancellationToken cancellationToken);

    Task<ClaudeInstallationInfo> LocateClaudeAsync(AppConfig config, CancellationToken cancellationToken);

    Task<ClaudeRuntimeSnapshot> InspectRuntimeAsync(AppConfig config, bool sampleActivity, CancellationToken cancellationToken);

    Task<ActivityReport> InspectActiveJobsAsync(AppConfig config, CancellationToken cancellationToken);

    Task<OperationOutcome> LaunchClaudeAsync(AppConfig config, CancellationToken cancellationToken);

    Task<OperationOutcome> ShutdownClaudeAsync(AppConfig config, CancellationToken cancellationToken);

    Task<OperationOutcome> HardenStartupAsync(AppConfig config, CancellationToken cancellationToken);
}

public static class PlatformAdapterFactory
{
    public static IPlatformAdapter Create()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsPlatformAdapter();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacOsPlatformAdapter();
        }

        if (OperatingSystem.IsLinux())
        {
            return new LinuxPlatformAdapter();
        }

        throw new PlatformNotSupportedException("Unsupported operating system.");
    }
}

internal static class CommandRunner
{
    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(
        string fileName,
        string arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        try
        {
            if (!process.Start())
            {
                return (-1, string.Empty, $"Failed to start {fileName}");
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout);

            var outTask = process.StandardOutput.ReadToEndAsync(cts.Token);
            var errTask = process.StandardError.ReadToEndAsync(cts.Token);
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return (process.ExitCode, await outTask.ConfigureAwait(false), await errTask.ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best effort cleanup on timeout/cancel
            }
            return (-1, string.Empty, ex.Message);
        }
    }
}
