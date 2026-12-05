using System.Text.Json;

namespace ClaudeManager.Core.Config;

/// <summary>
/// Persists and normalizes <see cref="AppConfig"/> JSON under ApplicationData across OSes.
/// </summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string ResolvePath(string? overridePath = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return Path.GetFullPath(overridePath);
        }

        var envPath = Environment.GetEnvironmentVariable("CLAUDEMGR_CONFIG");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            return Path.GetFullPath(envPath);
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "ClaudeManager", "config.json");
    }

    public async Task<AppConfig> LoadAsync(string? path = null, CancellationToken cancellationToken = default)
    {
        var resolved = ResolvePath(path);
        if (!File.Exists(resolved))
        {
            var created = Normalize(AppConfig.CreateDefault());
            await SaveAsync(created, resolved, cancellationToken).ConfigureAwait(false);
            return created;
        }

        await using var stream = File.OpenRead(resolved);
        var loaded = await JsonSerializer.DeserializeAsync<AppConfig>(stream, JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        return Normalize(loaded ?? AppConfig.CreateDefault());
    }

    public async Task SaveAsync(AppConfig config, string? path = null, CancellationToken cancellationToken = default)
    {
        var resolved = ResolvePath(path);
        var dir = Path.GetDirectoryName(resolved);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var normalized = Normalize(config);
        var json = JsonSerializer.Serialize(normalized, JsonOptions);
        await File.WriteAllTextAsync(resolved, json + Environment.NewLine, cancellationToken).ConfigureAwait(false);
    }

    public static AppConfig Normalize(AppConfig config)
    {
        var defaults = AppConfig.CreateDefault();
        var country = config.CountryPolicy ?? defaults.CountryPolicy;
        var network = config.NetworkPolicy ?? defaults.NetworkPolicy;
        var claude = config.ClaudePolicy ?? defaults.ClaudePolicy;
        var ui = config.UiPolicy ?? defaults.UiPolicy;

        var blocked = NormalizeCodes(country.BlockedCountries);
        var allowed = NormalizeCodes(country.AllowedCountries);

        return new AppConfig(
            CountryPolicy: country with
            {
                BlockedCountries = blocked,
                AllowedCountries = allowed
            },
            NetworkPolicy: network with
            {
                FallbackMinConsensus = Math.Max(1, network.FallbackMinConsensus),
                HttpTimeoutMs = Math.Clamp(network.HttpTimeoutMs, 1000, 15000),
                VpnAdapterKeywords = network.VpnAdapterKeywords ?? defaults.NetworkPolicy.VpnAdapterKeywords,
                ExcludedAdapterKeywords = network.ExcludedAdapterKeywords ?? defaults.NetworkPolicy.ExcludedAdapterKeywords
            },
            ClaudePolicy: claude with
            {
                WindowsPackageFamilyName = string.IsNullOrWhiteSpace(claude.WindowsPackageFamilyName)
                    ? defaults.ClaudePolicy.WindowsPackageFamilyName
                    : claude.WindowsPackageFamilyName,
                MacBundleId = string.IsNullOrWhiteSpace(claude.MacBundleId)
                    ? defaults.ClaudePolicy.MacBundleId
                    : claude.MacBundleId,
                LinuxExecutableOverride = claude.LinuxExecutableOverride ?? string.Empty,
                GracefulWaitSeconds = Math.Clamp(claude.GracefulWaitSeconds, 1, 30),
                VerifyCleanWaitSeconds = Math.Clamp(claude.VerifyCleanWaitSeconds, 1, 15),
                WatchIntervalSeconds = Math.Clamp(claude.WatchIntervalSeconds, 2, 60),
                WatchFailureThreshold = Math.Clamp(claude.WatchFailureThreshold, 1, 10),
                ActivityFreshnessSeconds = Math.Clamp(claude.ActivityFreshnessSeconds, 2, 60)
            },
            UiPolicy: ui);
    }

    private static IReadOnlyList<string> NormalizeCodes(IEnumerable<string>? codes)
    {
        if (codes is null)
        {
            return [];
        }

        return codes
            .Select(c => c?.Trim().ToUpperInvariant() ?? string.Empty)
            .Where(c => c.Length == 2 && c.All(char.IsAsciiLetterUpper))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}
