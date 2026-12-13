using System.Net;
using Microsoft.Extensions.Configuration;

namespace Tests.Startup;

public sealed class ProxyAndOriginConfigurationTests
{
    [Theory]
    [InlineData("::")]
    [InlineData("0:0:0:0:0:0:0:0")]
    [InlineData("127.000.000.001")]
    [InlineData("10.20.0.5 ")]
    public void ForwardedHeadersRejectWildcardsAndNonCanonicalProxyAddresses(string proxy)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Program.BuildForwardedHeadersOptions(ProxyConfiguration(proxy)));

        Assert.Contains("KnownProxies", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2001:DB8::5", "2001:db8::5")]
    [InlineData("::ffff:10.20.0.5", "::ffff:10.20.0.5")]
    public void ForwardedHeadersAcceptCanonicalIpv6ProxiesIgnoringHexCase(string proxy, string expected)
    {
        var options = Program.BuildForwardedHeadersOptions(ProxyConfiguration(proxy));

        Assert.Equal(IPAddress.Parse(expected), Assert.Single(options.KnownProxies));
        Assert.Empty(options.KnownNetworks);
        Assert.Equal(1, options.ForwardLimit);
    }

    [Fact]
    public void ForwardedHeadersRequireConfiguration() =>
        Assert.Throws<ArgumentNullException>(() => Program.BuildForwardedHeadersOptions(null!));

    [Theory]
    [InlineData(" ")]
    [InlineData("localhost")]
    [InlineData("localhost:5173")]
    [InlineData("ftp://localhost:5173")]
    [InlineData("http://localhost:5173/?debug=1")]
    [InlineData("http://localhost:5173/#app")]
    public void DevelopmentRejectsCorsOriginsThatAreNotExactHttpOrigins(string origin)
    {
        using var factory = StartupFactories.WithConfiguration(
            new UnusedDatabase(),
            new Dictionary<string, string?>
            {
                ["AuthenticationProtection:Cors:DevelopmentOrigins:0"] = "http://localhost:5173",
                ["AuthenticationProtection:Cors:DevelopmentOrigins:1"] = origin
            },
            environmentName: "Development");

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal(
            "AuthenticationProtection:Cors:DevelopmentOrigins must contain exact HTTP or HTTPS origins.",
            exception.Message);
    }

    private static IConfiguration ProxyConfiguration(string proxy) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AuthenticationProtection:ForwardedHeaders:KnownProxies:0"] = proxy
            })
            .Build();
}
