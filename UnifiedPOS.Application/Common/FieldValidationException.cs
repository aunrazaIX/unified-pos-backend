namespace UnifiedPOS.Application.Common;

public sealed class FieldValidationException(Dictionary<string, string[]> errors)
    : PosException(400, "Request validation failed.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
