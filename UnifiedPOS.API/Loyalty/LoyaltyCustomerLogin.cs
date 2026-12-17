using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using static UnifiedPOS.Application.DTOs.AuthDTO;

namespace UnifiedPOS.API.Loyalty;

/// <summary>The customer branch of <c>POST /api/v1/auth/login</c> (<c>isCustomer: true</c>): phone and one-time code.</summary>
public sealed class LoyaltyCustomerLogin(ILoyaltyAuthService auth, LoyaltyCustomerTokens tokens)
{
    public const string BearerType = "Bearer";

    public async Task<ResponseMessage> LoginAsync(LoginRequest model, CancellationToken ct)
    {
        var member = await auth.VerifyLoginAsync(model.OrganizationId!.Value, model.Phone!, model.Code!, ct);
        return ResponseMessage.Ok(TokenResponse(tokens, member));
    }

    public static CustomerTokenResponse TokenResponse(LoyaltyCustomerTokens tokens, LoyaltyMember member)
    {
        var token = tokens.Issue(member);
        return new CustomerTokenResponse(token.AccessToken, BearerType, new DateTimeOffset(token.ExpiresAt, TimeSpan.Zero), member.ToResponse());
    }
}
