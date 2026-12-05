using ClaudeManager.Core.Network;
using Xunit;

namespace ClaudeManager.Core.Tests;

public class GeoIpParsingTests
{
    [Fact]
    public void ParseIpCheckIng_ExtractsIpCountryAndAsn()
    {
        const string json = """
        {
          "ip": "146.70.255.7",
          "ip_version": 4,
          "country": "United Arab Emirates",
          "country_code": "ae",
          "asn_org": "M247 Ltd Dubai"
        }
        """;

        var result = GeoIpPayloads.ParseIpCheckIng(json);

        Assert.True(result.Success);
        Assert.Equal("ipcheck.ing", result.ProviderName);
        Assert.Equal("146.70.255.7", result.IpAddress);
        Assert.Equal(4, result.IpVersion);
        Assert.Equal("AE", result.CountryCode);
        Assert.Equal("United Arab Emirates", result.CountryName);
        Assert.Equal("M247 Ltd Dubai", result.AsnOrg);
    }

    [Fact]
    public void ParseCloudflareTrace_ExtractsIpAndLoc()
    {
        const string trace = "fl=21f1\nh=1.1.1.1\nip=198.51.100.42\nts=1700000\nloc=DE\ntls=TLSv1.3\n";

        var result = GeoIpPayloads.ParseCloudflareTrace("Cloudflare Trace", trace, 4);

        Assert.True(result.Success);
        Assert.Equal("198.51.100.42", result.IpAddress);
        Assert.Equal("DE", result.CountryCode);
    }

    [Fact]
    public void ParseIpWhoIs_RejectsSuccessFalse()
    {
        const string json = """{"success":false,"message":"rate limited"}""";

        var result = GeoIpPayloads.ParseIpWhoIs(json);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void ParseCountryIs_ExtractsIpAndCountry()
    {
        const string json = """{"ip":"203.0.113.9","country":"NL"}""";

        var result = GeoIpPayloads.ParseCountryIs(json);

        Assert.True(result.Success);
        Assert.Equal("203.0.113.9", result.IpAddress);
        Assert.Equal("NL", result.CountryCode);
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("172.16.10.2", false)]
    [InlineData("192.168.1.50", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fc00::1234", false)]
    [InlineData("146.70.255.7", true)]
    [InlineData("2001:4860:4860::8888", true)]
    public void IsPublicRoutableIp_ClassifiesCorrectly(string ip, bool expected)
    {
        Assert.Equal(expected, GeoIpPayloads.IsPublicRoutableIp(ip));
    }
}
