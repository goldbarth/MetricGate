using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plans.Domain.ApiKeys;

namespace Plans.Application.ApiKeys;

public sealed class ApiKeyGraceRevocationWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ApiKeyGraceRevocationWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RevokeExpiredAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Grace revocation cycle failed");
            }

            await Task.Delay(PollingInterval, stoppingToken);
        }
    }

    private async Task RevokeExpiredAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IApiKeyRepository>();

        var now = DateTimeOffset.UtcNow;
        var expired = await repository.FindExpiredGraceKeysAsync(now, ct);

        if (expired.Count == 0) return;

        foreach (var key in expired)
            key.Revoke(now);

        await repository.SaveChangesAsync(ct);

        logger.LogInformation("Revoked {Count} API key(s) after grace period expiry", expired.Count);
    }
}
