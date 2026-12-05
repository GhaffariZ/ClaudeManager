using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Platform;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class PlatformAdapterParsingTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"cm-act-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void ClassifyAdapters_IgnoresWslAndVmware_DetectsExpressVpnTunnel()
    {
        var cfg = AppConfig.CreateDefault();
        var raw = new[]
        {
            new RawAdapterInfo("vEthernet (WSL (Hyper-V firewall))", "Hyper-V Virtual Ethernet Adapter", "Ethernet", true, ["172.24.0.1"]),
            new RawAdapterInfo("VMware Network Adapter VMnet8", "VMware Virtual Ethernet Adapter", "Ethernet", true, ["192.168.180.1"]),
            new RawAdapterInfo("ExpressVPN", "ExpressVPN Tunnel", "Unknown", true, ["10.99.0.2"]),
            new RawAdapterInfo("Ethernet", "Killer E3100G 2.5 Gigabit Ethernet Controller", "Ethernet", true, ["192.168.1.10"])
        };

        var snap = NetworkClassifier.BuildSnapshot(raw, new ProxyInfo(false, null, null, "None"), cfg.NetworkPolicy);

        Assert.True(snap.HasActiveVpnOrProxy);
        Assert.False(snap.IsProxyOnlyMode);
        Assert.Single(snap.ActiveVpnAdapters);
        Assert.Equal("ExpressVPN", snap.ActiveVpnAdapters[0].Name);
    }

    [Fact]
    public void ClassifyAdapters_IgnoresNdisPacketFilterDriversOnEthernet()
    {
        var cfg = AppConfig.CreateDefault();
        var raw = new[]
        {
            new RawAdapterInfo("Ethernet-ExpressVPN Packet Filter Driver-0000", "ExpressVPN Packet Filter Driver", "Ethernet", true, []),
            new RawAdapterInfo("Ethernet-Npcap Packet Driver (NPCAP)-0000", "Npcap Packet Driver", "Ethernet", true, []),
            new RawAdapterInfo("ExpressVPN-WinpkFilter NDIS LightWeight Filter-0000", "WinpkFilter NDIS LightWeight Filter", "Ethernet", true, []),
            new RawAdapterInfo("Ethernet", "Killer E3100G", "Ethernet", true, ["192.168.1.10"])
        };

        var snap = NetworkClassifier.BuildSnapshot(raw, new ProxyInfo(false, null, null, "None"), cfg.NetworkPolicy);

        Assert.False(snap.HasActiveVpnOrProxy);
        Assert.Empty(snap.ActiveVpnAdapters);
    }

    [Fact]
    public void ParseMacOsScutilNwi_ExtractsOnlyActiveVpnTunnelInterfaces()
    {
        const string sample = """
        Network information

        IPv4 network interface information:
             en0 : flags      : 0x5 (IPv4,DNS)
                   address    : 192.168.1.25
                   reach      : 0x00000002 (Reachable)
             utun4 : flags    : 0x7 (IPv4,IPv6,DNS)
                   address    : 10.8.0.2
                   reach      : 0x00000003 (Reachable,Transient Connection)
        """;

        var active = PlatformParsers.ParseMacOsScutilNwiInterfaces(sample);

        Assert.Contains("utun4", active);
        Assert.DoesNotContain("en0", active);
    }

    [Fact]
    public void ParseMacOsScutilProxy_DetectsEnabledHttpOrSocksProxy()
    {
        const string sample = """
        <dictionary> {
          HTTPEnable : 0
          HTTPSEnable : 1
          HTTPSPort : 10809
          HTTPSProxy : 127.0.0.1
          SOCKSEnable : 1
          SOCKSPort : 10808
          SOCKSProxy : 127.0.0.1
        }
        """;

        var proxy = PlatformParsers.ParseMacOsScutilProxy(sample);

        Assert.True(proxy.IsEnabled);
        Assert.Contains("127.0.0.1:10809", proxy.ProxyServer);
    }

    [Fact]
    public void ParseLinuxProcNetTcp_ExtractsEstablishedSocketInodes()
    {
        const string procTcp = """
          sl  local_address rem_address   st tx_queue rx_queue tr tm->when retrnsmt   uid  timeout inode
           0: 0100007F:1F90 00000000:0000 0A 00000000:00000000 00:00000000 00000000  1000        0 12345 1 00000000 100 0 0 10 0
           1: 0A00020F:9E34 68121B68:01BB 01 00000000:00000000 00:00000000 00000000  1000        0 98765 1 00000000 20 4 30 10 -1
        """;

        var inodes = PlatformParsers.ParseLinuxEstablishedTcpInodes(procTcp);

        Assert.Single(inodes);
        Assert.Contains("98765", inodes);
    }

    [Fact]
    public void ActivityEvaluator_DetectsDownloadInDownloadsUnderWay()
    {
        var dataDir = Path.Combine(_tempDir, "Claude-Data");
        var dlDir = Path.Combine(dataDir, "downloads-under-way", "job-1");
        Directory.CreateDirectory(dlDir);
        File.WriteAllText(Path.Combine(dlDir, "part.tmp"), "busy");

        var logsDir = Path.Combine(_tempDir, "Logs");
        Directory.CreateDirectory(logsDir);

        var runtime = new ClaudeRuntimeSnapshot(
            new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", dataDir, logsDir, null),
            [new ClaudeProcessInfo(100, 1, "claude", null, true, false, 0.1, 0)],
            [],
            false,
            true,
            false);

        var report = ActivityEvaluationHelper.Evaluate(
            runtime,
            establishedTcpPids: new HashSet<int>(),
            freshnessSeconds: 8,
            nowUtc: DateTimeOffset.UtcNow);

        Assert.True(report.IsBusy);
        Assert.Contains(report.Signals, s => s.Category == "Download");
    }

    [Fact]
    public void ActivityEvaluator_ReturnsIdleWhenOnlyZeroCpuStdioMcpAndStaleLogsExist()
    {
        var dataDir = Path.Combine(_tempDir, "Claude-Data");
        Directory.CreateDirectory(Path.Combine(dataDir, "downloads-under-way"));
        var logsDir = Path.Combine(_tempDir, "Logs");
        Directory.CreateDirectory(logsDir);
        var logFile = Path.Combine(logsDir, "main.log");
        File.WriteAllText(logFile, "old log");
        File.SetLastWriteTimeUtc(logFile, DateTime.UtcNow.AddMinutes(-10));

        var runtime = new ClaudeRuntimeSnapshot(
            new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", dataDir, logsDir, null),
            [
                new ClaudeProcessInfo(100, 1, "claude", null, true, false, 0.2, 0),
                new ClaudeProcessInfo(101, 100, "github-mcp-server", null, false, true, 0.0, 0)
            ],
            [],
            false,
            true,
            false);

        var report = ActivityEvaluationHelper.Evaluate(
            runtime,
            establishedTcpPids: new HashSet<int>(),
            freshnessSeconds: 8,
            nowUtc: DateTimeOffset.UtcNow);

        Assert.False(report.IsBusy);
        Assert.Empty(report.Signals);
    }

    [Fact]
    public void ActivityEvaluator_IgnoresStaticLastSaveFolderMetadataAndEmptyDownloadDirs()
    {
        var dataDir = Path.Combine(_tempDir, "Claude-Data");
        var dlDir = Path.Combine(dataDir, "downloads-under-way");
        Directory.CreateDirectory(Path.Combine(dlDir, "66008"));
        var meta = Path.Combine(dlDir, "last-save-folder.json");
        File.WriteAllText(meta, """{"folder":"C:\\Downloads"}""");
        File.SetLastWriteTimeUtc(meta, DateTime.UtcNow.AddHours(-2));

        var logsDir = Path.Combine(_tempDir, "Logs");
        Directory.CreateDirectory(logsDir);

        var runtime = new ClaudeRuntimeSnapshot(
            new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", dataDir, logsDir, null),
            [],
            [],
            false,
            false,
            false);

        var report = ActivityEvaluationHelper.Evaluate(
            runtime,
            establishedTcpPids: new HashSet<int>(),
            freshnessSeconds: 8,
            nowUtc: DateTimeOffset.UtcNow);

        Assert.False(report.IsBusy);
        Assert.Empty(report.Signals);
    }

    [Fact]
    public void ActivityEvaluator_IgnoresRoutineMainLogWritesWhenIdle()
    {
        var dataDir = Path.Combine(_tempDir, "Claude-Data");
        Directory.CreateDirectory(dataDir);
        var logsDir = Path.Combine(_tempDir, "Logs");
        Directory.CreateDirectory(logsDir);
        File.WriteAllText(Path.Combine(logsDir, "main.log"), "[info] [updater] Host busy; deferring background update checks");

        var runtime = new ClaudeRuntimeSnapshot(
            new ClaudeInstallationInfo(true, OsKind.Windows, "Claude", dataDir, logsDir, null),
            [new ClaudeProcessInfo(100, 1, "claude", null, true, false, 0.2, 512)],
            [],
            false,
            true,
            false);

        var report = ActivityEvaluationHelper.Evaluate(
            runtime,
            establishedTcpPids: new HashSet<int>(),
            freshnessSeconds: 8,
            nowUtc: DateTimeOffset.UtcNow);

        Assert.False(report.IsBusy);
        Assert.Empty(report.Signals);
    }

    [Theory]
    [InlineData(2, true, "Automatic")]
    [InlineData(3, false, "Manual")]
    [InlineData(4, false, "Disabled")]
    public void ResolveServiceStartup_UsesRegistryStartValueWhenAvailable(int regStart, bool expectedAuto, string expectedPrefix)
    {
        var (isAuto, label) = WindowsServiceStartupHelper.ResolveStartupState(scmIsAuto: true, registryStartValue: regStart);

        Assert.Equal(expectedAuto, isAuto);
        Assert.StartsWith(expectedPrefix, label, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveServiceStartup_WhenRegistryUpdatedToManualBeforeReboot_DoesNotReportAutoStartRisk()
    {
        var (isAuto, label) = WindowsServiceStartupHelper.ResolveStartupState(scmIsAuto: true, registryStartValue: 3);

        Assert.False(isAuto);
        Assert.Contains("Reboot", label, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildHardenCommand_ForPackagedService_UsesRegistryInsteadOfScConfig()
    {
        var (exe, args) = WindowsServiceStartupHelper.BuildHardenCommand("CoworkVMService", isPackagedService: true);

        Assert.Equal("reg.exe", exe);
        Assert.Contains(@"HKLM\SYSTEM\CurrentControlSet\Services\CoworkVMService", args);
        Assert.Contains("/v Start /t REG_DWORD /d 3 /f", args);
    }

    [Fact]
    public void BuildHardenCommand_ForStandardService_UsesScConfig()
    {
        var (exe, args) = WindowsServiceStartupHelper.BuildHardenCommand("SomeService", isPackagedService: false);

        Assert.Equal("sc.exe", exe);
        Assert.Equal("config SomeService start= demand", args);
    }
}
