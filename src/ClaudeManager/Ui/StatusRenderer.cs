using ClaudeManager.Core.Models;
using Spectre.Console;

namespace ClaudeManager.Ui;

/// <summary>
/// Renders colored Spectre.Console status dashboards, action banners, and busy alerts.
/// </summary>
internal static class StatusRenderer
{
    public static void RenderBanner()
    {
        var rule = new Rule("[bold springgreen2]ClaudeManager[/] [grey]v1.1.0 • Safe Claude Desktop Guard[/]")
        {
            Justification = Justify.Left,
            Style = Style.Parse("grey35")
        };
        AnsiConsole.Write(rule);
        AnsiConsole.WriteLine();
    }

    public static void RenderStatus(ManagerStatusSnapshot snap)
    {
        var (borderColor, badgeColor, icon) = snap.OverallState switch
        {
            OverallSafetyState.RunningProtected => (Color.SpringGreen2, "springgreen2", "SHIELD ON"),
            OverallSafetyState.SafeToOpen => (Color.SpringGreen2, "springgreen2", "READY"),
            OverallSafetyState.SafeForVpnOff => (Color.DeepSkyBlue1, "deepskyblue1", "ALL STOPPED"),
            OverallSafetyState.BlockedToOpen => (Color.Orange1, "orange1", "BLOCKED"),
            OverallSafetyState.UnsafeExposeRisk => (Color.Red1, "red1", "DANGER"),
            _ => (Color.Grey, "grey", "STATUS")
        };

        if (snap.Safety.Verdict == SafetyVerdict.SafeWithWarnings &&
            snap.OverallState is OverallSafetyState.SafeToOpen or OverallSafetyState.RunningProtected)
        {
            borderColor = Color.Orange1;
            badgeColor = "orange1";
        }

        var hero = new Panel(
            new Markup($"[bold {badgeColor}][[{icon}]] {Markup.Escape(snap.Headline)}[/]\n[white]{Markup.Escape(snap.Guidance)}[/]"))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(borderColor),
            Padding = new Padding(2, 1),
            Expand = true
        };
        AnsiConsole.Write(hero);

