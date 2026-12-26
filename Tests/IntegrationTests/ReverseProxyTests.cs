using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Portfolio.Tests.Common;
using Xunit;

namespace Portfolio.Tests.IntegrationTests
{
    /// <summary>
    /// ReverseProxy:TrustedProxies decides whose X-Forwarded-For and X-Forwarded-Proto headers
    /// count. The rate-limit tests use a limit of 1 per client IP, so a second request is
    /// refused exactly when the API thinks it comes from the same client as the first.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class ReverseProxyTests
    {
        private const string ProxyIp = "10.0.0.5";
        private const string SecondProxyIp = "10.0.0.6";
        private const string OutsiderIp = "198.51.100.7";

        private readonly PortfolioApiFactory _factory;

        public ReverseProxyTests(PortfolioApiFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task Login_TwoClientsBehindATrustedProxy_HaveSeparateLimits()
        {
            await using var host = HostTrusting(ProxyIp);
            using var client = TestClients.CreateRawClient(host);

            Assert.False(await IsLimitedAsync(client, ProxyIp, "203.0.113.1"));
            Assert.False(await IsLimitedAsync(client, ProxyIp, "203.0.113.2"));
            Assert.True(await IsLimitedAsync(client, ProxyIp, "203.0.113.1"));
        }

        [Fact]
        public async Task Login_TwoClientsBehindTwoTrustedProxies_HaveSeparateLimits()
        {
            await using var host = HostTrusting("10.0.0.0/24");
            using var client = TestClients.CreateRawClient(host);

            Assert.False(await IsLimitedAsync(client, ProxyIp, $"203.0.113.1, {SecondProxyIp}"));
            Assert.False(await IsLimitedAsync(client, ProxyIp, $"203.0.113.2, {SecondProxyIp}"));
            Assert.True(await IsLimitedAsync(client, ProxyIp, $"203.0.113.1, {SecondProxyIp}"));
        }

        /// <summary>
        /// A caller that reaches the API directly cannot get a fresh limit by changing the header.
        /// </summary>
        [Fact]
        public async Task Login_ForwardedForFromAnUntrustedAddress_IsIgnored()
        {
            await using var host = HostTrusting(ProxyIp);
            using var client = TestClients.CreateRawClient(host);

            Assert.False(await IsLimitedAsync(client, OutsiderIp, "203.0.113.1"));
            Assert.True(await IsLimitedAsync(client, OutsiderIp, "203.0.113.2"));
        }

        /// <summary>
        /// A proxy adds the real address after whatever the client sent, so only the last
        /// untrusted address counts and the faked one in front of it does not.
        /// </summary>
        [Fact]
        public async Task Login_ClientFakesForwardedForThroughATrustedProxy_FakeAddressIsIgnored()
        {
            await using var host = HostTrusting(ProxyIp);
            using var client = TestClients.CreateRawClient(host);

            Assert.False(await IsLimitedAsync(client, ProxyIp, $"203.0.113.1, {OutsiderIp}"));
            Assert.True(await IsLimitedAsync(client, ProxyIp, $"203.0.113.2, {OutsiderIp}"));
        }

        [Theory]
        [InlineData(ProxyIp)]
        [InlineData("127.0.0.1")]
        public async Task Login_NoTrustedProxiesConfigured_IgnoresForwardedFor(string senderIp)
        {
            await using var host = HostTrusting();
            using var client = TestClients.CreateRawClient(host);

            Assert.False(await IsLimitedAsync(client, senderIp, "203.0.113.1"));
            Assert.True(await IsLimitedAsync(client, senderIp, "203.0.113.2"));
        }

        /// <summary>
        /// A proxy that handles HTTPS calls the API over http. Without the forwarded scheme,
        /// every request would be redirected to https again, forever.
        /// </summary>
        [Theory]
        [InlineData(ProxyIp, HttpStatusCode.Unauthorized)]
        [InlineData(OutsiderIp, HttpStatusCode.TemporaryRedirect)]
        public async Task HttpRequest_ForwardedProtoHttps_IsOnlyBelievedFromATrustedProxy(
            string senderIp,
            HttpStatusCode expected
        )
        {
            await using var host = HostTrusting(ProxyIp);
            using var client = TestClients.CreateRawClient(host);
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                "http://localhost/api/Auth/me"
            );
            request.Headers.Add(ClientIpStartupFilter.HeaderName, senderIp);
            request.Headers.Add("X-Forwarded-For", "203.0.113.1");
            request.Headers.Add("X-Forwarded-Proto", "https");

            using var response = await client.SendAsync(request);

            Assert.Equal(expected, response.StatusCode);
        }

        [Fact]
        public void Startup_InvalidTrustedProxy_Fails()
        {
            using var host = HostTrusting("not-an-address");

            var exception = Record.Exception(() => host.CreateClient());

            Assert.NotNull(exception);
            Assert.Contains("ReverseProxy:TrustedProxies", exception.ToString());
        }

        private WebApplicationFactory<Program> HostTrusting(params string[] trustedProxies)
        {
            var settings = new Dictionary<string, string?>
            {
                ["RateLimiting:Auth:PermitLimit"] = "1",
                // The in-memory server has no https port for UseHttpsRedirection to find.
                ["HTTPS_PORT"] = "443",
            };
            for (var i = 0; i < trustedProxies.Length; i++)
            {
                settings[$"ReverseProxy:TrustedProxies:{i}"] = trustedProxies[i];
            }

            return _factory.WithSettings(settings);
        }

        /// <summary>
        /// Tries to log in with a connection from <paramref name="senderIp"/> and returns
        /// whether the rate limiter refused it.
        /// </summary>
        private static async Task<bool> IsLimitedAsync(
            HttpClient client,
            string senderIp,
            string forwardedFor
        )
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/login")
            {
                Content = JsonContent.Create(
                    new { email = TestClients.UniqueEmail("proxy"), password = "Wrong-pass1!" }
                ),
            };
            request.Headers.Add(ClientIpStartupFilter.HeaderName, senderIp);
            request.Headers.Add("X-Forwarded-For", forwardedFor);

            using var response = await client.SendAsync(request);
            return response.StatusCode == HttpStatusCode.TooManyRequests;
        }
    }
}
