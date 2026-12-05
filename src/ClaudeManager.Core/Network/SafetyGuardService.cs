using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Network;

/// <summary>
/// Fail-closed evaluator combining OS VPN/proxy inspection, Geo-IP results, IPv6 leak checks,
/// and country allow/block policies.
/// </summary>
public sealed class SafetyGuardService
{
    public SafetyCheckReport Evaluate(NetworkSnapshot network, GeoCheckBatch geo, AppConfig config)
    {
        var blocks = new List<string>();
        var warnings = new List<string>();

        if (!config.CountryPolicy.BlockedCountries.Contains("IR", StringComparer.OrdinalIgnoreCase) &&
            config.CountryPolicy.Mode == CountryPolicyMode.Blocklist)
        {
            warnings.Add("Warning: 'IR' is missing from BlockedCountries in config.json.");
        }

        if (config.NetworkPolicy.RequireAdapterOrProxy && !network.HasActiveVpnOrProxy)
        {
            blocks.Add("No active VPN tunnel adapter or system proxy detected.");
        }

        if (network.IsProxyOnlyMode)
        {
            if (!config.NetworkPolicy.AllowProxyOnlyMode)
            {
                blocks.Add("Only a user-level proxy is active (AllowProxyOnlyMode is false). Enable TUN mode VPN.");
            }
            else
            {
                warnings.Add(
                    "Proxy-only mode detected (no TUN adapter). On Windows, CoworkVMService runs as LocalSystem and may bypass user HKCU proxies.");
            }
        }

        var succeeded = geo.Probes.Where(p => p.Success).ToArray();
        string? resolvedCountry = null;
        string? resolvedCountryName = null;
        string? resolvedIp = null;
        string? primaryProvider = null;

        if (!geo.UsedFallback && config.NetworkPolicy.GeoStrategy == GeoStrategyMode.PrimaryFirstWithFallback)
        {
            var primary = succeeded.FirstOrDefault(p => p.ProviderName == "ipcheck.ing");
            if (primary is null)
            {
                blocks.Add($"Primary Geo-IP check (ipcheck.ing) failed: {geo.PrimaryError ?? "unknown error"}");
            }
            else
            {
                resolvedCountry = primary.CountryCode;
                resolvedCountryName = primary.CountryName;
                resolvedIp = primary.IpAddress;
                primaryProvider = primary.ProviderName;
            }
        }
        else
        {
            if (geo.UsedFallback)
            {
                warnings.Add($"Primary ipcheck.ing unavailable ({geo.PrimaryError}); used fallback consensus.");
            }

            if (succeeded.Length < config.NetworkPolicy.FallbackMinConsensus)
            {
                blocks.Add(
                    $"Insufficient Geo-IP consensus: {succeeded.Length}/{config.NetworkPolicy.FallbackMinConsensus} providers succeeded.");
            }
            else
            {
                var distinctCountries = succeeded
                    .Select(p => p.CountryCode!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (distinctCountries.Length != 1)
                {
                    var detail = string.Join(", ", succeeded.Select(p => $"{p.ProviderName}={p.CountryCode}"));
                    blocks.Add($"Geo-IP providers disagree on country ({detail}). Failing closed.");
                }
                else
                {
                    resolvedCountry = distinctCountries[0];
                    resolvedCountryName = succeeded.Select(p => p.CountryName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                    resolvedIp = succeeded[0].IpAddress;
                    primaryProvider = string.Join(" + ", succeeded.Select(p => p.ProviderName));
                }
            }
        }

        if (resolvedCountry is not null)
        {
            EvaluateCountryCode(resolvedCountry, config.CountryPolicy, blocks);
        }

        var ipv6 = EvaluateIpv6(geo.Ipv6Check, resolvedCountry, config.CountryPolicy, blocks);

        var verdict = blocks.Count > 0
            ? SafetyVerdict.Blocked
            : warnings.Count > 0
                ? SafetyVerdict.SafeWithWarnings
                : SafetyVerdict.Safe;

        var summary = verdict switch
        {
            SafetyVerdict.Blocked => blocks[0],
            SafetyVerdict.SafeWithWarnings => $"Safe ({resolvedCountry} / {resolvedIp}) with {warnings.Count} warning(s)",
            _ => $"Safe ({resolvedCountry} / {resolvedIp}) via {primaryProvider}"
        };

        return new SafetyCheckReport(
            Verdict: verdict,
            Summary: summary,
            PrimaryProvider: primaryProvider,
            UsedFallback: geo.UsedFallback,
            PublicIpv4: resolvedIp,
            CountryCode: resolvedCountry,
            CountryName: resolvedCountryName,
            Network: network,
            Probes: geo.Probes,
            Ipv6Check: ipv6,
            Warnings: warnings,
            BlockReasons: blocks);
    }

    private static void EvaluateCountryCode(string countryCode, CountryPolicy policy, List<string> blocks)
    {
        if (policy.Mode == CountryPolicyMode.Allowlist)
        {
            if (!policy.AllowedCountries.Contains(countryCode, StringComparer.OrdinalIgnoreCase))
            {
                blocks.Add($"Country '{countryCode}' is not in the configured AllowedCountries list.");
            }
            return;
        }

        if (policy.BlockedCountries.Contains(countryCode, StringComparer.OrdinalIgnoreCase))
        {
            blocks.Add($"Country '{countryCode}' is restricted/blocked by policy.");
        }
    }

    private static Ipv6CheckResult EvaluateIpv6(
        Ipv6CheckResult rawIpv6,
        string? ipv4Country,
        CountryPolicy policy,
        List<string> blocks)
    {
        if (rawIpv6.Status == Ipv6LeakStatus.BlockedLeak)
        {
            blocks.Add($"IPv6 leak detected in restricted country '{rawIpv6.CountryCode}' ({rawIpv6.IpAddress}).");
            return rawIpv6;
        }

        if (rawIpv6.Status == Ipv6LeakStatus.CountryMismatch)
        {
            blocks.Add($"IPv6 egress country '{rawIpv6.CountryCode}' disagrees with IPv4 '{ipv4Country}'.");
            return rawIpv6;
        }

        if (rawIpv6.Status != Ipv6LeakStatus.SafeRouted || string.IsNullOrWhiteSpace(rawIpv6.CountryCode))
        {
            return rawIpv6;
        }

        var v6Blocks = new List<string>();
        EvaluateCountryCode(rawIpv6.CountryCode, policy, v6Blocks);
        if (v6Blocks.Count > 0)
        {
            blocks.Add($"IPv6 leak detected: IPv6 egress resolves to restricted country '{rawIpv6.CountryCode}' ({rawIpv6.IpAddress}).");
            return rawIpv6 with { Status = Ipv6LeakStatus.BlockedLeak };
        }

        if (!string.IsNullOrWhiteSpace(ipv4Country) &&
            !rawIpv6.CountryCode.Equals(ipv4Country, StringComparison.OrdinalIgnoreCase))
        {
            blocks.Add($"IPv6 leak mismatch: IPv6 country '{rawIpv6.CountryCode}' != IPv4 '{ipv4Country}'.");
            return rawIpv6 with { Status = Ipv6LeakStatus.CountryMismatch };
        }

        return rawIpv6;
    }
}
