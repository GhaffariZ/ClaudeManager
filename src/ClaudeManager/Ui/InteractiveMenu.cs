using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Orchestration;
using Spectre.Console;

namespace ClaudeManager.Ui;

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

            StatusRenderer.RenderBanner();

            var snap = await AnsiConsole.Status()
                .Spinner(Spinner.Known.Dots)
                .SpinnerStyle(Style.Parse("#D97757"))
                .StartAsync("Checking VPN, ipcheck.ing Geo-IP, and Claude status...", _ =>
                    manager.GetStatusAsync(configPath, sampleJobs: true))
                .ConfigureAwait(false);

            StatusRenderer.RenderStatus(snap);

            if (lastOutcome is not null)
            {
                StatusRenderer.RenderOutcome(lastOutcome);
                lastOutcome = null;
            }

            // Reclaim temporary startup/HTTP allocations while waiting on idle user input
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);

            var choices = BuildMenuChoices(snap);
            var selected = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("[bold #FAF6F0]Choose an action[/] [grey62](Up/Down arrows + Enter, or type 1-7)[/]")
                    .PageSize(10)
                    .EnableSearch()
                    .HighlightStyle(new Style(StatusRenderer.Terracotta, decoration: Decoration.Bold))
                    .AddChoices(choices));

            if (selected.StartsWith("1.", StringComparison.Ordinal))
            {
                lastOutcome = await AnsiConsole.Status()
                    .Spinner(Spinner.Known.Dots)
                    .StartAsync("Verifying network safety & launching Claude...", _ =>
                        manager.OpenSafelyAsync(configPath))
                    .ConfigureAwait(false);
            }
            else if (selected.StartsWith("2.", StringComparison.Ordinal))
            {
                lastOutcome = await RunInteractiveSafeCloseAsync(manager, configPath).ConfigureAwait(false);
            }
            else if (selected.StartsWith("3.", StringComparison.Ordinal))
            {
                await RunInteractiveWatchGuardAsync(manager, configPath).ConfigureAwait(false);
            }
            else if (selected.StartsWith("4.", StringComparison.Ordinal))
            {
                // Loop naturally refreshes status & job check
            }
            else if (selected.StartsWith("5.", StringComparison.Ordinal))
            {
                lastOutcome = await manager.HardenStartupAsync(configPath).ConfigureAwait(false);
            }
            else if (selected.StartsWith("6.", StringComparison.Ordinal))
            {
                await RunSettingsMenuAsync(manager, configPath).ConfigureAwait(false);
            }
            else
            {
                AnsiConsole.MarkupLine("[grey]Goodbye.[/]");
                return 0;
            }
        }
    }

    private static List<string> BuildMenuChoices(ManagerStatusSnapshot snap)
    {
        var list = new List<string>
        {
            "1. Open Claude Safely (Check VPN + ipcheck.ing first)",
            "2. Safe Close for VPN Off (Check active work & stop everything)",
            "3. Start Watch Guard (Auto-close Claude if VPN drops)",
            "4. Refresh Status & Active Work"
        };

        if (snap.Runtime.HasAutoStartRisk)
        {
            list.Add("5. Fix Boot Auto-Start (Set CoworkVMService to Manual)");
        }
        else
        {
            list.Add("5. Boot Service Hardening (Check / Set Manual Startup)");
        }

        list.Add("6. Settings (Countries, IPv6 & Proxy rules, Watch interval)");
        list.Add("7. Exit");
        return list;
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
                    $"[orange1]• [[{Markup.Escape(s.Category)}]] {Markup.Escape(s.Description)}[/]"));
                AnsiConsole.Write(new Panel(new Markup(
                    $"[bold orange1]Claude Currently Has Active Work[/]\n[white]Closing now may interrupt an active task:[/]\n{signals}"))
                {
                    Border = BoxBorder.Rounded,
                    BorderStyle = new Style(Color.Orange1),
                    Expand = true
                });

                var choice = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("[bold white]How would you like to proceed?[/]")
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
        if (!Console.IsOutputRedirected) AnsiConsole.Clear();
        StatusRenderer.RenderBanner();
        AnsiConsole.MarkupLine("[bold #D97757]✳ Watch Guard Active[/] [grey62]— Monitoring VPN & Geo-IP continuously. Press[/] [bold #FAF6F0]Q[/] [grey62]or[/] [bold #FAF6F0]Esc[/] [grey62]to return to menu.[/]\n");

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
            .AddColumn("Time")
            .AddColumn("State")
            .AddColumn("Country / IP")
            .AddColumn("Details");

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

                    if (table.Rows.Count >= 12) table.RemoveRow(0);
                    table.AddRow(
                        ts,
                        $"[{stateColor}]{Markup.Escape(tick.Status.OverallState.ToString())}[/]",
                        Markup.Escape(geo),
                        Markup.Escape(tick.Note));
                    ctx.Refresh();
                    GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
                    return Task.CompletedTask;
                }, configPath, cts.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Returned to menu cleanly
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
            StatusRenderer.RenderBanner();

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

    private static string[] SplitCodes(string raw) =>
        raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
