using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using ClaudeManager.Core.Updates;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class GitHubReleaseUpdaterTests : IDisposable
{
    private readonly string _tempDir;

    public GitHubReleaseUpdaterTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"cm-updater-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    private sealed class MockReleaseHttp(
        Func<Uri, (int Status, string Body)>? textHandler = null,
        Func<Uri, (int Status, byte[] Body)>? bytesHandler = null) : IHttpEndpointClient
    {
        public Task<(int StatusCode, string Body)> GetAsync(Uri uri, bool forceIpv6, TimeSpan timeout, CancellationToken cancellationToken) =>
            Task.FromResult(textHandler is not null ? textHandler(uri) : (404, ""));

        public Task<(int StatusCode, byte[] Body)> GetBytesAsync(Uri uri, TimeSpan timeout, CancellationToken cancellationToken) =>
            Task.FromResult(bytesHandler is not null ? bytesHandler(uri) : (404, Array.Empty<byte>()));
    }

    [Theory]
    [InlineData("1.3.1", "v1.3.2", true)]
    [InlineData("v1.3.1", "v1.4.0", true)]
    [InlineData("1.3.1", "2.0.0", true)]
    [InlineData("1.3.1", "v1.3.1", false)]
    [InlineData("1.3.1+abc123", "v1.3.1", false)]
    [InlineData("1.3.2", "v1.3.1", false)]
    [InlineData("1.4.0-rc.1", "v1.4.0", true)]
    [InlineData("1.4.0", "v1.4.0-rc.1", false)]
    public void SemVerComparison_HandlesReleaseTagsCleanly(string current, string latest, bool expectedAvailable)
    {
        Assert.Equal(expectedAvailable, AppVersion.IsNewer(current, latest));
    }

    [Fact]
    public void ResolveAssetForPlatform_SelectsExpectedBinaryArchivePerOsAndArch()
    {
        var assets = new List<GitHubReleaseAssetDto>
        {
            new("ClaudeManager-win-x64.zip", "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-win-x64.zip", 100),
            new("ClaudeManager-win-x64.exe", "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-win-x64.exe", 99),
            new("ClaudeManager-macos-arm64.tar.gz", "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-macos-arm64.tar.gz", 98),
            new("ClaudeManager-macos-x64.tar.gz", "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-macos-x64.tar.gz", 97),
            new("ClaudeManager-linux-x64.tar.gz", "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-linux-x64.tar.gz", 96)
        };

        Assert.Equal("ClaudeManager-win-x64.exe",
            GitHubReleaseUpdater.ResolveAssetForPlatform(assets, OsKind.Windows, Architecture.X64)?.Name);
        Assert.Equal("ClaudeManager-macos-arm64.tar.gz",
            GitHubReleaseUpdater.ResolveAssetForPlatform(assets, OsKind.MacOS, Architecture.Arm64)?.Name);
        Assert.Equal("ClaudeManager-macos-x64.tar.gz",
            GitHubReleaseUpdater.ResolveAssetForPlatform(assets, OsKind.MacOS, Architecture.X64)?.Name);
        Assert.Equal("ClaudeManager-linux-x64.tar.gz",
            GitHubReleaseUpdater.ResolveAssetForPlatform(assets, OsKind.Linux, Architecture.X64)?.Name);
    }

    [Fact]
    public async Task CheckForUpdate_DetectsNewerReleaseAndRejectsUntrustedDownloadHost()
    {
        var json = """
        {
          "tag_name": "v1.4.0",
          "name": "v1.4.0",
          "html_url": "https://github.com/GhaffariZ/ClaudeManager/releases/tag/v1.4.0",
          "body": "Added self-update support.",
          "published_at": "2026-12-06T12:00:00Z",
          "prerelease": false,
          "draft": false,
          "assets": [
            {
              "name": "ClaudeManager-win-x64.exe",
              "browser_download_url": "https://evil.example.com/ClaudeManager-win-x64.exe",
              "size": 14000000
            },
            {
              "name": "SHA256SUMS.txt",
              "browser_download_url": "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/SHA256SUMS.txt",
              "size": 512
            }
          ]
        }
        """;

        var updater = new GitHubReleaseUpdater(new MockReleaseHttp(_ => (200, json)));
        var result = await updater.CheckForUpdateAsync("1.3.1", OsKind.Windows, Architecture.X64);

        Assert.True(result.Success);
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("1.4.0", result.LatestVersion);
        Assert.Null(result.AssetDownloadUrl);
        Assert.NotNull(result.ChecksumDownloadUrl);
    }

    [Fact]
    public async Task DownloadAndInstall_FailsClosedOnChecksumMismatch_WithoutModifyingTargetBinary()
    {
        var exePath = Path.Combine(_tempDir, "ClaudeManager.exe");
        var originalBytes = CreateFakePeBinary("OLD-v1.3.1");
        await File.WriteAllBytesAsync(exePath, originalBytes);

        var newBytes = CreateFakePeBinary("NEW-v1.4.0");
        var wrongHash = new string('a', 64);

        var http = new MockReleaseHttp(
            textHandler: uri => uri.AbsoluteUri.EndsWith("SHA256SUMS.txt")
                ? (200, $"{wrongHash}  ClaudeManager-win-x64.exe\n")
                : (404, ""),
            bytesHandler: uri => uri.AbsoluteUri.EndsWith("ClaudeManager-win-x64.exe")
                ? (200, newBytes)
                : (404, []));

        var updater = new GitHubReleaseUpdater(http);
        var check = new UpdateCheckResult(
            Success: true,
            CurrentVersion: "1.3.1",
            LatestVersion: "1.4.0",
            LatestTag: "v1.4.0",
            IsUpdateAvailable: true,
            ReleaseUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/tag/v1.4.0",
            ReleaseNotes: null,
            PublishedAtUtc: DateTimeOffset.UtcNow,
            AssetName: "ClaudeManager-win-x64.exe",
            AssetDownloadUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-win-x64.exe",
            AssetSizeBytes: newBytes.Length,
            ChecksumDownloadUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/SHA256SUMS.txt",
            Os: OsKind.Windows,
            Error: null);

        var outcome = await updater.DownloadAndInstallAsync(check, exePath);

        Assert.False(outcome.Success);
        Assert.False(outcome.UpdatedOnDisk);
        Assert.Contains("SHA-256 verification failed", outcome.Message);
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(exePath));
    }

    [Fact]
    public async Task DownloadAndInstall_ReplacesWindowsExecutableSafely_AndCleansUpOldBackup()
    {
        var exePath = Path.Combine(_tempDir, "ClaudeManager.exe");
        var oldBytes = CreateFakePeBinary("OLD-1.3.1");
        await File.WriteAllBytesAsync(exePath, oldBytes);

        var newBytes = CreateFakePeBinary("NEW-1.4.0");
        var sha = Convert.ToHexString(SHA256.HashData(newBytes)).ToLowerInvariant();

        var http = new MockReleaseHttp(
            textHandler: uri => uri.AbsoluteUri.EndsWith("SHA256SUMS.txt")
                ? (200, $"{sha}  ClaudeManager-win-x64.exe\n")
                : (404, ""),
            bytesHandler: uri => (200, newBytes));

        var updater = new GitHubReleaseUpdater(http);
        var check = new UpdateCheckResult(
            Success: true,
            CurrentVersion: "1.3.1",
            LatestVersion: "1.4.0",
            LatestTag: "v1.4.0",
            IsUpdateAvailable: true,
            ReleaseUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/tag/v1.4.0",
            ReleaseNotes: null,
            PublishedAtUtc: DateTimeOffset.UtcNow,
            AssetName: "ClaudeManager-win-x64.exe",
            AssetDownloadUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-win-x64.exe",
            AssetSizeBytes: newBytes.Length,
            ChecksumDownloadUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/SHA256SUMS.txt",
            Os: OsKind.Windows,
            Error: null);

        var outcome = await updater.DownloadAndInstallAsync(check, exePath);

        Assert.True(outcome.Success);
        Assert.True(outcome.UpdatedOnDisk);
        Assert.True(outcome.ChecksumVerified);
        Assert.Equal(newBytes, await File.ReadAllBytesAsync(exePath));
        Assert.True(File.Exists($"{exePath}.old"));

        GitHubReleaseUpdater.CleanupStaleUpdateBackups(exePath);
        Assert.False(File.Exists($"{exePath}.old"));
    }

    [Fact]
    public async Task DownloadAndInstall_ExtractsTarGzAndZipArchivesCleanly()
    {
        var tarBytes = await CreateTarGzAsync("ClaudeManager", Encoding.UTF8.GetBytes("LINUX-ELF-1.4.0"));
        var tarDest = Path.Combine(_tempDir, "ClaudeManager");
        await GitHubReleaseUpdater.ExtractExecutableToPathAsync(tarBytes, "ClaudeManager-linux-x64.tar.gz", OsKind.Linux, tarDest);
        Assert.Equal("LINUX-ELF-1.4.0", await File.ReadAllTextAsync(tarDest));

        var zipBytes = CreateZip("ClaudeManager.exe", CreateFakePeBinary("WIN-ZIP-1.4.0"));
        var zipDest = Path.Combine(_tempDir, "ClaudeManagerZip.exe");
        await GitHubReleaseUpdater.ExtractExecutableToPathAsync(zipBytes, "ClaudeManager-win-x64.zip", OsKind.Windows, zipDest);
        Assert.Equal(CreateFakePeBinary("WIN-ZIP-1.4.0"), await File.ReadAllBytesAsync(zipDest));
    }

    [Fact]
    public async Task DownloadAndInstall_RefusesToOverwriteDotnetHost()
    {
        var updater = new GitHubReleaseUpdater(new MockReleaseHttp());
        var check = new UpdateCheckResult(
            Success: true,
            CurrentVersion: "1.3.1",
            LatestVersion: "1.4.0",
            LatestTag: "v1.4.0",
            IsUpdateAvailable: true,
            ReleaseUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/tag/v1.4.0",
            ReleaseNotes: null,
            PublishedAtUtc: DateTimeOffset.UtcNow,
            AssetName: "ClaudeManager-win-x64.exe",
            AssetDownloadUrl: "https://github.com/GhaffariZ/ClaudeManager/releases/download/v1.4.0/ClaudeManager-win-x64.exe",
            AssetSizeBytes: 2048,
            ChecksumDownloadUrl: null,
            Os: OsKind.Windows,
            Error: null);

        var dotnetHostPath = Path.Combine(_tempDir, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        var result = await updater.DownloadAndInstallAsync(check, dotnetHostPath);
        Assert.False(result.Success);
        Assert.Contains("dotnet", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] CreateFakePeBinary(string tag)
    {
        var data = new byte[2048];
        data[0] = (byte)'M';
        data[1] = (byte)'Z';
        var tagBytes = Encoding.UTF8.GetBytes(tag);
        Array.Copy(tagBytes, 0, data, 64, tagBytes.Length);
        return data;
    }

    private static async Task<byte[]> CreateTarGzAsync(string fileName, byte[] content)
    {
        using var outMs = new MemoryStream();
        await using (var gzip = new GZipStream(outMs, CompressionMode.Compress, leaveOpen: true))
        await using (var tar = new TarWriter(gzip, leaveOpen: true))
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, fileName)
            {
                DataStream = new MemoryStream(content)
            };
            await tar.WriteEntryAsync(entry);
        }
        return outMs.ToArray();
    }

    private static byte[] CreateZip(string fileName, byte[] content)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(fileName);
            using var stream = entry.Open();
            stream.Write(content, 0, content.Length);
        }
        return ms.ToArray();
    }
}
