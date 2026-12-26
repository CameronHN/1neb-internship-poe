using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Portfolio.Tests.Common;
using Xunit;

namespace Portfolio.Tests.IntegrationTests
{
    /// <summary>
    /// Cors:AllowedOrigins decides which frontends may call the API with cookies. Only
    /// appsettings.Development.json lists the localhost ones.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class CorsTests
    {
        private const string LocalFrontend = "http://localhost:5173";
        private const string DeployedFrontend = "https://resume.example.com";

        private readonly PortfolioApiFactory _factory;

        public CorsTests(PortfolioApiFactory factory)
        {
            _factory = factory;
        }

        [Theory]
        [InlineData(LocalFrontend, true)]
        [InlineData("http://localhost:3000", true)]
        [InlineData(DeployedFrontend, false)]
        public async Task Preflight_Development_AllowsOnlyTheLocalFrontends(string origin, bool allowed)
        {
            await AssertPreflightAsync(_factory, origin, allowed);
        }

        [Theory]
        [InlineData(DeployedFrontend, true)]
        [InlineData("https://other.example.com", true)] // configured with a trailing slash
        [InlineData("http://resume.example.com", false)] // http, not https
        [InlineData("https://evil.example", false)]
        [InlineData(LocalFrontend, false)]
        public async Task Preflight_ProductionWithOrigins_AllowsOnlyThose(string origin, bool allowed)
        {
            await using var host = ProductionHost(DeployedFrontend, "https://other.example.com/");

            await AssertPreflightAsync(host, origin, allowed);
        }

        [Fact]
        public async Task Preflight_ProductionWithoutOrigins_AllowsNone()
        {
            await using var host = ProductionHost();

            await AssertPreflightAsync(host, LocalFrontend, allowed: false);
        }

        private WebApplicationFactory<Program> ProductionHost(params string[] origins)
        {
            var settings = new Dictionary<string, string?>();
            for (var i = 0; i < origins.Length; i++)
            {
                settings[$"Cors:AllowedOrigins:{i}"] = origins[i];
            }

            return _factory
                .WithSettings(settings)
                .WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        }

        /// <summary>
        /// Sends the preflight a browser sends before a JSON login from another origin.
        /// </summary>
        private static async Task AssertPreflightAsync(
            WebApplicationFactory<Program> host,
            string origin,
            bool allowed
        )
        {
            using var client = TestClients.CreateRawClient(host);
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/Auth/login");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "POST");
            request.Headers.Add("Access-Control-Request-Headers", "content-type");

            using var response = await client.SendAsync(request);

            Assert.Equal(allowed ? origin : null, Header(response, "Access-Control-Allow-Origin"));
            Assert.Equal(allowed ? "true" : null, Header(response, "Access-Control-Allow-Credentials"));
        }

        private static string? Header(HttpResponseMessage response, string name)
        {
            return response.Headers.TryGetValues(name, out var values)
                ? string.Join(",", values)
                : null;
        }
    }
}
