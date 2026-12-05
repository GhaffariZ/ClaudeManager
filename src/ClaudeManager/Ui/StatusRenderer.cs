using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using Spectre.Console;

namespace ClaudeManager.Ui;

/// <summary>
/// Renders Claude-inspired two-column bento status cards, hero banner, policy strip, and action panels.
/// </summary>
internal static class StatusRenderer
{
    public static readonly Color Terracotta = new(217, 119, 87);
    public static readonly Color WarmStone = new(68, 62, 57);
    public static readonly Color SageSafe = new(110, 231, 183);
    public static readonly Color WarmAmber = new(245, 158, 11);
    public static readonly Color CoralDanger = new(248, 113, 113);

    public static void RenderBanner(AppConfig? config = null)
    {
        var osLabel = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux";
        var modeLabel = config is null
            ? osLabel
            : $"{osLabel} • {config.CountryPolicy.Mode} • {(config.NetworkPolicy.CheckIpv6Leak ? "IPv6 Guard" : "IPv4")}";

        var headerGrid = new Grid()
            .Expand()
            .AddColumn(new GridColumn().LeftAligned())
            .AddColumn(new GridColumn().RightAligned());

        headerGrid.AddRow(
            new Markup("[bold #D97757]◈ ClaudeManager[/] [grey62]v1.3.1[/]"),
            new Markup($"[grey62]{Markup.Escape(modeLabel)}[/]"));

        AnsiConsole.Write(headerGrid);
        AnsiConsole.Write(new Rule { Style = new Style(WarmStone) });
    }

    public static void RenderStatus(ManagerStatusSnapshot snap, AppConfig? config = null)
    {
        var (borderColor, badgeColor, badge) = snap.OverallState switch
        {
            OverallSafetyState.RunningProtected => (SageSafe, "#6EE7B7", "● PROTECTED"),
            OverallSafetyState.SafeToOpen => (SageSafe, "#6EE7B7", "● READY"),
            OverallSafetyState.SafeForVpnOff => (Terracotta, "#D97757", "● ALL STOPPED"),
            OverallSafetyState.BlockedToOpen => (WarmAmber, "#F59E0B", "● BLOCKED"),
            OverallSafetyState.UnsafeExposeRisk => (CoralDanger, "#F87171", "● DANGER"),
            _ => (WarmStone, "grey70", "● STATUS")
        };

        if (snap.Safety.Verdict == SafetyVerdict.SafeWithWarnings &&
            snap.OverallState is OverallSafetyState.SafeToOpen or OverallSafetyState.RunningProtected)
        {
            borderColor = WarmAmber;
            badgeColor = "#F59E0B";
        }

        var hero = new Panel(
            new Markup($"[bold {badgeColor}]{badge}[/]  [bold #FAF6F0]{Markup.Escape(snap.Headline)}[/]\n[grey78]{Markup.Escape(snap.Guidance)}[/]"))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(borderColor),
            Padding = new Padding(2, 0),
            Expand = true
        };
        AnsiConsole.Write(hero);

        var networkCard = BuildNetworkCard(snap);
        var claudeCard = BuildClaudeCard(snap);

        var useTwoColumns = AnsiConsole.Profile.Width >= 82;
        if (useTwoColumns)
        {
            var layout = new Grid()
                .Expand()
                .AddColumn(new GridColumn().PadRight(1))
                .AddColumn(new GridColumn().PadLeft(1));
            layout.AddRow(networkCard, claudeCard);
            AnsiConsole.Write(layout);
        }
        else
        {
            AnsiConsole.Write(networkCard);
            AnsiConsole.Write(claudeCard);
        }

        if (snap.Safety.BlockReasons.Count > 0 || snap.Safety.Warnings.Count > 0)
        {
            var lines = new List<string>();
            lines.AddRange(snap.Safety.BlockReasons.Select(b => $"[#F87171]● BLOCKED: {Markup.Escape(b)}[/]"));
            lines.AddRange(snap.Safety.Warnings.Select(w => $"[#F59E0B]● WARNING: {Markup.Escape(w)}[/]"));

            var warnPanel = new Panel(new Markup(string.Join("\n", lines)))
            {
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(snap.Safety.BlockReasons.Count > 0 ? CoralDanger : WarmAmber),
                Padding = new Padding(2, 0),
                Expand = true
            };
            AnsiConsole.Write(warnPanel);
        }

        if (config is not null)
        {
            var listLabel = config.CountryPolicy.Mode == CountryPolicyMode.Blocklist
                ? $"Blocked: {string.Join(", ", config.CountryPolicy.BlockedCountries)}"
                : $"Allowed: {string.Join(", ", config.CountryPolicy.AllowedCountries)}";
            AnsiConsole.MarkupLine(
                $"[grey54]Policy:[/] [grey70]{Markup.Escape(listLabel)}[/]  [grey42]•[/]  " +
                $"[grey54]Watch:[/] [grey70]{config.ClaudePolicy.WatchIntervalSeconds}s[/]  [grey42]•[/]  " +
                $"[grey54]Auto-Close Drop:[/] [grey70]{(config.ClaudePolicy.WatchForceCloseOnDrop ? "ON" : "OFF")}[/]");
        }

