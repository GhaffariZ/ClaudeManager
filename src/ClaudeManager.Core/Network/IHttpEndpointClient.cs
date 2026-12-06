using System.Net;
using System.Net.Sockets;

namespace ClaudeManager.Core.Network;

public interface IHttpEndpointClient
{
    Task<(int StatusCode, string Body)> GetAsync(
        Uri uri,
        bool forceIpv6,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    Task<(int StatusCode, byte[] Body)> GetBytesAsync(
        Uri uri,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

/// <summary>
/// Production HTTP client honoring system proxy for normal checks and forcing IPv6 sockets for leak probes.
/// </summary>
public sealed class SystemHttpEndpointClient : IHttpEndpointClient
{
    private static readonly HttpClient DefaultClient = CreateClient(forceIpv6: false);
    private static readonly HttpClient Ipv6OnlyClient = CreateClient(forceIpv6: true);

    public async Task<(int StatusCode, string Body)> GetAsync(
        Uri uri,
        bool forceIpv6,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var client = forceIpv6 ? Ipv6OnlyClient : DefaultClient;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.UserAgent.ParseAdd("ClaudeManager/1.0");
        if (uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase))
        {
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
        }
        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token)
            .ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        return ((int)resp.StatusCode, body);
    }

    public async Task<(int StatusCode, byte[] Body)> GetBytesAsync(
        Uri uri,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.UserAgent.ParseAdd("ClaudeManager/1.0");
        using var resp = await DefaultClient.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token)
            .ConfigureAwait(false);
        var bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        return ((int)resp.StatusCode, bytes);
    }

    private static HttpClient CreateClient(bool forceIpv6)
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.All,
            UseProxy = !forceIpv6
        };

        if (forceIpv6)
        {
            handler.ConnectCallback = async (context, ct) =>
            {
                IPAddress[] addresses;
                if (IPAddress.TryParse(context.DnsEndPoint.Host.Trim('[', ']'), out var literal))
                {
                    if (literal.AddressFamily != AddressFamily.InterNetworkV6)
                    {
                        throw new SocketException((int)SocketError.AddressFamilyNotSupported);
                    }
                    addresses = [literal];
                }
                else
                {
                    var all = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, AddressFamily.InterNetworkV6, ct)
                        .ConfigureAwait(false);
                    addresses = all;
                }

                if (addresses.Length == 0)
                {
                    throw new SocketException((int)SocketError.HostUnreachable);
                }

                var socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = true
                };
                try
                {
                    await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
        }

        return new HttpClient(handler);
    }
}
