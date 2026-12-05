using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.ServiceProcess;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using Microsoft.Win32;

namespace ClaudeManager.Core.Platform;

[SupportedOSPlatform("windows")]
public sealed class WindowsPlatformAdapter : IPlatformAdapter
{
    private const uint WmClose = 0x0010;
    private const uint Th32csSnapProcess = 0x00000002;
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidAll = 5;
    private const uint MibTcpStateEstab = 5;

    private static readonly string[] DirectProcessNames =
    [
        "claude", "cowork-svc", "chrome-native-host",
        "claude-ssh-broker", "claude-ssh-proxy", "claude-ssh-askpass",
        "claude-make-data-folder", "github-mcp-server"
    ];

    public OsKind Os => OsKind.Windows;

    public Task<NetworkSnapshot> InspectNetworkAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var raw = NetworkClassifier.EnumerateSystemAdapters();
        var proxy = ReadWindowsProxy();
        var snapshot = NetworkClassifier.BuildSnapshot(raw, proxy, config.NetworkPolicy);
        return Task.FromResult(snapshot);
    }

    public Task<ClaudeInstallationInfo> LocateClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var pfn = DiscoverPackageFamilyName() ?? config.ClaudePolicy.WindowsPackageFamilyName;
        var aumid = $"{pfn}!Claude";

        var aliasExe = Path.Combine(localApp, "Microsoft", "WindowsApps", "claude-desktop.exe");
        var squirrelExe = Path.Combine(localApp, "AnthropicClaude", "claude.exe");
        var appDataClaude = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude");

        var dataDir = ResolveDataDir(localApp, appDataClaude, pfn);
        var logsDir = Directory.Exists(Path.Combine(localApp, "Claude", "Logs"))
            ? Path.Combine(localApp, "Claude", "Logs")
            : Path.Combine(dataDir, "logs");

        var hasAppx = HasClaudePackageInRegistry() || File.Exists(aliasExe);
        if (hasAppx)
        {
            return Task.FromResult(new ClaudeInstallationInfo(
                IsInstalled: true,
                Os: OsKind.Windows,
                LaunchTarget: $"shell:AppsFolder\\{aumid}",
                DataDirectory: dataDir,
                LogsDirectory: logsDir,
                Detail: $"MSIX ({pfn})"));
        }

        if (File.Exists(squirrelExe))
        {
            return Task.FromResult(new ClaudeInstallationInfo(
                IsInstalled: true,
                Os: OsKind.Windows,
                LaunchTarget: squirrelExe,
                DataDirectory: dataDir,
                LogsDirectory: logsDir,
                Detail: "Standalone EXE"));
        }

        return Task.FromResult(new ClaudeInstallationInfo(
            IsInstalled: false,
            Os: OsKind.Windows,
            LaunchTarget: $"shell:AppsFolder\\{aumid}",
            DataDirectory: dataDir,
            LogsDirectory: logsDir,
            Detail: "Claude Desktop installation not detected"));
    }

    public async Task<ClaudeRuntimeSnapshot> InspectRuntimeAsync(
        AppConfig config,
        bool sampleActivity,
        CancellationToken cancellationToken)
    {
        var install = await LocateClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        var processes = await CollectClaudeProcessesAsync(sampleActivity, cancellationToken).ConfigureAwait(false);
        var services = InspectServices();
        var pipeActive = IsCoworkPipeActive();

        var anythingRunning = processes.Count > 0 || services.Any(s => s.IsRunning) || pipeActive;
        var autoStartRisk = services.Any(s => s.IsAutoStart);

        return new ClaudeRuntimeSnapshot(install, processes, services, pipeActive, anythingRunning, autoStartRisk);
    }

    public async Task<ActivityReport> InspectActiveJobsAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var runtime = await InspectRuntimeAsync(config, sampleActivity: true, cancellationToken).ConfigureAwait(false);
        var tcpPids = GetEstablishedTcpPids();
        return ActivityEvaluationHelper.Evaluate(
            runtime,
            tcpPids,
            config.ClaudePolicy.ActivityFreshnessSeconds,
            DateTimeOffset.UtcNow);
    }

    public async Task<OperationOutcome> LaunchClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var install = await LocateClaudeAsync(config, cancellationToken).ConfigureAwait(false);
        if (!install.IsInstalled)
        {
            return new OperationOutcome(false, 3, "Claude Not Found", install.Detail ?? "Claude Desktop is not installed.");
        }

        try
        {
            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var aliasExe = Path.Combine(localApp, "Microsoft", "WindowsApps", "claude-desktop.exe");

            if (install.LaunchTarget.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase))
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = install.LaunchTarget,
                    UseShellExecute = true
                });
            }
            else if (File.Exists(aliasExe))
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = aliasExe,
                    UseShellExecute = true
                });
            }
            else
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = install.LaunchTarget,
                    UseShellExecute = true
                });
            }

            // Briefly confirm claude.exe appears
            for (var i = 0; i < 12; i++)
            {
                await Task.Delay(350, cancellationToken).ConfigureAwait(false);
                var procs = await CollectClaudeProcessesAsync(sampleActivity: false, cancellationToken).ConfigureAwait(false);
                if (procs.Any(x => x.IsMainUi))
                {
                    return new OperationOutcome(true, 0, "Claude Launched Safely", $"Launched via {install.Detail}.");
                }
            }

            return new OperationOutcome(true, 0, "Claude Launch Requested", $"Triggered {install.Detail}; window initializing.");
        }
        catch (Exception ex)
        {
            return new OperationOutcome(false, 3, "Launch Failed", $"Could not start Claude Desktop: {ex.Message}");
        }
    }

    public async Task<OperationOutcome> ShutdownClaudeAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var initial = await CollectClaudeProcessesAsync(sampleActivity: false, cancellationToken).ConfigureAwait(false);
        var mainPids = initial.Where(p => p.IsMainUi).Select(p => p.Pid).ToHashSet();

        // 1. Graceful WM_CLOSE to main windows
        if (mainPids.Count > 0)
        {
            CloseWindowsForPids(mainPids);
            var deadline = DateTime.UtcNow.AddSeconds(config.ClaudePolicy.GracefulWaitSeconds);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(300, cancellationToken).ConfigureAwait(false);
                var current = await CollectClaudeProcessesAsync(sampleActivity: false, cancellationToken).ConfigureAwait(false);
                if (!current.Any(p => p.IsMainUi)) break;
            }
        }

        // 2. Force-kill any lingering Claude or child helper processes (except cowork-svc which is stopped cleanly via SCM)
        var remaining = await CollectClaudeProcessesAsync(sampleActivity: false, cancellationToken).ConfigureAwait(false);
        foreach (var proc in remaining.Where(p => !p.Name.Equals("cowork-svc", StringComparison.OrdinalIgnoreCase)).OrderByDescending(p => p.IsChildHelper))
        {
            try
            {
                using var p = Process.GetProcessById(proc.Pid);
                if (!p.HasExited)
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(1500);
                }
            }
            catch
            {
                // Process may have exited concurrently
            }
        }

        // 3. Stop CoworkVMService cleanly via ServiceController
        try
        {
            using var sc = new ServiceController("CoworkVMService");
            if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
            {
                sc.Stop();
            }

            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
        }
        catch (InvalidOperationException)
        {
            // Service not installed
        }
        catch (Exception ex)
        {
            // Fallback check in verification below
            Debug.WriteLine($"CoworkVMService stop note: {ex.Message}");
        }

        // 4. Post-teardown verification loop
        var verifyDeadline = DateTime.UtcNow.AddSeconds(config.ClaudePolicy.VerifyCleanWaitSeconds);
        ClaudeRuntimeSnapshot? finalState = null;
        while (DateTime.UtcNow <= verifyDeadline)
        {
            finalState = await InspectRuntimeAsync(config, sampleActivity: false, cancellationToken).ConfigureAwait(false);
            if (!finalState.IsAnythingRunning)
            {
                return new OperationOutcome(
                    true,
                    0,
                    "SAFE TO TURN OFF VPN",
                    "Verified: 0 Claude processes running, CoworkVMService is Stopped, and named pipe is closed.");
            }

            await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        }

        var blockers = new List<string>();
        if (finalState?.RunningProcesses.Count > 0)
        {
            blockers.Add("Processes still running: " + string.Join(", ", finalState.RunningProcesses.Select(p => $"{p.Name}({p.Pid})")));
        }
        if (finalState?.BackgroundServices.Any(s => s.IsRunning) == true)
        {
            blockers.Add("Service still running: CoworkVMService");
        }
        if (finalState?.HasNamedPipeActive == true)
        {
            blockers.Add(@"Named pipe still open: \\.\pipe\cowork-vm-service");
        }

        return new OperationOutcome(
            false,
            3,
            "DO NOT TURN OFF VPN YET",
            string.Join(" | ", blockers));
    }

    public async Task<OperationOutcome> HardenStartupAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var services = InspectServices();
        var cowork = services.FirstOrDefault(s => s.Name.Equals("CoworkVMService", StringComparison.OrdinalIgnoreCase));
        if (cowork is null)
        {
            return new OperationOutcome(true, 0, "No Background Service Found", "CoworkVMService is not registered on this PC.");
        }

        if (!cowork.IsAutoStart)
        {
            return new OperationOutcome(true, 0, "Already Hardened", "CoworkVMService is already set to Manual/Disabled startup.");
        }

        var isPackaged = IsPackagedService("CoworkVMService");
        var (exe, args) = WindowsServiceStartupHelper.BuildHardenCommand("CoworkVMService", isPackaged);

        try
        {
            var exitCode = await RunElevatedAsync(exe, args, cancellationToken).ConfigureAwait(false);
            if (exitCode == 5 && exe.Equals("sc.exe", StringComparison.OrdinalIgnoreCase))
            {
                var fallback = WindowsServiceStartupHelper.BuildHardenCommand("CoworkVMService", isPackagedService: true);
                exe = fallback.Executable;
                args = fallback.Arguments;
                exitCode = await RunElevatedAsync(exe, args, cancellationToken).ConfigureAwait(false);
            }

            if (exitCode != 0)
            {
                return new OperationOutcome(false, 3, "Hardening Failed", $"{exe} exited with code {exitCode}.");
            }

            var updatedStart = ReadServiceStartFromRegistry("CoworkVMService");
            if (updatedStart == 3)
            {
                return new OperationOutcome(
                    true,
                    0,
                    "Boot Startup Hardened",
                    isPackaged
                        ? "CoworkVMService set to Manual (Start=3) via Registry. Auto-start at Windows boot is disabled (takes full effect after reboot)."
                        : "CoworkVMService changed to Manual (demand) startup. It will no longer start on boot before your VPN.");
            }

            return new OperationOutcome(false, 3, "Hardening Verification Failed",
                $"Command completed, but Registry Start is still {updatedStart?.ToString() ?? "unreadable"}.");
        }
        catch (Exception ex)
        {
            return new OperationOutcome(false, 3, "Elevation Required", $"UAC prompt failed or cancelled: {ex.Message}");
        }
    }

    private static async Task<int> RunElevatedAsync(string fileName, string arguments, CancellationToken ct)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        });
        if (proc is null)
        {
            return -1;
        }

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        return proc.ExitCode;
    }

    private static ProxyInfo ReadWindowsProxy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key is not null)
            {
                var enabled = Convert.ToInt32(key.GetValue("ProxyEnable", 0)) == 1;
                var server = key.GetValue("ProxyServer") as string;
                var pac = key.GetValue("AutoConfigURL") as string;
                if ((enabled && !string.IsNullOrWhiteSpace(server)) || !string.IsNullOrWhiteSpace(pac))
                {
                    return new ProxyInfo(true, enabled ? server : null, pac, "Windows HKCU Proxy");
                }
            }
        }
        catch
        {
            // Fall through to env vars
        }

        return NetworkClassifier.ReadEnvironmentProxy();
    }

    private static string ResolveDataDir(string localApp, string roamingClaude, string pfn)
    {
        var suffix = pfn.Replace("Claude_", "claude_", StringComparison.OrdinalIgnoreCase);
        var msixData = Path.Combine(localApp, "Claude-Data", suffix);
        if (Directory.Exists(msixData)) return msixData;

        var fallbackData = Path.Combine(localApp, "Claude-Data");
        if (Directory.Exists(fallbackData))
        {
            var first = Directory.GetDirectories(fallbackData, "claude_*").FirstOrDefault();
            if (first is not null) return first;
        }

        return roamingClaude;
    }

    private static string? DiscoverPackageFamilyName()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            if (key is null) return null;
            foreach (var sub in key.GetSubKeyNames())
            {
                if (!sub.StartsWith("Claude_", StringComparison.OrdinalIgnoreCase)) continue;
                var idx = sub.LastIndexOf('_');
                if (idx > 0)
                {
                    var suffix = sub[(idx + 1)..];
                    return $"Claude_{suffix}";
                }
            }
        }
        catch
        {
            // Fallback to config default
        }
        return null;
    }

    private static bool HasClaudePackageInRegistry() => DiscoverPackageFamilyName() is not null;

    private static IReadOnlyList<BackgroundServiceInfo> InspectServices()
    {
        var list = new List<BackgroundServiceInfo>();
        try
        {
            using var sc = new ServiceController("CoworkVMService");
            var status = sc.Status.ToString();
            var regStart = ReadServiceStartFromRegistry("CoworkVMService");
            var (isAuto, startMode) = WindowsServiceStartupHelper.ResolveStartupState(
                sc.StartType == ServiceStartMode.Automatic,
                regStart);

            list.Add(new BackgroundServiceInfo(
                Name: "CoworkVMService",
                DisplayName: sc.DisplayName,
                Status: status,
                StartupMode: startMode,
                IsRunning: sc.Status != ServiceControllerStatus.Stopped,
                IsAutoStart: isAuto));
        }
        catch
        {
            // Service not present
        }
        return list;
    }

    private static int? ReadServiceStartFromRegistry(string serviceName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            var val = key?.GetValue("Start");
            return val is null ? null : Convert.ToInt32(val);
        }
        catch
        {
            return null;
        }
    }

    private static bool IsPackagedService(string serviceName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            if (key is null) return false;
            if (key.GetValue("PackageFullName") is string pfn && !string.IsNullOrWhiteSpace(pfn)) return true;
            var typeVal = key.GetValue("Type");
            if (typeVal is not null && (Convert.ToInt32(typeVal) & 0x200) != 0) return true;
        }
        catch
        {
            // Assume non-packaged if unreadable
        }
        return false;
    }

    private static bool IsCoworkPipeActive()
    {
        try
        {
            return Directory.EnumerateFiles(@"\\.\pipe\", "cowork-vm-service").Any();
        }
        catch
        {
            return false;
        }
    }

    private static async Task<IReadOnlyList<ClaudeProcessInfo>> CollectClaudeProcessesAsync(bool sampleActivity, CancellationToken ct)
    {
        var snapshot = SnapshotWin32Processes();
        var parentLookup = snapshot.ToDictionary(x => x.Pid, x => x.ParentPid);
        var matched = new Dictionary<int, (string Name, string? ExePath, bool IsMain, bool IsChild)>();

        foreach (var entry in snapshot)
        {
            var exePath = TryGetProcessPath(entry.Pid);
            var cleanName = Path.GetFileNameWithoutExtension(entry.Name);
            var isKnownName = DirectProcessNames.Contains(cleanName, StringComparer.OrdinalIgnoreCase);
            var isClaudePackageBinary = exePath is not null &&
                (exePath.Contains(@"\WindowsApps\Claude_", StringComparison.OrdinalIgnoreCase) ||
                 exePath.Contains(@"\AnthropicClaude\", StringComparison.OrdinalIgnoreCase));

            if (isKnownName || isClaudePackageBinary)
            {
                var isMain = cleanName.Equals("claude", StringComparison.OrdinalIgnoreCase);
                matched[entry.Pid] = (cleanName, exePath, isMain, !isMain);
            }
        }

        // Collect child/descendant processes (e.g. MCP servers, node/python/powershell tools)
        var added = true;
        while (added)
        {
            added = false;
            foreach (var entry in snapshot)
            {
                if (matched.ContainsKey(entry.Pid)) continue;
                if (matched.ContainsKey(entry.ParentPid))
                {
                    var cleanName = Path.GetFileNameWithoutExtension(entry.Name);
                    matched[entry.Pid] = (cleanName, TryGetProcessPath(entry.Pid), false, true);
                    added = true;
                }
            }
        }

        Dictionary<int, (double Cpu, long Io)>? samples = null;
        if (sampleActivity && matched.Count > 0)
        {
            samples = await ActivityEvaluationHelper.SampleCpuAndIoAsync(
                matched.Keys.ToArray(),
                ReadProcessIoBytes,
                ct).ConfigureAwait(false);
        }

        var results = new List<ClaudeProcessInfo>(matched.Count);
        foreach (var (pid, meta) in matched)
        {
            var ppid = parentLookup.GetValueOrDefault(pid, 0);
            var cpu = 0.0;
            var io = 0L;
            if (samples is not null && samples.TryGetValue(pid, out var s))
            {
                cpu = s.Cpu;
                io = s.Io;
            }
            results.Add(new ClaudeProcessInfo(pid, ppid, meta.Name, meta.ExePath, meta.IsMain, meta.IsChild, cpu, io));
        }

        return results.OrderByDescending(p => p.IsMainUi).ThenBy(p => p.Name).ToArray();
    }

    private static string? TryGetProcessPath(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static long ReadProcessIoBytes(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            if (GetProcessIoCounters(p.Handle, out var counters))
            {
                return (long)(counters.ReadTransferCount + counters.WriteTransferCount);
            }
        }
        catch
        {
            // Access denied or exited
        }
        return 0L;
    }

    private static void CloseWindowsForPids(HashSet<int> targetPids)
    {
        EnumWindows((hWnd, lParam) =>
        {
            _ = GetWindowThreadProcessId(hWnd, out var pid);
            if (targetPids.Contains((int)pid))
            {
                PostMessage(hWnd, WmClose, IntPtr.Zero, IntPtr.Zero);
            }
            return true;
        }, IntPtr.Zero);
    }

    private static IReadOnlySet<int> GetEstablishedTcpPids()
    {
        var pids = new HashSet<int>();
        CollectTcpTablePids(AfInet, isV6: false, pids);
        CollectTcpTablePids(AfInet6, isV6: true, pids);
        return pids;
    }

    private static void CollectTcpTablePids(int af, bool isV6, HashSet<int> dest)
    {
        var bufferSize = 0;
        _ = GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, false, af, TcpTableOwnerPidAll, 0);
        if (bufferSize <= 0) return;

        var buffer = Marshal.AllocHGlobal(bufferSize);
        try
        {
            if (GetExtendedTcpTable(buffer, ref bufferSize, false, af, TcpTableOwnerPidAll, 0) != 0) return;

            var count = Marshal.ReadInt32(buffer);
            var rowPtr = IntPtr.Add(buffer, 4);
            var rowSize = isV6 ? Marshal.SizeOf<MibTcp6RowOwnerPid>() : Marshal.SizeOf<MibTcpRowOwnerPid>();

            for (var i = 0; i < count; i++)
            {
                if (isV6)
                {
                    var row = Marshal.PtrToStructure<MibTcp6RowOwnerPid>(rowPtr);
                    if (row.State == MibTcpStateEstab) dest.Add((int)row.OwningPid);
                }
                else
                {
                    var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(rowPtr);
                    if (row.State == MibTcpStateEstab) dest.Add((int)row.OwningPid);
                }
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static List<(int Pid, int ParentPid, string Name)> SnapshotWin32Processes()
    {
        var list = new List<(int, int, string)>();
        var snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return list;

        try
        {
            var entry = new ProcessEntry32 { dwSize = (uint)Marshal.SizeOf<ProcessEntry32>() };
            if (!Process32FirstW(snapshot, ref entry)) return list;

            do
            {
                list.Add(((int)entry.th32ProcessID, (int)entry.th32ParentProcessID, entry.szExeFile));
            }
            while (Process32NextW(snapshot, ref entry));
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return list;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref ProcessEntry32 lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref ProcessEntry32 lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr hProcess, out IoCounters lpIoCounters);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        int tableClass,
        uint reserved);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcp6RowOwnerPid
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] LocalAddr;
        public uint LocalScopeId;
        public uint LocalPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] RemoteAddr;
        public uint RemoteScopeId;
        public uint RemotePort;
        public uint State;
        public uint OwningPid;
    }
}
