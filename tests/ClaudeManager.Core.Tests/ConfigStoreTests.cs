using ClaudeManager.Core.Config;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"cm-cfg-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_CreatesDefaultConfigWithIranAndSanctionedBlocklist()
    {
        var path = Path.Combine(_tempDir, "config.json");
        var store = new ConfigStore();

        var cfg = await store.LoadAsync(path);

        Assert.True(File.Exists(path));
        Assert.Equal(CountryPolicyMode.Blocklist, cfg.CountryPolicy.Mode);
        Assert.Equal(GeoStrategyMode.PrimaryFirstWithFallback, cfg.NetworkPolicy.GeoStrategy);
        Assert.Contains("IR", cfg.CountryPolicy.BlockedCountries);
        Assert.Contains("RU", cfg.CountryPolicy.BlockedCountries);
        Assert.Contains("KP", cfg.CountryPolicy.BlockedCountries);
    }

    [Fact]
    public async Task SaveAndLoad_NormalizesCountryCodesToUpperAndDeduplicates()
    {
        var path = Path.Combine(_tempDir, "config.json");
        var store = new ConfigStore();

        var input = AppConfig.CreateDefault() with
        {
            CountryPolicy = new CountryPolicy(
                CountryPolicyMode.Allowlist,
                [" ir ", "IR", "ru"],
                [" de ", "nl", "DE"])
        };

        await store.SaveAsync(input, path);
        var loaded = await store.LoadAsync(path);

        Assert.Equal(["IR", "RU"], loaded.CountryPolicy.BlockedCountries);
        Assert.Equal(["DE", "NL"], loaded.CountryPolicy.AllowedCountries);
    }

    [Fact]
    public async Task LoadAsync_PartialJsonConfig_FillsMissingSectionsWithDefaults()
    {
        var path = Path.Combine(_tempDir, "partial.json");
        Directory.CreateDirectory(_tempDir);
        await File.WriteAllTextAsync(path, """{"CountryPolicy":{"Mode":"Blocklist","BlockedCountries":["IR","AE"]}}""");
        var store = new ConfigStore();

        var loaded = await store.LoadAsync(path);

        Assert.Equal(["IR", "AE"], loaded.CountryPolicy.BlockedCountries);
        Assert.NotNull(loaded.NetworkPolicy);
        Assert.NotNull(loaded.ClaudePolicy);
        Assert.NotNull(loaded.UiPolicy);
        Assert.True(loaded.NetworkPolicy.RequireAdapterOrProxy);
    }

    [Fact]
    public void AppJsonContext_SerializesAppConfigWithStringEnums()
    {
        var cfg = AppConfig.CreateDefault();
        var json = System.Text.Json.JsonSerializer.Serialize(cfg, AppJsonContext.Default.AppConfig);

        Assert.Contains("\"Blocklist\"", json);
        Assert.Contains("\"PrimaryFirstWithFallback\"", json);
    }
}
