using System.Diagnostics;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Orchestration;
using ClaudeManager.Core.Updates;
using Spectre.Console;

namespace ClaudeManager.Ui;

internal enum MenuAction
{
    Open,
    Close,
    Watch,
    Refresh,
    Harden,
    Settings,
    Update,
    Exit
}

internal sealed record MenuOption(MenuAction Action, string MarkupText, string SearchText);

/// <summary>
/// Friendly arrow-key interactive Terminal UI for launching, closing, monitoring, and configuring Claude Desktop safely.
/// </summary>
internal static class InteractiveMenu
{
    public static async Task<int> RunAsync(string? configPath = null)
    {
        var manager = ClaudeManagerService.CreateDefault();
        OperationOutcome? lastOutcome = null;

        while (true)
        {
            if (!Console.IsOutputRedirected)
            {
                AnsiConsole.Clear();
            }

            var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
            StatusRenderer.RenderBanner(cfg);

            var snap = await AnsiConsole.Status()
                .Spinner(Spinner.Known.Dots)
                .SpinnerStyle(Style.Parse("#D97757"))
                .StartAsync("Checking VPN, ipcheck.ing Geo-IP, and Claude status...", _ =>
                    manager.GetStatusAsync(configPath, sampleJobs: true))
                .ConfigureAwait(false);

            StatusRenderer.RenderStatus(snap, cfg);

            if (lastOutcome is not null)
            {
                StatusRenderer.RenderOutcome(lastOutcome);
                AnsiConsole.WriteLine();
                lastOutcome = null;
            }

            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);

            var options = BuildMenuOptions(snap);
            var selected = AnsiConsole.Prompt(
                new SelectionPrompt<MenuOption>()
                    .Title("[bold #FAF6F0]Select action[/] [grey54](Up/Down + Enter, or type 1-8)[/]")
                    .PageSize(10)
                    .EnableSearch()
                    .HighlightStyle(new Style(StatusRenderer.Terracotta, decoration: Decoration.Bold))
                    .UseConverter(opt => opt.MarkupText)
                    .AddChoices(options));

            switch (selected.Action)
            {
                case MenuAction.Open:
                    lastOutcome = await AnsiConsole.Status()
                        .Spinner(Spinner.Known.Dots)
                        .SpinnerStyle(Style.Parse("#D97757"))
                        .StartAsync("Verifying VPN & ipcheck.ing before opening Claude...", _ =>
                            manager.OpenSafelyAsync(configPath))
                        .ConfigureAwait(false);
                    break;

                case MenuAction.Close:
                    lastOutcome = await RunInteractiveSafeCloseAsync(manager, configPath).ConfigureAwait(false);
                    break;

                case MenuAction.Watch:
                    await RunInteractiveWatchGuardAsync(manager, configPath).ConfigureAwait(false);
                    break;

                case MenuAction.Refresh:
                    break;

                case MenuAction.Harden:
                    lastOutcome = await manager.HardenStartupAsync(configPath).ConfigureAwait(false);
                    break;

                case MenuAction.Settings:
                    await RunSettingsMenuAsync(manager, configPath).ConfigureAwait(false);
                    break;

                case MenuAction.Update:
                {
                    var relaunchExit = await RunInteractiveUpdateAsync(configPath, outcome => lastOutcome = outcome)
                        .ConfigureAwait(false);
                    if (relaunchExit is int code)
                    {
                        return code;
                    }
                    break;
                }

                case MenuAction.Exit:
                    AnsiConsole.MarkupLine("[grey62]Stay safe. Goodbye.[/]");
                    return 0;
            }
        }
    }

    internal static List<MenuOption> BuildMenuOptions(ManagerStatusSnapshot snap)
    {
        var openLabel = snap.Safety.Verdict == SafetyVerdict.Blocked
            ? "[grey54]1. Open Claude Safely         (Turn on VPN first)[/]"
            : "[bold #6EE7B7]1.[/] [#FAF6F0]Open Claude Safely[/]          [grey62]Verify VPN + ipcheck.ing & launch[/]";

        var closeLabel = snap.Runtime.IsAnythingRunning
            ? "[bold #7DD3FC]2.[/] [bold #FAF6F0]Safe Close for VPN Off[/]      [grey62]Check active work & stop everything[/]"
            : "[bold #7DD3FC]2.[/] [#FAF6F0]Safe Close for VPN Off[/]      [grey62]Verify 0 processes & services[/]";

        var hardenLabel = snap.Runtime.HasAutoStartRisk
            ? "[bold #F59E0B]5. Fix Boot Auto-Start[/]         [#F59E0B]Set CoworkVMService to Manual (!)[/]"
            : "[bold grey62]5.[/] [#FAF6F0]Boot Service Hardening[/]      [grey62]Check / set Manual startup[/]";

        return
        [
            new(MenuAction.Open, openLabel, "1 Open Claude Safely"),
            new(MenuAction.Close, closeLabel, "2 Safe Close for VPN Off"),
            new(MenuAction.Watch, "[bold #D97757]3.[/] [#FAF6F0]Start Watch Guard[/]           [grey62]Live monitor & auto-close if VPN drops[/]", "3 Start Watch Guard"),
            new(MenuAction.Refresh, "[bold grey62]4.[/] [#FAF6F0]Refresh Status & Jobs[/]       [grey62]Re-check VPN, IP & active tasks[/]", "4 Refresh Status"),
            new(MenuAction.Harden, hardenLabel, "5 Fix Boot Auto-Start"),
            new(MenuAction.Settings, "[bold grey62]6.[/] [#FAF6F0]Settings & Country Rules[/]    [grey62]Edit blocklist/allowlist & watch rules[/]", "6 Settings"),
            new(MenuAction.Update, "[bold #D97757]7.[/] [#FAF6F0]Check & Install Updates[/]     [grey62]Check GitHub Releases & update binary[/]", "7 Check Install Updates"),
            new(MenuAction.Exit, "[grey54]8. Exit[/]", "8 Exit")
        ];
    }

    private static async Task<OperationOutcome> RunInteractiveSafeCloseAsync(
        ClaudeManagerService manager,
        string? configPath)
    {
        return await manager.CloseSafelyAsync(
            force: false,
            onBusy: report =>
            {
                AnsiConsole.WriteLine();
                var signals = string.Join("\n", report.Signals.Select(s =>
                    $"[#F59E0B]• [[{Markup.Escape(s.Category)}]] {Markup.Escape(s.Description)}[/]"));
                AnsiConsole.Write(new Panel(new Markup(
                    $"[bold #F59E0B]Claude Currently Has Active Work[/]\n[#FAF6F0]Closing now may interrupt an active task:[/]\n{signals}"))
                {
                    Border = BoxBorder.Rounded,
                    BorderStyle = new Style(StatusRenderer.WarmAmber),
                    Expand = true
                });

                var choice = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("[bold #FAF6F0]How would you like to proceed?[/]")
                        .HighlightStyle(new Style(StatusRenderer.Terracotta, decoration: Decoration.Bold))
                        .AddChoices(
                            "Wait 2s & Check Again",
                            "Force Close Anyway",
                            "Cancel (Keep Claude Running)"));

                var action = choice switch
                {
                    "Force Close Anyway" => BusyAction.ForceClose,
                    "Cancel (Keep Claude Running)" => BusyAction.Cancel,
                    _ => BusyAction.WaitAndRecheck
                };
                return Task.FromResult(action);
            },
            configPath: configPath).ConfigureAwait(false);
    }

    private static async Task RunInteractiveWatchGuardAsync(ClaudeManagerService manager, string? configPath)
    {
        var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);
        if (!Console.IsOutputRedirected) AnsiConsole.Clear();
        StatusRenderer.RenderBanner(cfg);
        AnsiConsole.MarkupLine(
            $"[bold #D97757]◈ Watch Guard ● LIVE[/]  [grey62]Interval: {cfg.ClaudePolicy.WatchIntervalSeconds}s  •  Press[/] [bold #FAF6F0]Q[/] [grey62]or[/] [bold #FAF6F0]Esc[/] [grey62]to return to menu[/]\n");

        using var cts = new CancellationTokenSource();
        var keyMonitor = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                if (Console.KeyAvailable)
                {
                    var key = Console.ReadKey(intercept: true).Key;
                    if (key is ConsoleKey.Q or ConsoleKey.Escape)
                    {
                        cts.Cancel();
                        break;
                    }
                }
                await Task.Delay(120, cts.Token).ConfigureAwait(false);
            }
        });

        var guard = new WatchGuardService(manager);
        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(StatusRenderer.WarmStone)
            .Expand()
            .AddColumn(new TableColumn("[bold #D97757]Time[/]").NoWrap())
            .AddColumn(new TableColumn("[bold #FAF6F0]State[/]").NoWrap())
            .AddColumn(new TableColumn("[bold #FAF6F0]Country / IP[/]").NoWrap())
            .AddColumn(new TableColumn("[bold #FAF6F0]Details[/]"));

        try
        {
            await AnsiConsole.Live(table).StartAsync(async ctx =>
            {
                await guard.RunLoopAsync(tick =>
                {
                    var ts = DateTime.Now.ToString("HH:mm:ss");
                    var stateColor = tick.EmergencyTriggered
                        ? "#F87171"
                        : tick.Status.OverallState == OverallSafetyState.RunningProtected
                            ? "#6EE7B7"
                            : "#D97757";
                    var geo = $"{tick.Status.Safety.CountryCode ?? "?"} ({tick.Status.Safety.PublicIpv4 ?? "-"})";

                    if (table.Rows.Count >= 10) table.RemoveRow(0);
                    table.AddRow(
                        $"[grey62]{ts}[/]",
                        $"[{stateColor}]{Markup.Escape(tick.Status.OverallState.ToString())}[/]",
                        $"[#FAF6F0]{Markup.Escape(geo)}[/]",
                        $"[grey78]{Markup.Escape(tick.Note)}[/]");
                    ctx.Refresh();
                    GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
                    return Task.CompletedTask;
                }, configPath, cts.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Returned cleanly
        }
        finally
        {
            cts.Cancel();
            try { await keyMonitor.ConfigureAwait(false); } catch { }
        }
    }

    private static async Task RunSettingsMenuAsync(ClaudeManagerService manager, string? configPath)
    {
        var cfg = await manager.ConfigStore.LoadAsync(configPath).ConfigureAwait(false);

        while (true)
        {
            if (!Console.IsOutputRedirected) AnsiConsole.Clear();
            StatusRenderer.RenderBanner(cfg);

            var summary = new Table()
                .Border(TableBorder.Rounded)
                .BorderColor(StatusRenderer.WarmStone)
                .Expand()
                .AddColumn("[bold #D97757]Setting[/]")
                .AddColumn("[bold #FAF6F0]Value[/]");

            summary.AddRow("Country Mode", cfg.CountryPolicy.Mode.ToString());
            summary.AddRow("Blocked Countries", string.Join(", ", cfg.CountryPolicy.BlockedCountries));
            summary.AddRow("Allowed Countries", cfg.CountryPolicy.AllowedCountries.Count == 0 ? "(none)" : string.Join(", ", cfg.CountryPolicy.AllowedCountries));
            summary.AddRow("Require VPN / Proxy", cfg.NetworkPolicy.RequireAdapterOrProxy.ToString());
            summary.AddRow("Allow Proxy-Only Mode", cfg.NetworkPolicy.AllowProxyOnlyMode.ToString());
            summary.AddRow("Check IPv6 Leak", cfg.NetworkPolicy.CheckIpv6Leak.ToString());
            summary.AddRow("Watch Interval (sec)", cfg.ClaudePolicy.WatchIntervalSeconds.ToString());
            summary.AddRow("Watch Force Close on Drop", cfg.ClaudePolicy.WatchForceCloseOnDrop.ToString());
            summary.AddRow("Config File", Markup.Escape(ConfigStore.ResolvePath(configPath)));
            AnsiConsole.Write(summary);
            AnsiConsole.WriteLine();

            var pick = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("[bold #FAF6F0]Edit setting[/]")
                    .HighlightStyle(new Style(StatusRenderer.Terracotta, decoration: Decoration.Bold))
                    .AddChoices(
                        "Toggle Blocklist / Allowlist Mode",
                        "Edit Blocked Countries",
                        "Edit Allowed Countries",
                        "Toggle Require VPN Adapter or Proxy",
                        "Toggle Allow Proxy-Only Mode",
                        "Toggle IPv6 Leak Check",
                        "Toggle Watch Force-Close on VPN Drop",
                        "Set Watch Interval Seconds",
                        "Save & Back to Main Menu",
                        "Cancel Without Saving"));

            switch (pick)
            {
                case "Toggle Blocklist / Allowlist Mode":
                    cfg = cfg with
                    {
                        CountryPolicy = cfg.CountryPolicy with
                        {
                            Mode = cfg.CountryPolicy.Mode == CountryPolicyMode.Blocklist
                                ? CountryPolicyMode.Allowlist
                                : CountryPolicyMode.Blocklist
                        }
                    };
                    break;

                case "Edit Blocked Countries":
                {
                    var raw = AnsiConsole.Ask("Blocked 2-letter ISO codes (comma-separated):",
                        string.Join(", ", cfg.CountryPolicy.BlockedCountries));
                    cfg = cfg with { CountryPolicy = cfg.CountryPolicy with { BlockedCountries = SplitCodes(raw) } };
                    break;
                }

                case "Edit Allowed Countries":
                {
                    var raw = AnsiConsole.Ask("Allowed 2-letter ISO codes (comma-separated):",
                        string.Join(", ", cfg.CountryPolicy.AllowedCountries));
                    cfg = cfg with { CountryPolicy = cfg.CountryPolicy with { AllowedCountries = SplitCodes(raw) } };
                    break;
                }

                case "Toggle Require VPN Adapter or Proxy":
                    cfg = cfg with { NetworkPolicy = cfg.NetworkPolicy with { RequireAdapterOrProxy = !cfg.NetworkPolicy.RequireAdapterOrProxy } };
                    break;

                case "Toggle Allow Proxy-Only Mode":
                    cfg = cfg with { NetworkPolicy = cfg.NetworkPolicy with { AllowProxyOnlyMode = !cfg.NetworkPolicy.AllowProxyOnlyMode } };
                    break;

                case "Toggle IPv6 Leak Check":
                    cfg = cfg with { NetworkPolicy = cfg.NetworkPolicy with { CheckIpv6Leak = !cfg.NetworkPolicy.CheckIpv6Leak } };
                    break;

                case "Toggle Watch Force-Close on VPN Drop":
                    cfg = cfg with { ClaudePolicy = cfg.ClaudePolicy with { WatchForceCloseOnDrop = !cfg.ClaudePolicy.WatchForceCloseOnDrop } };
                    break;

                case "Set Watch Interval Seconds":
                {
                    var sec = AnsiConsole.Ask("Watch interval in seconds (2-60):", cfg.ClaudePolicy.WatchIntervalSeconds);
                    cfg = cfg with { ClaudePolicy = cfg.ClaudePolicy with { WatchIntervalSeconds = sec } };
                    break;
                }

                case "Save & Back to Main Menu":
                    await manager.ConfigStore.SaveAsync(cfg, configPath).ConfigureAwait(false);
                    return;

                default:
                    return;
            }
        }
    }

    private static async Task<int?> RunInteractiveUpdateAsync(
        string? configPath,
        Action<OperationOutcome> setOutcome)
    {
        var updater = GitHubReleaseUpdater.CreateDefault();
        var check = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("#D97757"))
            .StartAsync("Checking GitHub Releases for updates...", _ => updater.CheckForUpdateAsync())
            .ConfigureAwait(false);

        if (!check.Success)
        {
            setOutcome(new OperationOutcome(
                Success: false,
                ExitCode: 3,
                Title: "Update Check Failed",
                Message: check.Error ?? "Could not reach GitHub Releases."));
            return null;
        }

        if (!check.IsUpdateAvailable)
        {
            setOutcome(new OperationOutcome(
                Success: true,
                ExitCode: 0,
                Title: "Up to Date",
                Message: $"ClaudeManager v{check.CurrentVersion} matches the latest GitHub release (v{check.LatestVersion})."));
            return null;
        }

        AnsiConsole.WriteLine();
        StatusRenderer.RenderUpdateCheck(check);
        AnsiConsole.WriteLine();

        var action = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title($"[bold #FAF6F0]Update to v{Markup.Escape(check.LatestVersion ?? "?")}?[/]")
                .HighlightStyle(new Style(StatusRenderer.Terracotta, decoration: Decoration.Bold))
                .AddChoices(
                    $"Download, Verify SHA-256 & Install v{check.LatestVersion}",
                    "Skip & Return to Menu"));

        if (!action.StartsWith("Download", StringComparison.Ordinal))
        {
            return null;
        }

        var install = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("#D97757"))
            .StartAsync($"Downloading {check.AssetName} & verifying SHA-256...", _ =>
                updater.DownloadAndInstallAsync(check))
            .ConfigureAwait(false);

        if (!install.Success)
        {
            setOutcome(new OperationOutcome(
                Success: false,
                ExitCode: install.ExitCode,
                Title: install.Title,
                Message: install.Message));
            return null;
        }

        AnsiConsole.WriteLine();
        StatusRenderer.RenderUpdateInstall(install);
        AnsiConsole.WriteLine();

        if (install.UpdatedOnDisk && !string.IsNullOrWhiteSpace(install.TargetExecutablePath))
        {
            var restart = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("[bold #FAF6F0]Restart ClaudeManager now to run the updated version?[/]")
                    .HighlightStyle(new Style(StatusRenderer.Terracotta, decoration: Decoration.Bold))
                    .AddChoices(
                        $"Restart Now (Launch v{check.LatestVersion})",
                        "Continue (Restart Later)"));

            if (restart.StartsWith("Restart", StringComparison.Ordinal))
            {
                var psi = new ProcessStartInfo(install.TargetExecutablePath)
                {
                    UseShellExecute = false
                };
                if (!string.IsNullOrWhiteSpace(configPath))
                {
                    psi.ArgumentList.Add("--config");
                    psi.ArgumentList.Add(configPath);
                }

                using var child = Process.Start(psi);
                if (child is not null)
                {
                    await child.WaitForExitAsync().ConfigureAwait(false);
                    return child.ExitCode;
                }
            }
        }

        setOutcome(new OperationOutcome(
            Success: true,
            ExitCode: 0,
            Title: install.Title,
            Message: $"{install.Message} Restart ClaudeManager to use the updated binary."));
        return null;
    }

    private static string[] SplitCodes(string raw) =>
        raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
