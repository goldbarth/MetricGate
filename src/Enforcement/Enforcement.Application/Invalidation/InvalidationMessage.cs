namespace Enforcement.Application.Invalidation;

/// <summary>
/// A cache-invalidation message republished onto the Redis <c>metricgate:invalidations</c>
/// channel. <see cref="TraceParent"/>/<see cref="TraceState"/> carry the W3C trace context of
/// the originating Plans operation across the Redis hop so the Enforcement eviction span links
/// back to it in Jaeger (#63). Both are optional and default to null — messages published
/// before #63 (and any without an active trace) deserialize unchanged.
/// </summary>
public sealed record InvalidationMessage(
    string EventType,
    string Payload,
    string? TraceParent = null,
    string? TraceState = null);
