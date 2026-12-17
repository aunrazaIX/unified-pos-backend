using System.Security.Claims;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Domain.Enums;

namespace UnifiedPOS.API.Infrastructure;

public sealed class RequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    public const string OrganizationHeader = "X-Organization-Id";
    private const string LoyaltyAdminPath = "/api/v1/loyalty/admin";
    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? throw new InvalidOperationException("No active HTTP request.");
    public Guid UserId => ReadGuid(JwtClaims.UserId);
    public Guid OrganizationId => PlatformTargetOrganization() ?? ReadGuid(JwtClaims.OrganizationId);
    public Guid SessionId => ReadGuid(JwtClaims.SessionId);
    public Guid? RegisterId => Guid.TryParse(Principal.FindFirstValue(JwtClaims.RegisterId), out var value) ? value : null;
    public UserRole Role => Enum.TryParse<UserRole>(Principal.FindFirstValue(JwtClaims.Role), out var value) ? value : throw new InvalidOperationException("The authenticated identity has no valid role.");

    /// <summary>
    /// A platform token belongs to the platform organization, so on the loyalty admin routes it names the organization
    /// it is looking at in <see cref="OrganizationHeader"/>. Every other role, and every other route, uses the token.
    /// </summary>
    private Guid? PlatformTargetOrganization()
    {
        var context = accessor.HttpContext;
        if (Principal.FindFirstValue(JwtClaims.Role) != nameof(UserRole.PlatformAdmin) || context?.Request.Path.StartsWithSegments(LoyaltyAdminPath, StringComparison.OrdinalIgnoreCase) != true)
            return null;
        return Guid.TryParse(context.Request.Headers[OrganizationHeader], out var value) && value != Guid.Empty
            ? value
            : throw PosException.Invalid($"{OrganizationHeader} is required for platform sign-ins.");
    }

    private Guid ReadGuid(string claim) => Guid.TryParse(Principal.FindFirstValue(claim), out var value) && value != Guid.Empty ? value : throw new InvalidOperationException($"The authenticated identity has no valid '{claim}' claim.");
}
