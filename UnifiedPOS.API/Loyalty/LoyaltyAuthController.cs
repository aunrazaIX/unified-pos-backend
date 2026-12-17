using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.LoyaltyProgram;

namespace UnifiedPOS.API.Loyalty;

/// <summary>
/// Customer sign-up and the code request for sign-in (BR-R01 to BR-R04). Signing in with the code is
/// <c>POST /api/v1/auth/login</c> with <c>isCustomer: true</c>.
/// </summary>
[LoyaltyApi, ApiController, Produces("application/json"), AllowAnonymous, EnableRateLimiting("authentication")]
[Route(LoyaltyApiAttribute.RoutePrefix + "/auth")]
public sealed class LoyaltyAuthController(ILoyaltyAuthService auth, LoyaltyCustomerTokens tokens) : ControllerBase
{
    /// <summary>Checks email and phone are free (EMAIL_TAKEN, PHONE_TAKEN) and sends a code to the phone.</summary>
    [HttpPost("register/start")]
    public async Task<OtpStartResponse> RegisterStart(RegisterStartRequest request, CancellationToken ct) =>
        (await auth.StartRegistrationAsync(request.OrganizationId,
            new RegistrationInput(request.Email, request.Phone, request.FirstName, request.LastName), ct)).ToResponse();

    /// <summary>Checks the code, creates the account (or claims the POS customer with this phone) and signs the customer in.</summary>
    [HttpPost("register/verify")]
    public async Task<CustomerTokenResponse> RegisterVerify(OtpVerifyRequest request, CancellationToken ct)
    {
        var member = await auth.VerifyRegistrationAsync(request.OrganizationId, request.Phone, request.Code, ct);
        return LoyaltyCustomerLogin.TokenResponse(tokens, member);
    }

    /// <summary>Sends a sign-in code to a registered phone (CUSTOMER_NOT_FOUND otherwise).</summary>
    [HttpPost("login/start")]
    public async Task<OtpStartResponse> LoginStart(LoginStartRequest request, CancellationToken ct) =>
        (await auth.StartLoginAsync(request.OrganizationId, request.Phone, ct)).ToResponse();
}
