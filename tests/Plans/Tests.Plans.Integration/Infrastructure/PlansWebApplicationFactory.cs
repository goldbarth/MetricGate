using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Plans.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Testcontainers.Redpanda;

namespace Tests.Plans.Integration.Infrastructure;

public sealed class PlansWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("plans_test")
        .WithUsername("plans")
        .WithPassword("plans_secret")
        .Build();

    private readonly RedpandaContainer _redpanda = new RedpandaBuilder("docker.redpanda.com/redpandadata/redpanda:v22.2.1").Build();

    public string KafkaBootstrapServers => _redpanda.GetBootstrapAddress();

    // Distinct per-issuer Internal-scheme keys (Internal:Keys:{issuer}, #242).
    public const string EnforcementInternalKey = "integration-test-enforcement-key-0123456789";
    public const string BffInternalKey = "integration-test-bff-key-0123456789-abcdef";
    public const string WebInternalKey = "integration-test-web-key-0123456789-abcdef";

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redpanda.StartAsync());

        var options = new DbContextOptionsBuilder<PlansDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;
        await using var db = new PlansDbContext(options);
        await db.Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redpanda.DisposeAsync().AsTask());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:PlansDb", _postgres.GetConnectionString());
        builder.UseSetting("Kafka:BootstrapServers", KafkaBootstrapServers);
        builder.UseSetting("Keycloak:Authority", "http://localhost:9999/realms/test");
        builder.UseSetting("Keycloak:RequireHttpsMetadata", "false");
        builder.UseSetting("Internal:Keys:enforcement", EnforcementInternalKey);
        builder.UseSetting("Internal:Keys:bff", BffInternalKey);
        builder.UseSetting("Internal:Keys:web", WebInternalKey);
    }
}

[CollectionDefinition("Plans Integration")]
public sealed class PlansIntegrationCollection : ICollectionFixture<PlansWebApplicationFactory>;
