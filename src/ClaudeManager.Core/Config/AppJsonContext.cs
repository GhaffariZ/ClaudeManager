using System.Text.Json.Serialization;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Config;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(ManagerStatusSnapshot))]
[JsonSerializable(typeof(OperationOutcome))]
public partial class AppJsonContext : JsonSerializerContext;
