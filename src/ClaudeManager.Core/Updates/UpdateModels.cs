using System.Text.Json.Serialization;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Updates;

public sealed record GitHubReleaseAssetDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("browser_download_url")] string BrowserDownloadUrl,
    [property: JsonPropertyName("size")] long Size);

public sealed record GitHubReleaseDto(
    [property: JsonPropertyName("tag_name")] string TagName,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("html_url")] string HtmlUrl,
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubReleaseAssetDto> Assets);

public sealed record UpdateCheckResult(
    bool Success,
    string CurrentVersion,
    string? LatestVersion,
    string? LatestTag,
    bool IsUpdateAvailable,
    string? ReleaseUrl,
    string? ReleaseNotes,
    DateTimeOffset? PublishedAtUtc,
    string? AssetName,
    string? AssetDownloadUrl,
    long? AssetSizeBytes,
    string? ChecksumDownloadUrl,
    OsKind Os,
    string? Error);

public sealed record UpdateInstallResult(
    bool Success,
    int ExitCode,
    string Title,
    string Message,
    string CurrentVersion,
    string? InstalledVersion,
    string? TargetExecutablePath,
    bool UpdatedOnDisk,
    bool ChecksumVerified,
    string? ReleaseUrl);
