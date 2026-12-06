using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;

namespace ClaudeManager.Core.Updates;

/// <summary>
/// Checks GitHub Releases for newer builds of ClaudeManager, verifies SHA-256 digests,
/// and atomically replaces the running single-file executable.
/// </summary>
public sealed class GitHubReleaseUpdater(IHttpEndpointClient http)
{
    public const string DefaultRepository = "GhaffariZ/ClaudeManager";
    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(90);

    public static GitHubReleaseUpdater CreateDefault() => new(new SystemHttpEndpointClient());

    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        string? currentVersion = null,
        OsKind? os = null,
        Architecture? arch = null,
        string repository = DefaultRepository,
        CancellationToken cancellationToken = default)
    {
        var current = string.IsNullOrWhiteSpace(currentVersion) ? AppVersion.Current : currentVersion.Trim();
        var effectiveOs = os ?? DetectCurrentOs();
        var effectiveArch = arch ?? RuntimeInformation.ProcessArchitecture;
        var apiUri = new Uri($"https://api.github.com/repos/{repository}/releases/latest");

        try
        {
            var (status, body) = await http.GetAsync(apiUri, forceIpv6: false, ApiTimeout, cancellationToken)
                .ConfigureAwait(false);

            if (status < 200 || status >= 300)
            {
                return FailedCheck(current, effectiveOs, $"GitHub Releases returned HTTP {status}.");
            }

            var release = JsonSerializer.Deserialize(body, AppJsonContext.Default.GitHubReleaseDto);
            if (release is null || string.IsNullOrWhiteSpace(release.TagName))
            {
                return FailedCheck(current, effectiveOs, "GitHub Releases returned an unreadable release payload.");
            }

            if (release.Draft || release.Prerelease)
            {
                return FailedCheck(current, effectiveOs, $"Latest release '{release.TagName}' is marked draft or prerelease.");
            }

            var latestNorm = AppVersion.TryParseSemVer(release.TagName, out var parsedLatest)
                ? parsedLatest.ToString()
                : release.TagName.TrimStart('v', 'V');

            var asset = ResolveAssetForPlatform(release.Assets, effectiveOs, effectiveArch);
            var checksumAsset = release.Assets.FirstOrDefault(a =>
                a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));

            var isAvailable = AppVersion.IsNewer(current, release.TagName);

            return new UpdateCheckResult(
                Success: true,
                CurrentVersion: current,
                LatestVersion: latestNorm,
                LatestTag: release.TagName,
                IsUpdateAvailable: isAvailable,
                ReleaseUrl: IsTrustedGitHubUrl(release.HtmlUrl) ? release.HtmlUrl : $"https://github.com/{repository}/releases",
                ReleaseNotes: TruncateNotes(release.Body),
                PublishedAtUtc: release.PublishedAt,
                AssetName: asset?.Name,
                AssetDownloadUrl: asset is not null && IsTrustedGitHubUrl(asset.BrowserDownloadUrl)
                    ? asset.BrowserDownloadUrl
                    : null,
                AssetSizeBytes: asset?.Size,
                ChecksumDownloadUrl: checksumAsset is not null && IsTrustedGitHubUrl(checksumAsset.BrowserDownloadUrl)
                    ? checksumAsset.BrowserDownloadUrl
                    : null,
                Os: effectiveOs,
                Error: null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return FailedCheck(current, effectiveOs, $"Unable to reach GitHub Releases: {ex.Message}");
        }
    }

    public async Task<UpdateInstallResult> DownloadAndInstallAsync(
        UpdateCheckResult check,
        string? targetExecutablePath = null,
        CancellationToken cancellationToken = default)
    {
        if (!check.Success)
        {
            return new UpdateInstallResult(
                Success: false,
                ExitCode: 3,
                Title: "Update Check Failed",
                Message: check.Error ?? "Could not inspect GitHub Releases.",
                CurrentVersion: check.CurrentVersion,
                InstalledVersion: null,
                TargetExecutablePath: null,
                UpdatedOnDisk: false,
                ChecksumVerified: false,
                ReleaseUrl: check.ReleaseUrl);
        }

        if (!check.IsUpdateAvailable)
        {
            return new UpdateInstallResult(
                Success: true,
                ExitCode: 0,
                Title: "Already Up to Date",
                Message: $"ClaudeManager v{check.CurrentVersion} is already the latest version (v{check.LatestVersion}).",
                CurrentVersion: check.CurrentVersion,
                InstalledVersion: check.CurrentVersion,
                TargetExecutablePath: targetExecutablePath ?? Environment.ProcessPath,
                UpdatedOnDisk: false,
                ChecksumVerified: false,
                ReleaseUrl: check.ReleaseUrl);
        }

        var exePath = targetExecutablePath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return FailedInstall(check, "Cannot determine the active executable path on disk.");
        }

        var exeNameNoExt = Path.GetFileNameWithoutExtension(exePath);
        if (exeNameNoExt.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return FailedInstall(
                check,
                "Running under the 'dotnet' development host. Run a published ClaudeManager single-file binary to self-update.");
        }

        if (string.IsNullOrWhiteSpace(check.AssetName) ||
            string.IsNullOrWhiteSpace(check.AssetDownloadUrl) ||
            !IsTrustedGitHubUrl(check.AssetDownloadUrl))
        {
            return FailedInstall(
                check,
                $"No compatible verified release asset was found for {check.Os}. Download manually from GitHub Releases.");
        }

        string? stagedPath = null;
        try
        {
            // Fetch SHA256SUMS.txt first when published alongside release assets (default for CI releases)
            string? expectedHash = null;
            if (!string.IsNullOrWhiteSpace(check.ChecksumDownloadUrl) && IsTrustedGitHubUrl(check.ChecksumDownloadUrl))
            {
                var (sumStatus, sumBody) = await http.GetAsync(
                        new Uri(check.ChecksumDownloadUrl),
                        forceIpv6: false,
                        ApiTimeout,
                        cancellationToken)
                    .ConfigureAwait(false);

                if (sumStatus < 200 || sumStatus >= 300)
                {
                    return FailedInstall(check, $"Failed to download SHA256SUMS.txt (HTTP {sumStatus}).");
                }

                var sums = ParseSha256Sums(sumBody);
                if (!sums.TryGetValue(check.AssetName, out expectedHash))
                {
                    return FailedInstall(
                        check,
                        $"SHA256SUMS.txt does not list an expected digest for '{check.AssetName}'. Aborting for safety.");
                }
            }

            var (assetStatus, assetBytes) = await http.GetBytesAsync(
                    new Uri(check.AssetDownloadUrl),
                    DownloadTimeout,
                    cancellationToken)
                .ConfigureAwait(false);

            if (assetStatus < 200 || assetStatus >= 300 || assetBytes.Length == 0)
            {
                return FailedInstall(check, $"Downloading '{check.AssetName}' failed (HTTP {assetStatus}).");
            }

            var checksumVerified = false;
            if (expectedHash is not null)
            {
                if (!VerifySha256(assetBytes, expectedHash))
                {
                    return FailedInstall(
                        check,
                        $"SHA-256 verification failed for '{check.AssetName}'. Update aborted cleanly without changing files.");
                }
                checksumVerified = true;
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(exePath))
                ?? throw new InvalidOperationException("Target directory is missing.");
            Directory.CreateDirectory(directory);

            stagedPath = Path.Combine(directory, $".ClaudeManager.update.{Environment.ProcessId}.tmp");
            await ExtractExecutableToPathAsync(assetBytes, check.AssetName, check.Os, stagedPath, cancellationToken)
                .ConfigureAwait(false);

            ReplaceExecutableSafely(exePath, stagedPath, check.Os);
            stagedPath = null;

            return new UpdateInstallResult(
                Success: true,
                ExitCode: 0,
                Title: $"Updated to v{check.LatestVersion}",
                Message: checksumVerified
                    ? $"Verified SHA-256 and installed {check.AssetName} -> {exePath}."
                    : $"Installed {check.AssetName} -> {exePath}.",
                CurrentVersion: check.CurrentVersion,
                InstalledVersion: check.LatestVersion,
                TargetExecutablePath: exePath,
                UpdatedOnDisk: true,
                ChecksumVerified: checksumVerified,
                ReleaseUrl: check.ReleaseUrl);
        }
        catch (UnauthorizedAccessException ex)
        {
            return FailedInstall(
                check,
                $"Write permission denied for '{exePath}' ({ex.Message}). Run elevated or move ClaudeManager to a user-writable folder.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return FailedInstall(check, $"Update failed: {ex.Message}");
        }
        finally
        {
            if (stagedPath is not null)
            {
                try { File.Delete(stagedPath); } catch { }
            }
        }
    }

    public static GitHubReleaseAssetDto? ResolveAssetForPlatform(
        IReadOnlyList<GitHubReleaseAssetDto> assets,
        OsKind os,
        Architecture arch)
    {
        if (assets.Count == 0) return null;

        string[] preferred = os switch
        {
            OsKind.Windows => ["ClaudeManager-win-x64.exe", "ClaudeManager-win-x64.zip"],
            OsKind.MacOS when arch == Architecture.Arm64 =>
                ["ClaudeManager-macos-arm64.tar.gz", "ClaudeManager-macos-x64.tar.gz"],
            OsKind.MacOS => ["ClaudeManager-macos-x64.tar.gz", "ClaudeManager-macos-arm64.tar.gz"],
            OsKind.Linux => ["ClaudeManager-linux-x64.tar.gz"],
            _ => []
        };

        foreach (var candidate in preferred)
        {
            var found = assets.FirstOrDefault(a => a.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase));
            if (found is not null) return found;
        }

        return null;
    }

    public static Dictionary<string, string> ParseSha256Sums(string body)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var parts = line.Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;

            var hash = parts[0].Trim();
            if (hash.Length != 64 || !hash.All(Uri.IsHexDigit)) continue;

            var file = parts[1].Trim().TrimStart('*');
            file = Path.GetFileName(file);
            if (!string.IsNullOrWhiteSpace(file))
            {
                map[file] = hash;
            }
        }
        return map;
    }

    public static bool VerifySha256(ReadOnlySpan<byte> payload, string expectedHex)
    {
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(payload, digest);
        var actualHex = Convert.ToHexString(digest);
        return actualHex.Equals(expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static async Task ExtractExecutableToPathAsync(
        byte[] payload,
        string assetFileName,
        OsKind os,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        var lower = assetFileName.ToLowerInvariant();
        if (lower.EndsWith(".exe", StringComparison.Ordinal))
        {
            if (payload.Length < 1024 || payload[0] != (byte)'M' || payload[1] != (byte)'Z')
            {
                throw new InvalidDataException($"Downloaded asset '{assetFileName}' is not a valid Windows executable.");
            }

            await File.WriteAllBytesAsync(destinationPath, payload, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (lower.EndsWith(".zip", StringComparison.Ordinal))
        {
            await using var ms = new MemoryStream(payload, writable: false);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
            var expectedNames = os == OsKind.Windows
                ? new[] { "ClaudeManager.exe", assetFileName.Replace(".zip", ".exe", StringComparison.OrdinalIgnoreCase) }
                : ["ClaudeManager"];

            var entry = archive.Entries.FirstOrDefault(e =>
                !string.IsNullOrEmpty(e.Name) &&
                expectedNames.Any(n => Path.GetFileName(e.FullName).Equals(n, StringComparison.OrdinalIgnoreCase)))
                ?? archive.Entries.FirstOrDefault(e =>
                    !string.IsNullOrEmpty(e.Name) &&
                    Path.GetFileNameWithoutExtension(e.Name).Equals("ClaudeManager", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"Archive '{assetFileName}' does not contain a ClaudeManager executable.");

            await using var entryStream = entry.Open();
            await using var output = File.Create(destinationPath);
            await entryStream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (lower.EndsWith(".tar.gz", StringComparison.Ordinal) || lower.EndsWith(".tgz", StringComparison.Ordinal))
        {
            await using var ms = new MemoryStream(payload, writable: false);
            await using var gzip = new GZipStream(ms, CompressionMode.Decompress);
            await using var tar = new TarReader(gzip);

            while (await tar.GetNextEntryAsync(copyData: false, cancellationToken).ConfigureAwait(false) is { } entry)
            {
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                {
                    continue;
                }

                var entryName = Path.GetFileName(entry.Name.TrimEnd('/'));
                if (!entryName.Equals("ClaudeManager", StringComparison.OrdinalIgnoreCase) &&
                    !entryName.Equals("ClaudeManager.exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (entry.DataStream is null)
                {
                    throw new InvalidDataException($"Tar entry '{entry.Name}' has no content stream.");
                }

                await using var output = File.Create(destinationPath);
                await entry.DataStream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                return;
            }

            throw new InvalidDataException($"Tarball '{assetFileName}' does not contain a ClaudeManager executable.");
        }

        throw new NotSupportedException($"Unsupported release package format: '{assetFileName}'.");
    }

    public static void ReplaceExecutableSafely(string targetExecutablePath, string stagedNewExecutablePath, OsKind os)
    {
        var fullTarget = Path.GetFullPath(targetExecutablePath);
        var fullStaged = Path.GetFullPath(stagedNewExecutablePath);

        if (os != OsKind.Windows)
        {
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                File.SetUnixFileMode(
                    fullStaged,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                    UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            File.Move(fullStaged, fullTarget, overwrite: true);
            return;
        }

        // On Windows, running executables cannot be overwritten in-place,
        // but NTFS permits renaming a running .exe before moving the new binary into its slot.
        var backupPath = $"{fullTarget}.old";
        if (File.Exists(backupPath))
        {
            try
            {
                File.Delete(backupPath);
            }
            catch
            {
                backupPath = $"{fullTarget}.{Environment.ProcessId}.old";
            }
        }

        if (File.Exists(fullTarget))
        {
            File.Move(fullTarget, backupPath, overwrite: true);
        }

        try
        {
            File.Move(fullStaged, fullTarget, overwrite: false);
        }
        catch
        {
            // Roll back original executable so the user is never left without a binary
            if (File.Exists(backupPath) && !File.Exists(fullTarget))
            {
                try { File.Move(backupPath, fullTarget); } catch { }
            }
            throw;
        }
    }

    public static void CleanupStaleUpdateBackups(string? currentProcessPath)
    {
        if (string.IsNullOrWhiteSpace(currentProcessPath)) return;
        try
        {
            var fullPath = Path.GetFullPath(currentProcessPath);
            var dir = Path.GetDirectoryName(fullPath);
            var exeName = Path.GetFileName(fullPath);
            if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(exeName) || !Directory.Exists(dir))
            {
                return;
            }

            foreach (var oldFile in Directory.EnumerateFiles(dir, $"{exeName}*.old"))
            {
                try { File.Delete(oldFile); } catch { }
            }
        }
        catch
        {
            // Best-effort startup cleanup only
        }
    }

    public static bool IsTrustedGitHubUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;

        var host = uri.Host.ToLowerInvariant();
        return host == "github.com" ||
               host == "api.github.com" ||
               host.EndsWith(".github.com", StringComparison.Ordinal) ||
               host == "githubusercontent.com" ||
               host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
    }

    private static OsKind DetectCurrentOs()
    {
        if (OperatingSystem.IsWindows()) return OsKind.Windows;
        if (OperatingSystem.IsMacOS()) return OsKind.MacOS;
        return OsKind.Linux;
    }

    private static string? TruncateNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return null;
        var clean = string.Join('\n', notes
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Take(8));
        return clean.Length <= 600 ? clean : $"{clean[..597]}...";
    }

    private static UpdateCheckResult FailedCheck(string current, OsKind os, string error) =>
        new(
            Success: false,
            CurrentVersion: current,
            LatestVersion: null,
            LatestTag: null,
            IsUpdateAvailable: false,
            ReleaseUrl: $"https://github.com/{DefaultRepository}/releases",
            ReleaseNotes: null,
            PublishedAtUtc: null,
            AssetName: null,
            AssetDownloadUrl: null,
            AssetSizeBytes: null,
            ChecksumDownloadUrl: null,
            Os: os,
            Error: error);

    private static UpdateInstallResult FailedInstall(UpdateCheckResult check, string message) =>
        new(
            Success: false,
            ExitCode: 3,
            Title: "Update Failed",
            Message: message,
            CurrentVersion: check.CurrentVersion,
            InstalledVersion: null,
            TargetExecutablePath: Environment.ProcessPath,
            UpdatedOnDisk: false,
            ChecksumVerified: false,
            ReleaseUrl: check.ReleaseUrl);
}
