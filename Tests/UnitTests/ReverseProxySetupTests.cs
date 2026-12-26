using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Portfolio.WebApi.ReverseProxy;
using Xunit;

namespace Portfolio.Tests.UnitTests
{
    /// <summary>
    /// How the values in ReverseProxy:TrustedProxies are read. ReverseProxyTests covers what
    /// they do to a request.
    /// </summary>
    public class ReverseProxySetupTests
    {
        [Fact]
        public void CreateOptions_AddressesAndRanges_TrustsExactlyThose()
        {
            var options = ReverseProxySetup.CreateOptions(["10.0.0.5", "fd00::5", "192.168.1.0/24"]);

            // Equal, not Contains: the defaults (loopback) must be gone.
            Assert.Equal(
                [IPAddress.Parse("10.0.0.5"), IPAddress.Parse("fd00::5")],
                options.KnownProxies
            );
            Assert.Equal([System.Net.IPNetwork.Parse("192.168.1.0/24")], options.KnownIPNetworks);
            Assert.Equal(
                ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                options.ForwardedHeaders
            );
        }

        [Theory]
        [InlineData("")]
        [InlineData("proxy.example.com")]
        [InlineData("10.0.0.5:8080")]
        [InlineData("10.0.0.0/33")]
        [InlineData("0.0.0.0/0")] // would trust every client
        [InlineData("::/0")]
        public void CreateOptions_InvalidValue_ThrowsNamingTheSettingAndValue(string value)
        {
            var exception = Assert.Throws<InvalidOperationException>(() =>
                ReverseProxySetup.CreateOptions(["10.0.0.5", value])
            );

            Assert.Contains($"ReverseProxy:TrustedProxies contains '{value}'", exception.Message);
        }
    }
}
