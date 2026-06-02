using Enforcement.Infrastructure.Messaging;
using Npgsql;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Enforcement.Api.Observability;

/// <summary>
/// Wires OpenTelemetry tracing for the Enforcement service: ASP.NET Core (inbound HTTP),
/// HttpClient (outbound HTTP to Plans), and Npgsql (database) instrumentation, exported to
/// an OTLP collector (Jaeger). The ASP.NET Core and HttpClient instrumentations propagate
/// the W3C <c>traceparent</c> header automatically, so an Enforcement request that calls
/// Plans on a cache miss stays on a single trace. Cross-service Kafka propagation is wired
/// separately on the producers/consumers (see #53).
/// </summary>
public static class ObservabilityExtensions
{
    public const string ServiceName = "enforcement";

    public static IServiceCollection AddObservability(this IServiceCollection services, IConfiguration configuration)
    {
        var otlpEndpoint = configuration["Otlp:Endpoint"];

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddNpgsql()
                    .AddSource(MessagingDiagnostics.ActivitySourceName);

                tracing.AddOtlpExporter(options =>
                {
                    if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                        options.Endpoint = new Uri(otlpEndpoint);
                });
            });

        return services;
    }
}
