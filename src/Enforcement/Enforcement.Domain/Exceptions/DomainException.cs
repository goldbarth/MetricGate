namespace Enforcement.Domain.Exceptions;

public sealed class DomainException(string code, string? message = null)
    : Exception(message ?? code)
{
    public string Code { get; } = code;
}