        var grid = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey27)
            .Expand()
            .AddColumn(new TableColumn("[bold grey70]Check[/]").NoWrap())
            .AddColumn(new TableColumn("[bold grey70]Current State[/]"));

        // Network & Geo-IP
        var vpnText = snap.Safety.Network.ActiveVpnAdapters.Count > 0
            ? $"[springgreen2]{Markup.Escape(string.Join(", ", snap.Safety.Network.ActiveVpnAdapters.Select(a => a.Name)))}[/]"
            : snap.Safety.Network.SystemProxy.IsEnabled
                ? $"[orange1]Proxy Only ({Markup.Escape(snap.Safety.Network.SystemProxy.Source)})[/]"
                : "[red1]No Active VPN or Proxy[/]";
        grid.AddRow("[bold]VPN / Proxy[/]", vpnText);

        var countryDisplay = snap.Safety.CountryCode is null
            ? "[red1]Unknown[/]"
            : snap.Safety.Verdict == SafetyVerdict.Blocked
                ? $"[red1]{Markup.Escape(snap.Safety.CountryCode)} — {Markup.Escape(snap.Safety.CountryName ?? "Restricted")}[/]"
                : $"[springgreen2]{Markup.Escape(snap.Safety.CountryCode)} • {Markup.Escape(snap.Safety.CountryName ?? "-")}[/]";

        var providerTag = snap.Safety.UsedFallback
            ? $"[orange1]Fallback ({Markup.Escape(snap.Safety.PrimaryProvider ?? "Failed")})[/]"
            : $"[grey]{Markup.Escape(snap.Safety.PrimaryProvider ?? "ipcheck.ing")}[/]";

        grid.AddRow(
            "[bold]Public IP & Geo[/]",
            $"{countryDisplay}  [deepskyblue1]{Markup.Escape(snap.Safety.PublicIpv4 ?? "Unavailable")}[/]  [grey]via[/] {providerTag}");

        var v6Markup = snap.Safety.Ipv6Check.Status switch
        {
            Ipv6LeakStatus.NoLeak => "[springgreen2]No Leak[/] [grey](No public IPv6 route)[/]",
            Ipv6LeakStatus.SafeRouted => $"[springgreen2]Safe ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            Ipv6LeakStatus.BlockedLeak => $"[red1]LEAK DETECTED ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            Ipv6LeakStatus.CountryMismatch => $"[red1]COUNTRY MISMATCH ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            _ => $"[orange1]{Markup.Escape(snap.Safety.Ipv6Check.Status.ToString())}[/]"
        };
        grid.AddRow("[bold]IPv6 Leak Check[/]", v6Markup);

        // Claude processes
        var procText = snap.Runtime.RunningProcesses.Count == 0
            ? "[deepskyblue1]0 processes running[/]"
            : $"[orange1]{snap.Runtime.RunningProcesses.Count} running[/] [grey]({Markup.Escape(string.Join(", ", snap.Runtime.RunningProcesses.Select(p => p.Name).Distinct().Take(4)))})[/]";
        grid.AddRow("[bold]Claude Processes[/]", procText);

        // Background services & pipes
        if (snap.Runtime.BackgroundServices.Count == 0)
        {
            grid.AddRow("[bold]Background Svc[/]", snap.Runtime.HasNamedPipeActive
                ? @"[orange1]Named pipe \\.\pipe\cowork-vm-service active[/]"
                : "[deepskyblue1]None active[/]");
        }
        else
        {
            var svcLines = snap.Runtime.BackgroundServices.Select(s =>
            {
                var statusColor = s.IsRunning ? "orange1" : "deepskyblue1";
                var autoNote = s.IsAutoStart ? " [orange1](Auto-Starts on Boot!)[/]" : " [grey](Manual)[/]";
                return $"[{statusColor}]{Markup.Escape(s.Name)} = {Markup.Escape(s.Status)}[/]{autoNote}";
            });
            grid.AddRow("[bold]Background Svc[/]", string.Join("\n", svcLines));
        }

        // Active work
        if (snap.Activity is not null)
        {
            var actMarkup = snap.Activity.IsBusy
                ? $"[orange1]BUSY — {Markup.Escape(snap.Activity.Summary)}[/]"
                : "[springgreen2]Idle — safe to close[/]";
            grid.AddRow("[bold]Active Work[/]", actMarkup);
        }

        AnsiConsole.Write(grid);

        if (snap.Safety.BlockReasons.Count > 0 || snap.Safety.Warnings.Count > 0)
        {
            var lines = new List<string>();
            lines.AddRange(snap.Safety.BlockReasons.Select(b => $"[red1]• BLOCKED: {Markup.Escape(b)}[/]"));
            lines.AddRange(snap.Safety.Warnings.Select(w => $"[orange1]• WARNING: {Markup.Escape(w)}[/]"));

            var warnPanel = new Panel(new Markup(string.Join("\n", lines)))
            {
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(snap.Safety.BlockReasons.Count > 0 ? Color.Red1 : Color.Orange1),
                Expand = true
            };
            AnsiConsole.Write(warnPanel);
        }

        AnsiConsole.WriteLine();
    }

    public static void RenderOutcome(OperationOutcome outcome)
    {
        var color = outcome.Success ? Color.SpringGreen2 : (outcome.ExitCode == 2 ? Color.Orange1 : Color.Red1);
        var tagColor = outcome.Success ? "springgreen2" : (outcome.ExitCode == 2 ? "orange1" : "red1");

        var body = $"[bold {tagColor}]{Markup.Escape(outcome.Title)}[/]\n[white]{Markup.Escape(outcome.Message)}[/]";
        if (outcome.BusyReport is { IsBusy: true })
        {
            var signals = string.Join("\n", outcome.BusyReport.Signals.Select(s => $"[orange1]  • [{Markup.Escape(s.Category)}] {Markup.Escape(s.Description)}[/]"));
            body += $"\n{signals}";
        }

        var panel = new Panel(new Markup(body))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(color),
            Padding = new Padding(2, 1),
            Expand = true
        };
        AnsiConsole.Write(panel);
        AnsiConsole.WriteLine();
    }
}
