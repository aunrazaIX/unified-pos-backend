using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    public interface ILoyaltyAuthService
    {
        Task<OtpStarted> StartRegistrationAsync(Guid organizationId, RegistrationInput input, CancellationToken ct);
        Task<LoyaltyMember> VerifyRegistrationAsync(Guid organizationId, string phone, string code, CancellationToken ct);
        Task<OtpStarted> StartLoginAsync(Guid organizationId, string phone, CancellationToken ct);
        Task<LoyaltyMember> VerifyLoginAsync(Guid organizationId, string phone, string code, CancellationToken ct);
    }
}
