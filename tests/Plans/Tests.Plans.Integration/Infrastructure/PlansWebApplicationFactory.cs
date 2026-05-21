using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plans.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Testcontainers.Redpanda;

namespace Tests.Plans.Integration.Infrastructure;

public sealed class PlansWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithDatabase("plans_test")
        .WithUsername("plans")
        .WithPassword("plans_secret")
        .Build();

    private readonly RedpandaContainer _redpanda = new RedpandaBuilder().Build();

    public string KafkaBootstrapServers => _redpanda.GetBootstrapAddress();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redpanda.StartAsync());

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlansDbContext>();
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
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
    }
}

[CollectionDefinition("Plans Integration")]
public sealed class PlansIntegrationCollection : ICollectionFixture<PlansWebApplicationFactory>;
