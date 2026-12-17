using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using UnifiedPOS.API.Infrastructure;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.API.Loyalty;

public sealed record IssuedCustomerToken(string AccessToken, DateTime ExpiresAt);

/// <summary>Signs the loyalty customer JWT: its own audience, the customer id and the organization, no POS session.</summary>
public sealed class LoyaltyCustomerTokens(IOptions<JwtSettings> settings)
{
    public IssuedCustomerToken Issue(LoyaltyMember member)
    {
        var jwt = settings.Value;
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(jwt.CustomerAccessMinutes);
        var claims = new[]
        {
            new Claim(JwtClaims.UserId, member.CustomerId.ToString()),
            new Claim(JwtClaims.OrganizationId, member.OrganizationId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        var credentials = new SigningCredentials(SigningKey(jwt), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(jwt.Issuer, jwt.CustomerAudience, claims, now, expires, credentials);
        return new IssuedCustomerToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public static SymmetricSecurityKey SigningKey(JwtSettings jwt) => new(Encoding.UTF8.GetBytes(jwt.Key));
}

public static class LoyaltyCustomerAuth
{
    /// <summary>The authentication scheme of the customer endpoints. It is not the default scheme: staff endpoints never see customer tokens.</summary>
    public const string Scheme = "LoyaltyCustomer";

    public static AuthenticationBuilder AddLoyaltyCustomerAuth(this AuthenticationBuilder authentication, JwtSettings jwt) =>
        authentication.AddJwtBearer(Scheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
                ValidIssuer = jwt.Issuer, ValidAudience = jwt.CustomerAudience,
                IssuerSigningKey = LoyaltyCustomerTokens.SigningKey(jwt),
                NameClaimType = JwtClaims.UserId, ClockSkew = TimeSpan.FromSeconds(30),
            };
            options.Events = new JwtBearerEvents
            {
                // A well-signed token for an account that no longer exists is a 401, so the app signs out.
                OnTokenValidated = async context =>
                {
                    var principal = context.Principal!;
                    var known = Guid.TryParse(principal.FindFirstValue(JwtClaims.UserId), out var customerId)
                        && Guid.TryParse(principal.FindFirstValue(JwtClaims.OrganizationId), out var organizationId)
                        && await context.HttpContext.RequestServices.GetRequiredService<IUnitOfWork>().LoyaltyMemberRepository
                            .AnyMembersAsync(m => m.CustomerId == customerId && m.OrganizationId == organizationId, context.HttpContext.RequestAborted);
                    if (!known)
                    {
                        context.Fail("The account this token was issued to no longer exists.");
                    }
                },
                OnChallenge = context =>
                {
                    context.HandleResponse();
                    return WriteErrorAsync(context.HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized, "Sign in to continue.");
                },
                OnForbidden = context => WriteErrorAsync(context.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "You don't have access to this."),
            };
        });

    /// <summary>The signed-in customer's id, from the token.</summary>
    public static Guid CustomerId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(JwtClaims.UserId), out var id)
            ? id
            : throw new DomainError(ErrorCodes.Unauthorized, "Sign in to continue.");

    private static Task WriteErrorAsync(HttpContext context, int status, string code, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new LoyaltyErrorResponse(new LoyaltyErrorBody(code, message)), LoyaltyJson.CreateOptions(), context.RequestAborted);
    }
}
