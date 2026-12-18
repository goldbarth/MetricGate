using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;
using Usage.Infrastructure.Persistence;

namespace Tests.Usage.Integration.Infrastructure;

/// <summary>
/// Hosts Usage.Api against a Testcontainers PostgreSQL instance for HTTP-level
/// tests. Background consumers/workers are removed (no Kafka needed) and Keycloak
/// auth is replaced with <see cref="TestAuthHandler"/>. The Internal JWT scheme stays real and
/// validates tokens signed with <see cref="WebInternalKey"/>.
/// </summary>
public sealed class UsageWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("usage_test")
        .WithUsername("usage")
        .WithPassword("usage_secret")
        .Build();

    // Internal-scheme key for issuer "web" (Internal:Keys:web, #243).
    public const string WebInternalKey = "integration-test-web-key-0123456789-abcdef";

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public UsageDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:UsageDb", _postgres.GetConnectionString());
        builder.UseSetting("Kafka:BootstrapServers", "");
        builder.UseSetting("PlansChanges:BootstrapServers", "");
        builder.UseSetting("Keycloak:Authority", "http://localhost:9999/realms/test");
        builder.UseSetting("Keycloak:RequireHttpsMetadata", "false");
        builder.UseSetting("Internal:Keys:web", WebInternalKey);

        builder.ConfigureTestServices(services =>
        {
            // No Kafka in HTTP tests: drop the consumers and background workers.
            services.RemoveAll<IHostedService>();

            // Replace Keycloak JWT with the header-driven test scheme.
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }
}
