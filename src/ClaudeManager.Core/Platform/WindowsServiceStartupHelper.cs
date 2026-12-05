namespace ClaudeManager.Core.Platform;

/// <summary>
/// Resolves Windows service startup state and selects the right hardening command
/// for MSIX packaged services (where AppXSvc blocks sc.exe config with ERROR_ACCESS_DENIED = 5).
/// </summary>
public static class WindowsServiceStartupHelper
{
    public static (bool IsAutoStart, string Label) ResolveStartupState(bool scmIsAuto, int? registryStartValue)
    {
        if (registryStartValue is null)
        {
            return (scmIsAuto, scmIsAuto ? "Automatic" : "Manual");
        }

        return registryStartValue.Value switch
        {
            0 => (true, "Boot"),
            1 => (true, "System"),
            2 => (true, "Automatic"),
            3 => scmIsAuto ? (false, "Manual (Pending Reboot)") : (false, "Manual"),
            4 => scmIsAuto ? (false, "Disabled (Pending Reboot)") : (false, "Disabled"),
            _ => (scmIsAuto, scmIsAuto ? "Automatic" : "Manual")
        };
    }

    public static (string Executable, string Arguments) BuildHardenCommand(string serviceName, bool isPackagedService) =>
        isPackagedService
            ? ("reg.exe", $@"add ""HKLM\SYSTEM\CurrentControlSet\Services\{serviceName}"" /v Start /t REG_DWORD /d 3 /f")
            : ("sc.exe", $"config {serviceName} start= demand");
}
