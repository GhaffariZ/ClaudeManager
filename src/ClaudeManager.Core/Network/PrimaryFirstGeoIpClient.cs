using System.Net.Sockets;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Network;

public interface IGeoIpClient
{
    Task<GeoCheckBatch> CheckAsync(AppConfig config, CancellationToken cancellationToken);
}

/// <summary>
/// Queries lite.ipcheck.ing exclusively as primary Geo-IP provider; calls fallback providers
/// only when ipcheck.ing fails (or when StrictMultiSource is explicitly configured).
/// Runs a parallel IPv6 leak probe when enabled.
/// </summary>
public sealed class PrimaryFirstGeoIpClient(IHttpEndpointClient http) : IGeoIpClient
{
    internal static readonly Uri IpCheckIngUri = new("https://lite.ipcheck.ing/json");
    internal static readonly Uri CloudflareTraceUri = new("https://1.1.1.1/cdn-cgi/trace");
    internal static readonly Uri IpWhoIsUri = new("https://ipwho.is/");
    internal static readonly Uri CountryIsUri = new("https://api.country.is/");
    internal static readonly Uri CloudflareTraceV6Uri = new("https://[2606:4700:4700::1111]/cdn-cgi/trace");

    public async Task<GeoCheckBatch> CheckAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var timeout = TimeSpan.FromMilliseconds(config.NetworkPolicy.HttpTimeoutMs);

        var ipv6Task = config.NetworkPolicy.CheckIpv6Leak
            ? ProbeIpv6LeakAsync(timeout, cancellationToken)
            : Task.FromResult(new Ipv6CheckResult(Ipv6LeakStatus.NotChecked, null, null, "IPv6 leak check disabled"));

        var primary = await ProbeSingleAsync("ipcheck.ing", IpCheckIngUri, GeoIpPayloads.ParseIpCheckIng, timeout, cancellationToken)
            .ConfigureAwait(false);

        if (config.NetworkPolicy.GeoStrategy == GeoStrategyMode.PrimaryFirstWithFallback && primary.Success)
        {
            var ipv6 = await ipv6Task.ConfigureAwait(false);
            return new GeoCheckBatch([primary], UsedFallback: false, PrimaryError: null, ipv6);
        }

        var fallbackTasks = new[]
        {
            ProbeSingleAsync("Cloudflare Trace", CloudflareTraceUri, body => GeoIpPayloads.ParseCloudflareTrace("Cloudflare Trace", body), timeout, cancellationToken),
            ProbeSingleAsync("ipwho.is", IpWhoIsUri, GeoIpPayloads.ParseIpWhoIs, timeout, cancellationToken),
            ProbeSingleAsync("api.country.is", CountryIsUri, GeoIpPayloads.ParseCountryIs, timeout, cancellationToken)
        };

        var fallbacks = await Task.WhenAll(fallbackTasks).ConfigureAwait(false);
        var ipv6Result = await ipv6Task.ConfigureAwait(false);

        var probes = new List<GeoProbeResult> { primary };
        probes.AddRange(fallbacks);

        return new GeoCheckBatch(
            Probes: probes,
            UsedFallback: config.NetworkPolicy.GeoStrategy == GeoStrategyMode.PrimaryFirstWithFallback,
            PrimaryError: primary.Success ? null : primary.Error,
            Ipv6Check: ipv6Result);
    }

    private async Task<GeoProbeResult> ProbeSingleAsync(
        string name,
        Uri uri,
        Func<string, GeoProbeResult> parser,
        TimeSpan timeout,
        CancellationToken ct)
    {
        try
        {
            var (status, body) = await http.GetAsync(uri, forceIpv6: false, timeout, ct).ConfigureAwait(false);
            if (status < 200 || status >= 300)
            {
                return new GeoProbeResult(name, false, null, 0, null, null, null, $"HTTP {status}");
            }

            return parser(body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new GeoProbeResult(name, false, null, 0, null, null, null, "Timed out");
        }
        catch (Exception ex)
        {
            return new GeoProbeResult(name, false, null, 0, null, null, null, ex.Message);
        }
    }

    private async Task<Ipv6CheckResult> ProbeIpv6LeakAsync(TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            var (status, body) = await http.GetAsync(CloudflareTraceV6Uri, forceIpv6: true, timeout, ct)
                .ConfigureAwait(false);
            if (status < 200 || status >= 300)
            {
                return new Ipv6CheckResult(Ipv6LeakStatus.Error, null, null, $"IPv6 trace returned HTTP {status}");
            }

            var parsed = GeoIpPayloads.ParseCloudflareTrace("Cloudflare IPv6", body, defaultIpVersion: 6);
            if (!parsed.Success)
            {
                return new Ipv6CheckResult(Ipv6LeakStatus.Error, parsed.IpAddress, parsed.CountryCode, parsed.Error);
            }

            return new Ipv6CheckResult(
                Ipv6LeakStatus.SafeRouted,
                parsed.IpAddress,
                parsed.CountryCode,
                $"IPv6 egress active ({parsed.CountryCode})");
        }
        catch (Exception ex) when (IsNoIpv6Route(ex))
        {
            return new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "No public IPv6 route");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Ipv6CheckResult(Ipv6LeakStatus.NoLeak, null, null, "IPv6 unreachable (timed out)");
        }
        catch (Exception ex)
        {
            return new Ipv6CheckResult(Ipv6LeakStatus.Error, null, null, ex.Message);
        }
    }

    private static bool IsNoIpv6Route(Exception ex)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is SocketException sock && sock.SocketErrorCode is
                SocketError.NetworkUnreachable or
                SocketError.HostUnreachable or
                SocketError.AddressFamilyNotSupported or
                SocketError.AddressNotAvailable or
                SocketError.AccessDenied)
            {
                return true;
            }
        }
        return false;
    }
}
