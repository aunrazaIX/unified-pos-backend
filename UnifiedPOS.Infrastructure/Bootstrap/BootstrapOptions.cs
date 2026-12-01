namespace UnifiedPOS.Infrastructure.Bootstrap;

public sealed class BootstrapOptions
{
    public UnifiedPOS.Domain.Enums.UserRole Role { get; set; } = UnifiedPOS.Domain.Enums.UserRole.Owner;
    public bool Enabled { get; set; }
    public bool AllowProduction { get; set; }
    // Retained for compatibility; the common password policy now applies in every environment.
    public bool AllowDevelopmentShortPassword { get; set; }
    public string OrganizationName { get; set; } = "";
    public string Currency { get; set; } = "";
    public string OwnerUserName { get; set; } = "";
    private string? _ownerPassword;
    public string OwnerPassword
    {
        get => _ownerPassword ?? (Role == UnifiedPOS.Domain.Enums.UserRole.PlatformAdmin ? "Test4321#" : "");
        set => _ownerPassword = value;
    }

    public bool IsValid() => !Enabled ||
        (Role is UnifiedPOS.Domain.Enums.UserRole.Owner or UnifiedPOS.Domain.Enums.UserRole.PlatformAdmin
        && !string.IsNullOrWhiteSpace(OrganizationName) && OrganizationName.Trim().Length <= 100
        && Currency.Length == 3 && Currency.All(char.IsAsciiLetterUpper)
        && !string.IsNullOrWhiteSpace(OwnerUserName) && OwnerUserName.Trim().Length is >= 3 and <= 100
        && !string.IsNullOrWhiteSpace(OwnerPassword) && OwnerPassword.Length >= UnifiedPOS.Application.Common.PasswordPolicy.MinimumLength && OwnerPassword.Length <= UnifiedPOS.Application.Common.PasswordPolicy.MaximumLength);
}
