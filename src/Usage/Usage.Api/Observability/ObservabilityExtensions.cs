using Npgsql;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Usage.Infrastructure.Messaging;

namespace Usage.Api.Observability;

/// <summary>
/// Wires OpenTelemetry tracing for the Usage service: ASP.NET Core (inbound HTTP),
/// HttpClient (outbound HTTP), and Npgsql (database) instrumentation, exported to an OTLP
/// collector (Jaeger). The ASP.NET Core and HttpClient instrumentations propagate the W3C
/// <c>traceparent</c> header automatically. Usage's main inbound path is Kafka, whose trace
/// propagation is wired separately on the consumers (see #53).
/// </summary>
public static class ObservabilityExtensions
{
    public const string ServiceName = "usage";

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
