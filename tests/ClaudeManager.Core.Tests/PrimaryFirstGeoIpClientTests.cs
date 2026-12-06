using System.Net.Sockets;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class PrimaryFirstGeoIpClientTests
{
    private sealed class FakeHttpEndpointClient(Func<Uri, bool, (int Status, string Body)> handler) : IHttpEndpointClient
    {
        public List<Uri> RequestedUris { get; } = [];

        public Task<(int StatusCode, string Body)> GetAsync(Uri uri, bool forceIpv6, TimeSpan timeout, CancellationToken cancellationToken)
        {
            RequestedUris.Add(uri);
            return Task.FromResult(handler(uri, forceIpv6));
        }

        public Task<(int StatusCode, byte[] Body)> GetBytesAsync(Uri uri, TimeSpan timeout, CancellationToken cancellationToken)
        {
            RequestedUris.Add(uri);
            return Task.FromResult((404, Array.Empty<byte>()));
        }
    }

    [Fact]
    public async Task WhenIpCheckIngSucceeds_DoesNotCallFallbackProviders()
    {
        var http = new FakeHttpEndpointClient((uri, forceV6) =>
        {
            if (forceV6)
            {
                throw new HttpRequestException("No IPv6", new SocketException((int)SocketError.NetworkUnreachable));
            }
            if (uri.Host.Contains("ipcheck.ing"))
            {
                return (200, """{"ip":"146.70.255.7","ip_version":4,"country":"United Arab Emirates","country_code":"AE"}""");
            }
            throw new InvalidOperationException($"Fallback {uri} should not be called when ipcheck.ing succeeds!");
        });

        var client = new PrimaryFirstGeoIpClient(http);
        var cfg = AppConfig.CreateDefault();

        var batch = await client.CheckAsync(cfg, CancellationToken.None);

        Assert.False(batch.UsedFallback);
        Assert.Single(batch.Probes);
        Assert.Equal("ipcheck.ing", batch.Probes[0].ProviderName);
        Assert.Equal("AE", batch.Probes[0].CountryCode);
        Assert.Equal(Ipv6LeakStatus.NoLeak, batch.Ipv6Check.Status);
        Assert.DoesNotContain(http.RequestedUris, u => u.Host == "1.1.1.1" || u.Host == "ipwho.is" || u.Host == "api.country.is");
    }

    [Fact]
    public async Task WhenIpCheckIngFails_AutomaticallyFallsBackToSecondaryProviders()
    {
        var http = new FakeHttpEndpointClient((uri, forceV6) =>
        {
            if (forceV6)
            {
                throw new HttpRequestException("No IPv6", new SocketException((int)SocketError.NetworkUnreachable));
            }
            if (uri.Host.Contains("ipcheck.ing"))
            {
                return (503, "Service Unavailable");
            }
            if (uri.Host == "1.1.1.1")
            {
                return (200, "ip=198.51.100.10\nloc=DE\n");
            }
            if (uri.Host == "ipwho.is")
            {
                return (200, """{"success":true,"ip":"198.51.100.10","country_code":"DE","country":"Germany"}""");
            }
            if (uri.Host == "api.country.is")
            {
                return (200, """{"ip":"198.51.100.10","country":"DE"}""");
            }
            return (500, "");
        });

        var client = new PrimaryFirstGeoIpClient(http);
        var cfg = AppConfig.CreateDefault();

        var batch = await client.CheckAsync(cfg, CancellationToken.None);

        Assert.True(batch.UsedFallback);
        Assert.NotNull(batch.PrimaryError);
        Assert.Equal(3, batch.Probes.Count(p => p.Success));
        Assert.All(batch.Probes.Where(p => p.Success), p => Assert.Equal("DE", p.CountryCode));
    }

    [Fact]
    public async Task WhenIpv6SocketIsBlockedByFirewall_ReportsNoLeak()
    {
        var http = new FakeHttpEndpointClient((uri, forceV6) =>
        {
            if (forceV6)
            {
                throw new HttpRequestException("Access denied", new SocketException((int)SocketError.AccessDenied));
            }
            return (200, """{"ip":"146.70.255.16","ip_version":4,"country":"United Arab Emirates","country_code":"AE"}""");
        });

        var client = new PrimaryFirstGeoIpClient(http);
        var batch = await client.CheckAsync(AppConfig.CreateDefault(), CancellationToken.None);

        Assert.Equal(Ipv6LeakStatus.NoLeak, batch.Ipv6Check.Status);
    }

    [Fact]
    public async Task WhenIpCheckIngReturns429_CooldownSkipsPrimaryOnImmediateNextCheck()
    {
        var ipCheckCalls = 0;
        var http = new FakeHttpEndpointClient((uri, forceV6) =>
        {
            if (forceV6) throw new HttpRequestException("No IPv6", new SocketException((int)SocketError.NetworkUnreachable));
            if (uri.Host.Contains("ipcheck.ing"))
            {
                ipCheckCalls++;
                return (429, "Too Many Requests");
            }
            if (uri.Host == "1.1.1.1") return (200, "ip=146.70.255.10\nloc=AE\n");
            if (uri.Host == "ipwho.is") return (200, """{"success":true,"ip":"146.70.255.10","country_code":"AE","country":"UAE"}""");
            if (uri.Host == "api.country.is") return (200, """{"ip":"146.70.255.10","country":"AE"}""");
            return (500, "");
        });

        var client = new PrimaryFirstGeoIpClient(http);
        var cfg = AppConfig.CreateDefault();

        var b1 = await client.CheckAsync(cfg, networkFingerprint: "fp1", bypassCache: true, CancellationToken.None);
        var b2 = await client.CheckAsync(cfg, networkFingerprint: "fp1", bypassCache: true, CancellationToken.None);

        Assert.True(b1.UsedFallback);
        Assert.True(b2.UsedFallback);
        Assert.Equal(1, ipCheckCalls);
    }

    [Fact]
    public async Task CacheReusedWhenFingerprintMatches_AndInvalidatedWhenFingerprintChanges()
    {
        var calls = 0;
        var http = new FakeHttpEndpointClient((uri, forceV6) =>
        {
            if (forceV6) throw new HttpRequestException("No IPv6", new SocketException((int)SocketError.NetworkUnreachable));
            calls++;
            return (200, """{"ip":"146.70.255.10","ip_version":4,"country":"United Arab Emirates","country_code":"AE"}""");
        });

        var client = new PrimaryFirstGeoIpClient(http);
        var cfg = AppConfig.CreateDefault();

        _ = await client.CheckAsync(cfg, networkFingerprint: "tun0:10.0.0.2", bypassCache: false, CancellationToken.None);
        _ = await client.CheckAsync(cfg, networkFingerprint: "tun0:10.0.0.2", bypassCache: false, CancellationToken.None);
        Assert.Equal(1, calls);

        _ = await client.CheckAsync(cfg, networkFingerprint: "tun0:10.0.0.3", bypassCache: false, CancellationToken.None);
        Assert.Equal(2, calls);
    }
}
