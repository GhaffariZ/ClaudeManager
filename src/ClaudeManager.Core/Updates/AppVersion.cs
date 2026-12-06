using System.Reflection;

namespace ClaudeManager.Core.Updates;

/// <summary>
/// Resolves and compares ClaudeManager semantic versions cleanly against GitHub release tags.
/// </summary>
public static class AppVersion
{
    public const string FallbackVersion = "1.3.1";

    public static string Current { get; } = ResolveCurrentVersion();

    private static string ResolveCurrentVersion()
    {
        var entry = Assembly.GetEntryAssembly();
        var info = entry?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plusIdx = info.IndexOf('+');
            var trimmed = (plusIdx >= 0 ? info[..plusIdx] : info).Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                return trimmed;
            }
        }

        var v = entry?.GetName().Version;
        if (v is not null && (v.Major > 0 || v.Minor > 0 || v.Build > 0))
        {
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }

        return FallbackVersion;
    }

    public static bool TryParseSemVer(string? raw, out SemanticVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var span = raw.Trim();
        if (span.StartsWith('v') || span.StartsWith('V'))
        {
            span = span[1..];
        }

        var plusIndex = span.IndexOf('+');
        if (plusIndex >= 0)
        {
            span = span[..plusIndex];
        }

        string? preRelease = null;
        var dashIndex = span.IndexOf('-');
        if (dashIndex >= 0)
        {
            preRelease = span[(dashIndex + 1)..];
            span = span[..dashIndex];
        }

        var parts = span.Split('.');
        if (parts.Length < 2 || parts.Length > 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out var major) || major < 0) return false;
        if (!int.TryParse(parts[1], out var minor) || minor < 0) return false;
        var patch = 0;
        if (parts.Length == 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
        {
            return false;
        }

        version = new SemanticVersion(major, minor, patch, string.IsNullOrWhiteSpace(preRelease) ? null : preRelease);
        return true;
    }

    public static bool IsNewer(string currentRaw, string latestRaw)
    {
        if (!TryParseSemVer(currentRaw, out var current) || !TryParseSemVer(latestRaw, out var latest))
        {
            return false;
        }

        return latest.CompareTo(current) > 0;
    }
}

public readonly record struct SemanticVersion(int Major, int Minor, int Patch, string? PreRelease)
    : IComparable<SemanticVersion>
{
    public int CompareTo(SemanticVersion other)
    {
        var cmp = Major.CompareTo(other.Major);
        if (cmp != 0) return cmp;
        cmp = Minor.CompareTo(other.Minor);
        if (cmp != 0) return cmp;
        cmp = Patch.CompareTo(other.Patch);
        if (cmp != 0) return cmp;

        if (PreRelease is null && other.PreRelease is null) return 0;
        if (PreRelease is null) return 1;
        if (other.PreRelease is null) return -1;
        return string.Compare(PreRelease, other.PreRelease, StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() =>
        PreRelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{PreRelease}";
}
