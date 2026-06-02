using System.Diagnostics;

namespace Plans.Infrastructure.Messaging;

/// <summary>
/// Holds the <see cref="ActivitySource"/> for Plans' Kafka producer. Registered with the
/// tracer provider (see Plans.Api Observability) so producer spans are exported and the
/// W3C trace context is carried into <c>plans.changes</c> message headers (#53).
/// </summary>
public static class MessagingDiagnostics
{
    public const string ActivitySourceName = "MetricGate.Plans.Messaging";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
}
