using System.ComponentModel.DataAnnotations;
using UnifiedPOS.Domain.Enums;

namespace UnifiedPOS.Application.DTOs
{
    public static class AuthDTO
    {
        public class LoginRequest : IValidatableObject
        {
            [StringLength(100)] public string UserName { get; set; } = "";
            [StringLength(128)] public string Password { get; set; } = "";
            /// <summary>Loyalty customer sign-in: OrganizationId, Phone and the one-time Code replace UserName and Password.</summary>
            public bool IsCustomer { get; set; }
            public Guid? OrganizationId { get; set; }
            [StringLength(32)] public string? Phone { get; set; }
            [StringLength(16)] public string? Code { get; set; }

            public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
            {
                if (IsCustomer)
                {
                    if (OrganizationId is null || OrganizationId == Guid.Empty) yield return new ValidationResult("OrganizationId is required.", [nameof(OrganizationId)]);
                    if (string.IsNullOrWhiteSpace(Phone)) yield return new ValidationResult("Phone is required.", [nameof(Phone)]);
                    if (string.IsNullOrWhiteSpace(Code)) yield return new ValidationResult("Code is required.", [nameof(Code)]);
                    yield break;
                }
                if (string.IsNullOrWhiteSpace(UserName)) yield return new ValidationResult("The UserName field is required.", [nameof(UserName)]);
                if (string.IsNullOrEmpty(Password)) yield return new ValidationResult("The Password field is required.", [nameof(Password)]);
            }
        }
        public class PinRequest
        {
            public Guid OrganizationId { get; set; }
            public Guid RegisterId { get; set; }
            [Required, StringLength(100)] public string UserName { get; set; } = "";
            [Required, RegularExpression(@"^\d{6,12}$")] public string Pin { get; set; } = "";
        }
        public class RefreshRequest
        {
            [Required, StringLength(128)] public string RefreshToken { get; set; } = "";
        }
        public class UserRequest
        {
            [Required, StringLength(100, MinimumLength = 3)] public string UserName { get; set; } = "";
            [Required, StringLength(UnifiedPOS.Application.Common.PasswordPolicy.MaximumLength, MinimumLength = UnifiedPOS.Application.Common.PasswordPolicy.MinimumLength)] public string Password { get; set; } = "";
            [EnumDataType(typeof(UserRole))] public UserRole Role { get; set; }
            [MaxLength(100)] public Guid[] LocationIds { get; set; } = [];
        }
        public class LocationsRequest { [MaxLength(100)] public Guid[] LocationIds { get; set; } = []; }
        public class ResetPinRequest
        {
            [Required, RegularExpression(@"^\d{6,12}$")] public string Pin { get; set; } = "";
        }
        public class RegistersRequest { [Required, MaxLength(100)] public Guid[] RegisterIds { get; set; } = []; }
        public class SelectRegisterRequest { public Guid RegisterId { get; set; } }
        public record TokenResponse(string AccessToken, string RefreshToken, DateTime ExpiresOn, Guid UserId = default, Guid OrganizationId = default, UserRole Role = default, Guid? RegisterId = null);
        public record UserResponse(Guid Id, string UserName, UserRole Role, bool IsActive, Guid[] LocationIds, Guid[] RegisterIds);
    }
}
