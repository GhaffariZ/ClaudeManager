namespace ClaudeManager.Core.Models;

public enum OsKind
{
    Windows,
    MacOS,
    Linux
}

public enum Ipv6LeakStatus
{
    NotChecked,
    NoLeak,
    SafeRouted,
    BlockedLeak,
    CountryMismatch,
    Error
}

public enum SafetyVerdict
{
    Safe,
    SafeWithWarnings,
    Blocked
}

public enum BusyAction
{
    WaitAndRecheck,
    ForceClose,
    Cancel
}

public enum OverallSafetyState
{
    SafeForVpnOff,
    SafeToOpen,
    RunningProtected,
    BlockedToOpen,
    UnsafeExposeRisk
}

public sealed record GeoProbeResult(
    string ProviderName,
    bool Success,
    string? IpAddress,
    int IpVersion,
    string? CountryCode,
    string? CountryName,
    string? AsnOrg,
    string? Error);

public sealed record Ipv6CheckResult(
    Ipv6LeakStatus Status,
    string? IpAddress,
    string? CountryCode,
    string? Detail);

public sealed record GeoCheckBatch(
    IReadOnlyList<GeoProbeResult> Probes,
    bool UsedFallback,
    string? PrimaryError,
    Ipv6CheckResult Ipv6Check);

public sealed record VpnAdapterInfo(
    string Name,
    string Description,
    string InterfaceType,
    bool IsTunnelOrVpn,
    IReadOnlyList<string> UnicastIps);

public sealed record ProxyInfo(
    bool IsEnabled,
    string? ProxyServer,
    string? AutoConfigUrl,
    string Source);

public sealed record NetworkSnapshot(
    IReadOnlyList<VpnAdapterInfo> ActiveVpnAdapters,
    IReadOnlyList<VpnAdapterInfo> OtherAdapters,
    ProxyInfo SystemProxy,
    bool HasActiveVpnOrProxy,
    bool IsProxyOnlyMode);

public sealed record SafetyCheckReport(
    SafetyVerdict Verdict,
    string Summary,
    string? PrimaryProvider,
    bool UsedFallback,
    string? PublicIpv4,
    string? CountryCode,
    string? CountryName,
    NetworkSnapshot Network,
    IReadOnlyList<GeoProbeResult> Probes,
    Ipv6CheckResult Ipv6Check,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> BlockReasons);

public sealed record ClaudeProcessInfo(
    int Pid,
    int ParentPid,
    string Name,
    string? ExecutablePath,
    bool IsMainUi,
    bool IsChildHelper,
    double CpuPercentSample,
    long IoBytesDelta);

public sealed record BackgroundServiceInfo(
    string Name,
    string DisplayName,
    string Status,
    string StartupMode,
    bool IsRunning,
    bool IsAutoStart);

public sealed record ClaudeInstallationInfo(
    bool IsInstalled,
    OsKind Os,
    string LaunchTarget,
    string DataDirectory,
    string LogsDirectory,
    string? Detail);

public sealed record ClaudeRuntimeSnapshot(
    ClaudeInstallationInfo Installation,
    IReadOnlyList<ClaudeProcessInfo> RunningProcesses,
    IReadOnlyList<BackgroundServiceInfo> BackgroundServices,
    bool HasNamedPipeActive,
    bool IsAnythingRunning,
    bool HasAutoStartRisk);

public sealed record BusySignal(
    string Category,
    string Severity,
    string Description);

public sealed record ActivityReport(
    bool IsBusy,
    string Summary,
    IReadOnlyList<BusySignal> Signals,
    DateTimeOffset CheckedAtUtc);

public sealed record ManagerStatusSnapshot(
    OsKind Os,
    OverallSafetyState OverallState,
    string Headline,
    string Guidance,
    SafetyCheckReport Safety,
    ClaudeRuntimeSnapshot Runtime,
    ActivityReport? Activity,
    DateTimeOffset CapturedAtUtc);

public sealed record OperationOutcome(
    bool Success,
    int ExitCode,
    string Title,
    string Message,
    ManagerStatusSnapshot? Status = null,
    ActivityReport? BusyReport = null);
