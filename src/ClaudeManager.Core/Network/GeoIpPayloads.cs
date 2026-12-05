using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Network;

/// <summary>
/// Pure parsers and IP routability checks for Geo-IP endpoint responses.
/// </summary>
public static class GeoIpPayloads
{
    public static GeoProbeResult ParseIpCheckIng(string json)
    {
        const string provider = "ipcheck.ing";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var ip = GetString(root, "ip");
            var code = NormalizeCode(GetString(root, "country_code"));
            var country = GetString(root, "country");
            var asn = GetString(root, "asn_org");
            var version = root.TryGetProperty("ip_version", out var vProp) && vProp.TryGetInt32(out var v)
                ? v
                : InferIpVersion(ip);

            return ValidateParsed(provider, ip, version, code, country, asn);
        }
        catch (Exception ex)
        {
            return Fail(provider, $"Invalid JSON: {ex.Message}");
        }
    }

    public static GeoProbeResult ParseCloudflareTrace(string providerName, string body, int defaultIpVersion = 4)
    {
        try
        {
            string? ip = null;
            string? loc = null;
            foreach (var rawLine in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = rawLine.IndexOf('=');
                if (idx <= 0) continue;
                var key = rawLine[..idx].Trim();
                var val = rawLine[(idx + 1)..].Trim();
                if (key.Equals("ip", StringComparison.OrdinalIgnoreCase)) ip = val;
                else if (key.Equals("loc", StringComparison.OrdinalIgnoreCase)) loc = val;
            }

            var code = NormalizeCode(loc);
            return ValidateParsed(providerName, ip, InferIpVersion(ip, defaultIpVersion), code, null, null);
        }
        catch (Exception ex)
        {
            return Fail(providerName, $"Invalid trace payload: {ex.Message}");
        }
    }

    public static GeoProbeResult ParseIpWhoIs(string json)
    {
        const string provider = "ipwho.is";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("success", out var okProp) && okProp.ValueKind == JsonValueKind.False)
            {
                var msg = GetString(root, "message") ?? "Request rejected by provider";
                return Fail(provider, msg);
            }

            var ip = GetString(root, "ip");
            var code = NormalizeCode(GetString(root, "country_code"));
            var country = GetString(root, "country");
            string? asn = null;
            if (root.TryGetProperty("connection", out var conn) && conn.ValueKind == JsonValueKind.Object)
            {
                asn = GetString(conn, "org") ?? GetString(conn, "isp");
            }

            return ValidateParsed(provider, ip, InferIpVersion(ip), code, country, asn);
        }
        catch (Exception ex)
        {
            return Fail(provider, $"Invalid JSON: {ex.Message}");
        }
    }

    public static GeoProbeResult ParseCountryIs(string json)
    {
        const string provider = "api.country.is";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var ip = GetString(root, "ip");
            var code = NormalizeCode(GetString(root, "country"));
            return ValidateParsed(provider, ip, InferIpVersion(ip), code, null, null);
        }
        catch (Exception ex)
        {
            return Fail(provider, $"Invalid JSON: {ex.Message}");
        }
    }

    public static string? TryParseIpifyIp(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return GetString(doc.RootElement, "ip");
        }
        catch
        {
            return null;
        }
    }

    public static bool IsPublicRoutableIp(string? rawIp)
    {
        if (string.IsNullOrWhiteSpace(rawIp) || !IPAddress.TryParse(rawIp.Trim(), out var ip))
        {
            return false;
        }

        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 0 || b[0] == 10 || b[0] == 127) return false;
            if (b[0] == 169 && b[1] == 254) return false; // link-local
            if (b[0] == 172 && b[1] is >= 16 and <= 31) return false; // RFC1918
            if (b[0] == 192 && b[1] == 168) return false; // RFC1918
            if (b[0] == 100 && b[1] is >= 64 and <= 127) return false; // CGNAT RFC6598
            if (b[0] >= 224) return false; // multicast / reserved
            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv6SiteLocal) return false;
            var b = ip.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC) return false; // ULA fc00::/7
            return true;
        }

        return false;
    }

    private static GeoProbeResult ValidateParsed(
        string provider,
        string? ip,
        int ipVersion,
        string? code,
        string? countryName,
        string? asn)
    {
        if (!IsPublicRoutableIp(ip))
        {
            return Fail(provider, $"Missing or non-public IP '{ip ?? "<null>"}'");
        }

        if (string.IsNullOrWhiteSpace(code) || code is "XX" or "T1")
        {
            return Fail(provider, $"Missing or unknown country code '{code ?? "<null>"}'");
        }

        return new GeoProbeResult(provider, true, ip!.Trim(), ipVersion, code, countryName, asn, null);
    }

    private static GeoProbeResult Fail(string provider, string error) =>
        new(provider, false, null, 0, null, null, null, error);

    private static string? GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static string? NormalizeCode(string? raw)
    {
        var code = raw?.Trim().ToUpperInvariant();
        return code is { Length: 2 } && code.All(char.IsAsciiLetterUpper) ? code : null;
    }

    private static int InferIpVersion(string? ip, int fallback = 4) =>
        IPAddress.TryParse(ip, out var parsed)
            ? (parsed.AddressFamily == AddressFamily.InterNetworkV6 ? 6 : 4)
            : fallback;
}
