using ClaudeManager.Core.Models;
using Spectre.Console;

namespace ClaudeManager.Ui;

/// <summary>
/// Renders Claude-inspired warm terracotta/charcoal status dashboards, action panels, and busy alerts.
/// </summary>
internal static class StatusRenderer
{
    public static readonly Color Terracotta = new(217, 119, 87);
    public static readonly Color WarmStone = new(68, 62, 57);
    public static readonly Color SageSafe = new(110, 231, 183);
    public static readonly Color WarmAmber = new(245, 158, 11);
    public static readonly Color CoralDanger = new(248, 113, 113);

    public static void RenderBanner()
    {
        var rule = new Rule("[bold #D97757]✳ ClaudeManager[/] [grey62]v1.2.0 • Claude Desktop VPN & Teardown Guard[/]")
        {
            Justification = Justify.Left,
            Style = new Style(WarmStone)
        };
        AnsiConsole.Write(rule);
        AnsiConsole.WriteLine();
    }

    public static void RenderStatus(ManagerStatusSnapshot snap)
    {
        var (borderColor, badgeColor, icon) = snap.OverallState switch
        {
            OverallSafetyState.RunningProtected => (SageSafe, "#6EE7B7", "SHIELD ON"),
            OverallSafetyState.SafeToOpen => (SageSafe, "#6EE7B7", "READY"),
            OverallSafetyState.SafeForVpnOff => (Terracotta, "#D97757", "ALL STOPPED"),
            OverallSafetyState.BlockedToOpen => (WarmAmber, "#F59E0B", "BLOCKED"),
            OverallSafetyState.UnsafeExposeRisk => (CoralDanger, "#F87171", "DANGER"),
            _ => (WarmStone, "grey70", "STATUS")
        };

        if (snap.Safety.Verdict == SafetyVerdict.SafeWithWarnings &&
            snap.OverallState is OverallSafetyState.SafeToOpen or OverallSafetyState.RunningProtected)
        {
            borderColor = WarmAmber;
            badgeColor = "#F59E0B";
        }

        var hero = new Panel(
            new Markup($"[bold {badgeColor}][[{icon}]] {Markup.Escape(snap.Headline)}[/]\n[#FAF6F0]{Markup.Escape(snap.Guidance)}[/]"))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = new Style(borderColor),
            Padding = new Padding(2, 1),
            Expand = true
        };
        AnsiConsole.Write(hero);

        var grid = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(WarmStone)
            .Expand()
            .AddColumn(new TableColumn("[bold #D97757]Check[/]").NoWrap())
            .AddColumn(new TableColumn("[bold #FAF6F0]Current State[/]"));

        var vpnText = snap.Safety.Network.ActiveVpnAdapters.Count > 0
            ? $"[#6EE7B7]{Markup.Escape(string.Join(", ", snap.Safety.Network.ActiveVpnAdapters.Select(a => a.Name)))}[/]"
            : snap.Safety.Network.SystemProxy.IsEnabled
                ? $"[#F59E0B]Proxy Only ({Markup.Escape(snap.Safety.Network.SystemProxy.Source)})[/]"
                : "[#F87171]No Active VPN or Proxy[/]";
        grid.AddRow("[bold #FAF6F0]VPN / Proxy[/]", vpnText);

        var countryDisplay = snap.Safety.CountryCode is null
            ? "[#F87171]Unknown[/]"
            : snap.Safety.Verdict == SafetyVerdict.Blocked
                ? $"[#F87171]{Markup.Escape(snap.Safety.CountryCode)} — {Markup.Escape(snap.Safety.CountryName ?? "Restricted")}[/]"
                : $"[#6EE7B7]{Markup.Escape(snap.Safety.CountryCode)} • {Markup.Escape(snap.Safety.CountryName ?? "-")}[/]";

        var providerTag = snap.Safety.UsedFallback
            ? $"[#F59E0B]Fallback ({Markup.Escape(snap.Safety.PrimaryProvider ?? "Failed")})[/]"
            : $"[grey62]{Markup.Escape(snap.Safety.PrimaryProvider ?? "ipcheck.ing")}[/]";

        grid.AddRow(
            "[bold #FAF6F0]Public IP & Geo[/]",
            $"{countryDisplay}  [#D97757]{Markup.Escape(snap.Safety.PublicIpv4 ?? "Unavailable")}[/]  [grey62]via[/] {providerTag}");

