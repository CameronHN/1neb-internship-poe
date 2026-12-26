using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Portfolio.Infrastructure.Persistence;
using Portfolio.Tests.Common;
using Xunit;

namespace Portfolio.Tests.IntegrationTests
{
    /// <summary>
    /// The keys that encrypt the login cookie are kept in the database, so a login survives a
    /// restart or redeploy. Each host started here stands for one run of the app, and each test
    /// uses its own fresh databases on the test container.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class DataProtectionTests
    {
        private readonly PortfolioApiFactory _factory;

        public DataProtectionTests(PortfolioApiFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task Login_AppRestarted_StaysLoggedIn()
        {
            var database = FreshDatabase();

            string cookie;
            await using (var firstRun = HostUsing(database))
            {
                using var client = TestClients.CreateRawClient(firstRun);
                using var response = await TestClients.PostRegisterAsync(
                    client,
                    TestClients.UniqueEmail("restart")
                );
                cookie = TestClients.GetAuthCookie(response);
            }

            await using var secondRun = HostUsing(database);
            using var clientAfterRestart = TestClients.CreateRawClient(secondRun);

            Assert.Equal(
                HttpStatusCode.OK,
                await TestClients.GetMeStatusAsync(clientAfterRestart, cookie)
            );
        }

        /// <summary>
        /// Hosts on one machine would also share keys kept in the user's profile folder, the
        /// default. Only keys in the database tell these two databases apart.
        /// </summary>
        [Fact]
        public async Task Unprotect_HostOnAnotherDatabase_CannotReadThePayload()
        {
            var database = FreshDatabase();
            await using var host = HostUsing(database);
            await using var sameDatabase = HostUsing(database);
            await using var otherDatabase = HostUsing(FreshDatabase());

            var payload = Protector(host).Protect("secret");

            Assert.Equal("secret", Protector(sameDatabase).Unprotect(payload));
            Assert.ThrowsAny<CryptographicException>(() =>
                Protector(otherDatabase).Unprotect(payload)
            );
        }

        private string FreshDatabase()
        {
            return new SqlConnectionStringBuilder(_factory.ConnectionString)
            {
                InitialCatalog = $"ProjectDb_Keys_{Guid.NewGuid():N}",
            }.ConnectionString;
        }

        private WebApplicationFactory<Program> HostUsing(string connectionString)
        {
            return _factory.WithSettings(
                [],
                services =>
                {
                    services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                    services.AddDbContext<ApplicationDbContext>(options =>
                        options.UseSqlServer(
                            connectionString,
                            b => b.MigrationsAssembly("Portfolio.Infrastructure")
                        )
                    );
                }
            );
        }

        private static IDataProtector Protector(WebApplicationFactory<Program> host)
        {
            return host.Services.GetDataProtector("DataProtectionTests");
        }
    }
}
