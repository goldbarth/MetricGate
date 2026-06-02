using System.Text.Json;

namespace Enforcement.Application.Invalidation;

/// <summary>
/// Envelope wrapping every message on the <c>plans.changes</c> topic:
/// <c>{"eventType":"&lt;type&gt;","payload":{...}}</c>. <see cref="Payload"/> is the
/// raw event JSON, deserialized into the fields the bridge needs based on
/// <see cref="EventType"/>.
/// </summary>
public sealed record PlansChangeEnvelope(string EventType, JsonElement Payload);
