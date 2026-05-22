namespace Enforcement.Domain.Exceptions;

public sealed class NotFoundException(string resourceType, string id)
    : Exception($"{resourceType} '{id}' not found.")
{
    public string ResourceType { get; } = resourceType;
    public string ResourceId { get; } = id;
}