        AnsiConsole.WriteLine();
    }

    public static void RenderOutcome(OperationOutcome outcome)
    {
        var color = outcome.Success ? SageSafe : (outcome.ExitCode == 2 ? WarmAmber : CoralDanger);
        var tagColor = outcome.Success ? "#6EE7B7" : (outcome.ExitCode == 2 ? "#F59E0B" : "#F87171");
        var symbol = outcome.Success ? "✓" : (outcome.ExitCode == 2 ? "!" : "✕");

        var body = $"[bold {tagColor}]{symbol} {Markup.Escape(outcome.Title)}[/]\n[#FAF6F0]{Markup.Escape(outcome.Message)}[/]";
        if (outcome.BusyReport is { IsBusy: true })
        {
            var signals = string.Join("\n", outcome.BusyReport.Signals.Select(s =>
                $"[#F59E0B]  • [[{Markup.Escape(s.Category)}]] {Markup.Escape(s.Description)}[/]"));
            body += $"\n{signals}";
        }

        var panel = new Panel(new Markup(body))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(color),
            Padding = new Padding(2, 0),
            Expand = true
        };
        AnsiConsole.Write(panel);
    }

    private static Panel BuildNetworkCard(ManagerStatusSnapshot snap)
    {
        var table = new Table()
            .Border(TableBorder.None)
            .HideHeaders()
            .Expand()
            .AddColumn(new TableColumn("K").Width(10).NoWrap())
            .AddColumn(new TableColumn("V"));

        var vpnValue = snap.Safety.Network.ActiveVpnAdapters.Count > 0
            ? $"[#6EE7B7]● {Markup.Escape(string.Join(", ", snap.Safety.Network.ActiveVpnAdapters.Select(a => a.Name)))}[/]"
            : snap.Safety.Network.SystemProxy.IsEnabled
                ? $"[#F59E0B]● Proxy ({Markup.Escape(snap.Safety.Network.SystemProxy.Source)})[/]"
                : "[#F87171]● Disconnected[/]";
        table.AddRow("[grey62]VPN[/]", vpnValue);

        var country = snap.Safety.CountryCode is null
            ? "[#F87171]Unknown[/]"
            : snap.Safety.Verdict == SafetyVerdict.Blocked
                ? $"[#F87171]{Markup.Escape(snap.Safety.CountryCode)} — {Markup.Escape(snap.Safety.CountryName ?? "Restricted")}[/]"
                : $"[#6EE7B7]{Markup.Escape(snap.Safety.CountryCode)} • {Markup.Escape(snap.Safety.CountryName ?? "-")}[/]";
        table.AddRow("[grey62]Country[/]", country);

        var fallbackCount = snap.Safety.Probes.Count(p => p.Success && p.ProviderName != "ipcheck.ing");
        var provider = snap.Safety.UsedFallback
            ? $"Fallback {fallbackCount}/3"
            : Markup.Escape(snap.Safety.PrimaryProvider ?? "ipcheck.ing");
        table.AddRow("[grey62]IP[/]", $"[#D97757]{Markup.Escape(snap.Safety.PublicIpv4 ?? "—")}[/] [grey54]({provider})[/]");

        var ipv6 = snap.Safety.Ipv6Check.Status switch
        {
            Ipv6LeakStatus.NoLeak => "[#6EE7B7]● No Leak[/]",
            Ipv6LeakStatus.SafeRouted => $"[#6EE7B7]● Safe ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            Ipv6LeakStatus.BlockedLeak => $"[#F87171]● LEAK ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            Ipv6LeakStatus.CountryMismatch => $"[#F87171]● MISMATCH ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            _ => $"[#F59E0B]● {Markup.Escape(snap.Safety.Ipv6Check.Status.ToString())}[/]"
        };
        table.AddRow("[grey62]IPv6[/]", ipv6);

        return new Panel(table)
        {
            Header = new PanelHeader(" [bold #D97757]NETWORK & GEO-IP[/] "),
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(WarmStone),
            Padding = new Padding(1, 0),
            Expand = true
        };
    }

    private static Panel BuildClaudeCard(ManagerStatusSnapshot snap)
    {
        var table = new Table()
            .Border(TableBorder.None)
            .HideHeaders()
            .Expand()
            .AddColumn(new TableColumn("K").Width(10).NoWrap())
            .AddColumn(new TableColumn("V"));

        var procValue = snap.Runtime.RunningProcesses.Count == 0
            ? "[#D97757]● 0 processes[/]"
            : $"[#F59E0B]● {snap.Runtime.RunningProcesses.Count} running[/] [grey54]({Markup.Escape(string.Join(", ", snap.Runtime.RunningProcesses.Select(p => p.Name).Distinct().Take(3)))})[/]";
        table.AddRow("[grey62]Processes[/]", procValue);

        if (snap.Runtime.BackgroundServices.Count == 0)
        {
            table.AddRow("[grey62]Service[/]", snap.Runtime.HasNamedPipeActive
                ? @"[#F59E0B]● Pipe active[/]"
                : "[#6EE7B7]● None active[/]");
            table.AddRow("[grey62]Startup[/]", "[#6EE7B7]● Clean[/]");
        }
        else
        {
            var svc = snap.Runtime.BackgroundServices[0];
            var svcColor = svc.IsRunning ? "#F59E0B" : "#6EE7B7";
            table.AddRow("[grey62]Service[/]", $"[{svcColor}]● {Markup.Escape(svc.Name)}: {Markup.Escape(svc.Status)}[/]");
            table.AddRow("[grey62]Startup[/]", svc.IsAutoStart
                ? "[#F59E0B]● Auto-Start on Boot (!)[/]"
                : $"[#6EE7B7]● {Markup.Escape(svc.StartupMode)}[/]");
        }

        var jobValue = snap.Activity is null
            ? "[#6EE7B7]● Idle[/]"
            : snap.Activity.IsBusy
                ? $"[#F59E0B]● Busy ({snap.Activity.Signals.Count} signal)[/]"
                : "[#6EE7B7]● Idle — safe to close[/]";
        table.AddRow("[grey62]Work[/]", jobValue);

        return new Panel(table)
        {
            Header = new PanelHeader(" [bold #D97757]CLAUDE & GUARD[/] "),
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(WarmStone),
            Padding = new Padding(1, 0),
            Expand = true
        };
    }
}
