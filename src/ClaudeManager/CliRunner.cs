using System.Text.Json;
using System.Text.Json.Serialization;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Orchestration;
using ClaudeManager.Core.Updates;
using ClaudeManager.Ui;
using Spectre.Console;

namespace ClaudeManager;

/// <summary>
/// Executes non-interactive and interactive terminal subcommands using <see cref="ClaudeManagerService"/>.
/// </summary>
internal static class CliRunner
{
    public static async Task<int> RunAsync(string[] args)
    {
        var cmd = args[0].Trim().ToLowerInvariant();
        var flags = args.Skip(1).ToArray();
        var json = flags.Contains("--json", StringComparer.OrdinalIgnoreCase);
        var force = flags.Contains("--force", StringComparer.OrdinalIgnoreCase);
        var yes = flags.Contains("--yes", StringComparer.OrdinalIgnoreCase) || flags.Contains("-y", StringComparer.OrdinalIgnoreCase);
        var checkOnly = flags.Contains("--check", StringComparer.OrdinalIgnoreCase);
        var configPath = Program.ReadOption(flags, "--config");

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
                var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
                var snap = json || Console.IsOutputRedirected
                    ? await manager.GetStatusAsync(configPath, sampleJobs: true).ConfigureAwait(false)
                    : await AnsiConsole.Status()
                        .Spinner(Spinner.Known.Dots)
                        .SpinnerStyle(Style.Parse("#D97757"))
                        .StartAsync("Checking VPN, ipcheck.ing Geo-IP, and Claude status...", _ =>
                            manager.GetStatusAsync(configPath, sampleJobs: true))
                        .ConfigureAwait(false);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(snap, AppJsonContext.Default.ManagerStatusSnapshot));
                }
                else
                {
                    StatusRenderer.RenderBanner(cfg);
                    StatusRenderer.RenderStatus(snap, cfg);
                }
                return snap.OverallState == OverallSafetyState.UnsafeExposeRisk ? 1 : 0;
            }

            case "open":
            {
                var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
                var outcome = json || Console.IsOutputRedirected
                    ? await manager.OpenSafelyAsync(configPath).ConfigureAwait(false)
                    : await AnsiConsole.Status()
                        .Spinner(Spinner.Known.Dots)
                        .SpinnerStyle(Style.Parse("#D97757"))
                        .StartAsync("Verifying VPN & ipcheck.ing before opening Claude...", _ =>
                            manager.OpenSafelyAsync(configPath))
                        .ConfigureAwait(false);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(outcome, AppJsonContext.Default.OperationOutcome));
                }
                else
                {
                    StatusRenderer.RenderBanner(cfg);
                    StatusRenderer.RenderOutcome(outcome);
                    if (outcome.Status is not null)
                    {
                        AnsiConsole.WriteLine();
                        StatusRenderer.RenderStatus(outcome.Status, cfg);
                    }
                }
                return outcome.ExitCode;
            }

            case "close":
            {
                var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
                Func<ActivityReport, Task<BusyAction>>? busyPrompt = null;
                if (!force && !json && !Console.IsInputRedirected)
                {
                    busyPrompt = PromptBusyDecisionAsync;
                }

                var outcome = await manager.CloseSafelyAsync(force, busyPrompt, configPath).ConfigureAwait(false);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(outcome, AppJsonContext.Default.OperationOutcome));
                }
                else
                {
                    StatusRenderer.RenderBanner(cfg);
                    StatusRenderer.RenderOutcome(outcome);
                    if (outcome.Status is not null)
                    {
                        AnsiConsole.WriteLine();
                        StatusRenderer.RenderStatus(outcome.Status, cfg);
                    }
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

                AnsiConsole.MarkupLine("[bold #D97757]◈ ClaudeManager Watch Guard active[/] (press Ctrl+C to stop)...");
                var guard = new WatchGuardService(manager);
                try
                {
                    await guard.RunLoopAsync(tick =>
                    {
                        var ts = DateTime.Now.ToString("HH:mm:ss");
                        var color = tick.EmergencyTriggered ? "#F87171" : "#6EE7B7";
                        var tag = tick.EmergencyTriggered ? "EMERGENCY" : tick.Status.OverallState.ToString();
                        AnsiConsole.MarkupLine($"[grey62]{ts}[/] [{color}][[{Markup.Escape(tag)}]][/] {Markup.Escape(tick.Note)}");
                        return Task.CompletedTask;
                    }, configPath, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    AnsiConsole.MarkupLine("[grey62]Watch Guard stopped.[/]");
                }
                return 0;
            }

            case "harden-service":
            {
                var outcome = await manager.HardenStartupAsync(configPath).ConfigureAwait(false);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(outcome, AppJsonContext.Default.OperationOutcome));
                }
                else
                {
                    StatusRenderer.RenderOutcome(outcome);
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
                Console.WriteLine(JsonSerializer.Serialize(cfg, AppJsonContext.Default.AppConfig));
                return 0;
            }

            case "update":
            case "check-update":
            case "check-updates":
            {
                var updater = GitHubReleaseUpdater.CreateDefault();
                var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
                var check = json || Console.IsOutputRedirected
                    ? await updater.CheckForUpdateAsync().ConfigureAwait(false)
                    : await AnsiConsole.Status()
                        .Spinner(Spinner.Known.Dots)
                        .SpinnerStyle(Style.Parse("#D97757"))
                        .StartAsync("Checking GitHub Releases for updates...", _ => updater.CheckForUpdateAsync())
                        .ConfigureAwait(false);

                var isCheckOnly = checkOnly || cmd is "check-update" or "check-updates";
                if (isCheckOnly || !check.Success || !check.IsUpdateAvailable)
                {
                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(check, AppJsonContext.Default.UpdateCheckResult));
                    }
                    else
                    {
                        StatusRenderer.RenderBanner(cfg);
                        StatusRenderer.RenderUpdateCheck(check);
                    }
                    return check.Success ? 0 : 3;
                }

                if (!yes)
                {
                    if (Console.IsInputRedirected)
                    {
                        if (json)
                        {
                            Console.WriteLine(JsonSerializer.Serialize(check, AppJsonContext.Default.UpdateCheckResult));
                        }
                        else
                        {
                            StatusRenderer.RenderBanner(cfg);
                            StatusRenderer.RenderUpdateCheck(check);
                            AnsiConsole.MarkupLine("[#F59E0B]Run 'ClaudeManager update --yes' to download and install cleanly.[/]");
                        }
                        return 0;
                    }

                    StatusRenderer.RenderBanner(cfg);
                    StatusRenderer.RenderUpdateCheck(check);
                    AnsiConsole.WriteLine();
                    if (!AnsiConsole.Confirm($"Download, verify SHA-256, and install ClaudeManager v{check.LatestVersion}?"))
                    {
                        AnsiConsole.MarkupLine("[grey62]Update cancelled.[/]");
                        return 0;
                    }
                }

                var install = json || Console.IsOutputRedirected
                    ? await updater.DownloadAndInstallAsync(check).ConfigureAwait(false)
                    : await AnsiConsole.Status()
                        .Spinner(Spinner.Known.Dots)
                        .SpinnerStyle(Style.Parse("#D97757"))
                        .StartAsync($"Downloading {check.AssetName} & verifying SHA-256...", _ =>
                            updater.DownloadAndInstallAsync(check))
                        .ConfigureAwait(false);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(install, AppJsonContext.Default.UpdateInstallResult));
                }
                else
                {
                    StatusRenderer.RenderUpdateInstall(install);
                }

                return install.ExitCode;
            }

            default:
                Console.Error.WriteLine($"Unknown command '{args[0]}'. Run 'ClaudeManager --help' for usage.");
                return 3;
        }
    }

    private static Task<BusyAction> PromptBusyDecisionAsync(ActivityReport report)
    {
        AnsiConsole.WriteLine();
        foreach (var signal in report.Signals)
        {
            AnsiConsole.MarkupLine($"[orange1]  • [[{Markup.Escape(signal.Category)}]] {Markup.Escape(signal.Description)}[/]");
        }

        var pick = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("[bold orange1]Claude appears busy. Choose action:[/]")
                .AddChoices("Wait 2s & Check Again", "Force Close Anyway", "Cancel"));

        var action = pick switch
        {
            "Force Close Anyway" => BusyAction.ForceClose,
            "Cancel" => BusyAction.Cancel,
            _ => BusyAction.WaitAndRecheck
        };
        return Task.FromResult(action);
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
        ClaudeManager — Cross-platform Safe Launcher & Teardown Guard for Claude Desktop

        Usage:
          ClaudeManager                  Launch the interactive terminal menu UI
          ClaudeManager status           Show VPN, ipcheck.ing Geo-IP, Claude process & service status
          ClaudeManager open             Verify VPN + country (ipcheck.ing) and launch Claude Desktop if safe
          ClaudeManager close [--force]  Check for active Claude jobs, close Claude, stop services, and verify clean
          ClaudeManager watch            Monitor VPN continuously and auto-close Claude if VPN drops
          ClaudeManager harden-service   Set background startup (e.g. CoworkVMService) to Manual
          ClaudeManager update           Check GitHub Releases & update ClaudeManager binary (--check, --yes)
          ClaudeManager config [show|path|init]

        Options:
          --json                         Output structured JSON for automation scripts
          --force                        Skip active-job warning during close
          --check                        Check for updates without modifying files
          --yes, -y                      Install update without interactive confirmation
          --config <path>                Override config.json location
        """);
    }
}
