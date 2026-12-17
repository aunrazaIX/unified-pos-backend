using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using UnifiedPOS.API.Infrastructure;
using UnifiedPOS.API.Loyalty;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Entities;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyCustomerTokenTests
{
    private static readonly JwtSettings Settings = new()
    {
        Key = "a-production-length-test-key-which-is-not-a-secret",
        Issuer = "tests", Audience = "staff-audience", CustomerAudience = "customer-audience", AccessMinutes = 10, CustomerAccessMinutes = 45,
    };

    private static TokenValidationParameters Validation(string audience) => new()
    {
        ValidateIssuer = true, ValidIssuer = Settings.Issuer, ValidateAudience = true, ValidAudience = audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = LoyaltyCustomerTokens.SigningKey(Settings), ValidateLifetime = true,
    };

    private static bool Accepts(string token, string audience) =>
        new JwtSecurityTokenHandler().ValidateToken(token, Validation(audience), out _) is { Identity.IsAuthenticated: true };

    private static LoyaltyMember Member() => new()
    {
        CustomerId = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), MemberCode = "TS-ABCDEFGH", PhoneE164 = "+13465550123", Email = "a@b.c",
    };

    [Fact]
    public void A_customer_token_carries_the_customer_and_organization_and_no_staff_claims()
    {
        var member = Member();

        var issued = new LoyaltyCustomerTokens(Options.Create(Settings)).Issue(member);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(issued.AccessToken);
        token.Audiences.Should().Equal("customer-audience");
        token.Claims.Single(c => c.Type == JwtClaims.UserId).Value.Should().Be(member.CustomerId.ToString());
        token.Claims.Single(c => c.Type == JwtClaims.OrganizationId).Value.Should().Be(member.OrganizationId.ToString());
        token.Claims.Select(c => c.Type).Should().NotContain([JwtClaims.Role, JwtClaims.SessionId, JwtClaims.RegisterId]);
        (issued.ExpiresAt - DateTime.UtcNow).TotalMinutes.Should().BeInRange(44, 46);
    }

    [Fact]
    public void A_customer_token_is_refused_where_staff_tokens_are_expected_and_the_reverse()
    {
        var customerToken = new LoyaltyCustomerTokens(Options.Create(Settings)).Issue(Member()).AccessToken;
        var staff = new User { Id = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), Role = UserRole.Owner };
        var staffToken = new JwtService(Options.Create(Settings)).Create(staff, new Session { Id = Guid.NewGuid(), UserId = staff.Id }, "refresh").AccessToken;

        Accepts(customerToken, Settings.CustomerAudience).Should().BeTrue();
        Accepts(staffToken, Settings.Audience).Should().BeTrue();
        FluentActions.Invoking(() => Accepts(customerToken, Settings.Audience)).Should().Throw<SecurityTokenInvalidAudienceException>();
        FluentActions.Invoking(() => Accepts(staffToken, Settings.CustomerAudience)).Should().Throw<SecurityTokenInvalidAudienceException>();
    }
}
