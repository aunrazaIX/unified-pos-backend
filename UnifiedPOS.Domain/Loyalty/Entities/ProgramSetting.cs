namespace UnifiedPOS.Domain.Loyalty.Entities;

/// <summary>One row per setting key; <see cref="Value"/> is JSON. Defaults live in ProgramSettingsSnapshot.</summary>
public sealed class ProgramSetting
{
    public Guid OrganizationId { get; set; }
    public required string Key { get; set; }
    public required string Value { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