        var v6Markup = snap.Safety.Ipv6Check.Status switch
        {
            Ipv6LeakStatus.NoLeak => "[#6EE7B7]No Leak[/] [grey62](No public IPv6 route)[/]",
            Ipv6LeakStatus.SafeRouted => $"[#6EE7B7]Safe ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            Ipv6LeakStatus.BlockedLeak => $"[#F87171]LEAK DETECTED ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            Ipv6LeakStatus.CountryMismatch => $"[#F87171]COUNTRY MISMATCH ({Markup.Escape(snap.Safety.Ipv6Check.CountryCode ?? "?")})[/]",
            _ => $"[#F59E0B]{Markup.Escape(snap.Safety.Ipv6Check.Status.ToString())}[/]"
        };
        grid.AddRow("[bold #FAF6F0]IPv6 Leak Check[/]", v6Markup);

        var procText = snap.Runtime.RunningProcesses.Count == 0
            ? "[#D97757]0 processes running[/]"
            : $"[#F59E0B]{snap.Runtime.RunningProcesses.Count} running[/] [grey62]({Markup.Escape(string.Join(", ", snap.Runtime.RunningProcesses.Select(p => p.Name).Distinct().Take(4)))})[/]";
        grid.AddRow("[bold #FAF6F0]Claude Processes[/]", procText);

        if (snap.Runtime.BackgroundServices.Count == 0)
        {
            grid.AddRow("[bold #FAF6F0]Background Svc[/]", snap.Runtime.HasNamedPipeActive
                ? @"[#F59E0B]Named pipe \\.\pipe\cowork-vm-service active[/]"
                : "[#D97757]None active[/]");
        }
        else
        {
            var svcLines = snap.Runtime.BackgroundServices.Select(s =>
            {
                var statusColor = s.IsRunning ? "#F59E0B" : "#D97757";
                var autoNote = s.IsAutoStart ? " [#F59E0B](Auto-Starts on Boot!)[/]" : " [grey62](Manual)[/]";
                return $"[{statusColor}]{Markup.Escape(s.Name)} = {Markup.Escape(s.Status)}[/]{autoNote}";
            });
            grid.AddRow("[bold #FAF6F0]Background Svc[/]", string.Join("\n", svcLines));
        }

        if (snap.Activity is not null)
        {
            var actMarkup = snap.Activity.IsBusy
                ? $"[#F59E0B]BUSY — {Markup.Escape(snap.Activity.Summary)}[/]"
                : "[#6EE7B7]Idle — safe to close[/]";
            grid.AddRow("[bold #FAF6F0]Active Work[/]", actMarkup);
        }

        AnsiConsole.Write(grid);

        if (snap.Safety.BlockReasons.Count > 0 || snap.Safety.Warnings.Count > 0)
        {
            var lines = new List<string>();
            lines.AddRange(snap.Safety.BlockReasons.Select(b => $"[#F87171]• BLOCKED: {Markup.Escape(b)}[/]"));
            lines.AddRange(snap.Safety.Warnings.Select(w => $"[#F59E0B]• WARNING: {Markup.Escape(w)}[/]"));

            var warnPanel = new Panel(new Markup(string.Join("\n", lines)))
            {
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(snap.Safety.BlockReasons.Count > 0 ? CoralDanger : WarmAmber),
                Expand = true
            };
            AnsiConsole.Write(warnPanel);
        }

        AnsiConsole.WriteLine();
    }

    public static void RenderOutcome(OperationOutcome outcome)
    {
        var color = outcome.Success ? SageSafe : (outcome.ExitCode == 2 ? WarmAmber : CoralDanger);
        var tagColor = outcome.Success ? "#6EE7B7" : (outcome.ExitCode == 2 ? "#F59E0B" : "#F87171");

        var body = $"[bold {tagColor}]{Markup.Escape(outcome.Title)}[/]\n[#FAF6F0]{Markup.Escape(outcome.Message)}[/]";
        if (outcome.BusyReport is { IsBusy: true })
        {
            var signals = string.Join("\n", outcome.BusyReport.Signals.Select(s => $"[#F59E0B]  • [[{Markup.Escape(s.Category)}]] {Markup.Escape(s.Description)}[/]"));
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
