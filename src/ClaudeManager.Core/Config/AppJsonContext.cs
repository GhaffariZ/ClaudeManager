using System.Text.Json.Serialization;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Updates;

namespace ClaudeManager.Core.Config;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(ManagerStatusSnapshot))]
[JsonSerializable(typeof(OperationOutcome))]
[JsonSerializable(typeof(GitHubReleaseDto))]
[JsonSerializable(typeof(GitHubReleaseAssetDto))]
[JsonSerializable(typeof(UpdateCheckResult))]
[JsonSerializable(typeof(UpdateInstallResult))]
public partial class AppJsonContext : JsonSerializerContext;
