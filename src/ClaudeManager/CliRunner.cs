using System.Text.Json;
using System.Text.Json.Serialization;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Orchestration;

namespace ClaudeManager;

/// <summary>
/// Executes terminal subcommands using the same <see cref="ClaudeManagerService"/> core as the GUI.
/// </summary>
internal static class CliRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<int> RunAsync(string[] args)
    {
        ConsoleHost.EnsureAttached();

        var cmd = args[0].Trim().ToLowerInvariant();
        var flags = args.Skip(1).ToArray();
        var json = flags.Contains("--json", StringComparer.OrdinalIgnoreCase);
        var force = flags.Contains("--force", StringComparer.OrdinalIgnoreCase);
        var configPath = ReadOption(flags, "--config");

        if (cmd is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        var manager = ClaudeManagerService.CreateDefault();

        switch (cmd)
        {
            case "status":
            {
                var snap = await manager.GetStatusAsync(configPath, sampleJobs: true).ConfigureAwait(false);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(snap, JsonOptions));
                }
                else
                {
                    PrintStatus(snap);
                }
                return snap.OverallState == OverallSafetyState.UnsafeExposeRisk ? 1 : 0;
            }

            case "open":
            {
                var outcome = await manager.OpenSafelyAsync(configPath).ConfigureAwait(false);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(outcome, JsonOptions));
                }
                else
                {
                    PrintOutcome(outcome);
                }
                return outcome.ExitCode;
            }

            case "close":
            {
                Func<ActivityReport, Task<BusyAction>>? busyPrompt = null;
                if (!force && !json && !Console.IsInputRedirected)
                {
                    busyPrompt = PromptBusyDecisionAsync;
                }

                var outcome = await manager.CloseSafelyAsync(force, busyPrompt, configPath).ConfigureAwait(false);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(outcome, JsonOptions));
                }
                else
                {
                    PrintOutcome(outcome);
                }
                return outcome.ExitCode;
            }

            case "watch":
            {
                using var cts = new CancellationTokenSource();
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    cts.Cancel();
                };

                Console.WriteLine("ClaudeManager Watch Guard active (press Ctrl+C to stop)...");
                var guard = new WatchGuardService(manager);
                try
                {
                    await guard.RunLoopAsync(tick =>
                    {
                        var ts = DateTime.Now.ToString("HH:mm:ss");
                        var prefix = tick.EmergencyTriggered ? "[EMERGENCY]" : $"[{tick.Status.OverallState}]";
                        Console.WriteLine($"{ts} {prefix} {tick.Note}");
                        return Task.CompletedTask;
                    }, configPath, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("Watch Guard stopped.");
                }
                return 0;
            }

            case "harden-service":
            {
                var outcome = await manager.HardenStartupAsync(configPath).ConfigureAwait(false);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(outcome, JsonOptions));
                }
                else
                {
                    PrintOutcome(outcome);
                }
                return outcome.ExitCode;
            }

            case "config":
            {
                var sub = flags.FirstOrDefault(f => !f.StartsWith('-'))?.ToLowerInvariant() ?? "show";
                var resolved = ConfigStore.ResolvePath(configPath);
                if (sub == "path")
                {
                    Console.WriteLine(resolved);
                    return 0;
                }

                var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
                if (sub == "init")
                {
                    await manager.ConfigStore.SaveAsync(cfg, configPath).ConfigureAwait(false);
                    Console.WriteLine($"Initialized config at: {resolved}");
                    return 0;
                }

                Console.WriteLine($"# Config path: {resolved}");
                Console.WriteLine(JsonSerializer.Serialize(cfg, JsonOptions));
                return 0;
            }

            default:
                Console.Error.WriteLine($"Unknown command '{args[0]}'. Run 'ClaudeManager --help' for usage.");
                return 3;
        }
    }

    private static Task<BusyAction> PromptBusyDecisionAsync(ActivityReport report)
    {
        Console.WriteLine();
        Console.WriteLine("WARN: Claude currently appears to have active work running:");
        foreach (var signal in report.Signals)
        {
            Console.WriteLine($"  - [{signal.Category}] {signal.Description}");
        }
        Console.Write("Choose action: [W]ait & recheck, [F]orce close anyway, [C]ancel (default W): ");
        var line = Console.ReadLine()?.Trim().ToLowerInvariant();
        var action = line switch
        {
            "f" or "force" => BusyAction.ForceClose,
            "c" or "cancel" => BusyAction.Cancel,
            _ => BusyAction.WaitAndRecheck
        };
        return Task.FromResult(action);
    }

    private static void PrintStatus(ManagerStatusSnapshot snap)
    {
        Console.WriteLine();
        Console.WriteLine($"=== ClaudeManager ({snap.Os}) ===");
        Console.WriteLine($"STATE    : {snap.Headline}");
        Console.WriteLine($"GUIDANCE : {snap.Guidance}");
        Console.WriteLine();
        Console.WriteLine($"Network  : {(snap.Safety.Network.ActiveVpnAdapters.Count > 0 ? string.Join(", ", snap.Safety.Network.ActiveVpnAdapters.Select(a => a.Name)) : "No TUN adapter")}" +
                          (snap.Safety.Network.SystemProxy.IsEnabled ? $" | Proxy: {snap.Safety.Network.SystemProxy.Source} ({snap.Safety.Network.SystemProxy.ProxyServer ?? snap.Safety.Network.SystemProxy.AutoConfigUrl})" : ""));
        Console.WriteLine($"PublicIP : {snap.Safety.PublicIpv4 ?? "Unknown"} | Country: {snap.Safety.CountryCode ?? "?"} ({snap.Safety.CountryName ?? "-"}) | Provider: {snap.Safety.PrimaryProvider ?? "Failed"}");
        Console.WriteLine($"IPv6     : {snap.Safety.Ipv6Check.Status} ({snap.Safety.Ipv6Check.Detail})");
        Console.WriteLine($"Claude   : {(snap.Runtime.Installation.IsInstalled ? snap.Runtime.Installation.Detail : "Not installed")} | Processes: {snap.Runtime.RunningProcesses.Count}");

        foreach (var svc in snap.Runtime.BackgroundServices)
        {
            Console.WriteLine($"Service  : {svc.Name} = {svc.Status} (Startup: {svc.StartupMode})");
        }

        if (snap.Runtime.HasNamedPipeActive)
        {
            Console.WriteLine(@"Pipe     : \\.\pipe\cowork-vm-service (OPEN)");
        }

        if (snap.Activity is not null)
        {
            Console.WriteLine($"Jobs     : {(snap.Activity.IsBusy ? "BUSY" : "IDLE")} - {snap.Activity.Summary}");
        }

        foreach (var w in snap.Safety.Warnings)
        {
            Console.WriteLine($"WARN     : {w}");
        }
        foreach (var b in snap.Safety.BlockReasons)
        {
            Console.WriteLine($"BLOCKED  : {b}");
        }
        Console.WriteLine();
    }

    private static void PrintOutcome(OperationOutcome outcome)
    {
        Console.WriteLine();
        Console.WriteLine($"[{outcome.Title}] {outcome.Message}");
        if (outcome.BusyReport is { IsBusy: true })
        {
            foreach (var s in outcome.BusyReport.Signals)
            {
                Console.WriteLine($"  - {s.Category}: {s.Description}");
            }
        }
        if (outcome.Status is not null)
        {
            Console.WriteLine($"Current State: {outcome.Status.Headline}");
        }
        Console.WriteLine();
    }

    private static string? ReadOption(string[] args, string key)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
        ClaudeManager — Cross-platform Safe Launcher & Teardown Guard for Claude Desktop

        Usage:
          ClaudeManager                  Launch the graphical dashboard + system tray guard
          ClaudeManager status           Show VPN, ipcheck.ing Geo-IP, Claude process & service status
          ClaudeManager open             Verify VPN + country (ipcheck.ing) and launch Claude Desktop if safe
          ClaudeManager close [--force]  Check for active Claude jobs, close Claude, stop services, and verify clean
          ClaudeManager watch            Monitor VPN continuously and auto-close Claude if VPN drops
          ClaudeManager harden-service   Set background startup (e.g. CoworkVMService) to Manual
          ClaudeManager config [show|path|init]

        Options:
          --json                         Output structured JSON for automation scripts
          --force                        Skip active-job warning during close
          --config <path>                Override config.json location
        """);
    }
}
