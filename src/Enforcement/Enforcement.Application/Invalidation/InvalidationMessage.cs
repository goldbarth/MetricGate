namespace Enforcement.Application.Invalidation;

public sealed record InvalidationMessage(string EventType, string Payload);
