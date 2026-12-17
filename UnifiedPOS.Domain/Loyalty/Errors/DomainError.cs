namespace UnifiedPOS.Domain.Loyalty.Errors;

/// <summary>A business rule violation. The API maps <see cref="Code"/> to the error body and HTTP status.</summary>
public sealed class DomainError(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
