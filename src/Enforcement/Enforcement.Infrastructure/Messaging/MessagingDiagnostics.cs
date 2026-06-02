using System.Diagnostics;

namespace Enforcement.Infrastructure.Messaging;

/// <summary>
/// Holds the <see cref="ActivitySource"/> for Enforcement's Kafka producer. Registered with
/// the tracer provider (see Enforcement.Api Observability) so producer spans are exported and
/// the W3C trace context is carried into <c>usage.events</c> message headers (#53).
/// </summary>
public static class MessagingDiagnostics
{
    public const string ActivitySourceName = "MetricGate.Enforcement.Messaging";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
}
