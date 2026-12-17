using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;

namespace UnifiedPOS.API.Infrastructure;

public sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IUnitOfWork uow)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var userId = Guid.Empty;
            var organizationId = Guid.Empty;
            var sessionId = Guid.Empty;
            var valid = Guid.TryParse(context.User.FindFirst(JwtClaims.UserId)?.Value, out userId)
                && Guid.TryParse(context.User.FindFirst(JwtClaims.OrganizationId)?.Value, out organizationId)
                && Guid.TryParse(context.User.FindFirst(JwtClaims.SessionId)?.Value, out sessionId);
            if (!valid) { await RejectAsync(context); return; }
            var session = await uow.UserRepository.FindSessionAsync(x => x.Id == sessionId && x.UserId == userId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, context.RequestAborted, false);
            var user = session == null ? null : await uow.UserRepository.FindUserAsync(x => x.Id == userId && x.OrganizationId == organizationId && x.IsActive, context.RequestAborted, false);
            if (session == null || user == null || !Enum.IsDefined(user.Role)
                || session.RegisterId?.ToString() != context.User.FindFirst(JwtClaims.RegisterId)?.Value
                || user.Role.ToString() != context.User.FindFirst(JwtClaims.Role)?.Value)
            { await RejectAsync(context); return; }
            if (user.Role == UnifiedPOS.Domain.Enums.UserRole.PlatformAdmin && !context.Request.Path.StartsWithSegments("/api/v1/alpha") && !context.Request.Path.StartsWithSegments("/api/v1/auth") && !IsCatalogReviewRequest(context.Request) && !IsLoyaltyAdminRead(context.Request))
            { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = 403, Title = "Forbidden", Detail = "Use the scoped platform administration API or catalog review endpoints." }); return; }
            if (user.Role == UnifiedPOS.Domain.Enums.UserRole.Manager && !session.SelectedStoreId.HasValue)
            {
                var path = context.Request.Path.Value ?? "";
                var directory = HttpMethods.IsGet(context.Request.Method) && (path == "/api/v1/locations" || (path.StartsWith("/api/v1/alpha/organizations/", StringComparison.Ordinal) && path.EndsWith("/stores", StringComparison.Ordinal)));
                if (!directory && !path.StartsWith("/api/v1/auth/", StringComparison.Ordinal) && path != "/api/v1/alpha/context" && path != "/api/v1/alpha/selected-store")
                { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = 403, Title = "Forbidden", Detail = "Select an assigned store before operating." }); return; }
            }
            if (user.Role == UnifiedPOS.Domain.Enums.UserRole.Manager && session.SelectedStoreId.HasValue)
            {
                var store = await uow.OrganizationRepository.FindLocationAsync(x => x.Id == session.SelectedStoreId && x.OrganizationId == organizationId && x.IsActive, context.RequestAborted, false);
                if (store == null || !user.Locations.Any(x => x.LocationId == store.Id)) { await RejectAsync(context); return; }
            }
            if (user.Role == UnifiedPOS.Domain.Enums.UserRole.Cashier && session.RegisterId.HasValue)
            {
                var register = await uow.OrganizationRepository.FindRegisterAsync(x => x.Id == session.RegisterId && x.IsActive, context.RequestAborted, false);
                var location = register == null ? null : await uow.OrganizationRepository.FindLocationAsync(x => x.Id == register.LocationId && x.OrganizationId == organizationId && x.IsActive, context.RequestAborted, false);
                if (register == null || location == null || !user.Registers.Any(x => x.RegisterId == register.Id) || !user.Locations.Any(x => x.LocationId == location.Id))
                { await RejectAsync(context); return; }
            }
        }
        await next(context);
    }

    /// <summary>Platform admins may read the loyalty administration screens of one organization; writes stay refused.</summary>
    private static bool IsLoyaltyAdminRead(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) && request.Path.StartsWithSegments("/api/v1/loyalty/admin", StringComparison.OrdinalIgnoreCase);

    private static bool IsCatalogReviewRequest(HttpRequest request)
    {
        var path = request.Path.Value ?? "";
        if (HttpMethods.IsGet(request.Method) && path == "/api/v1/catalog/review-queue") return true;
        const string prefix = "/api/v1/catalog/products/";
        const string suffix = "/review";
        return HttpMethods.IsPost(request.Method) && path.StartsWith(prefix, StringComparison.Ordinal) && path.EndsWith(suffix, StringComparison.Ordinal)
            && Guid.TryParse(path[prefix.Length..^suffix.Length], out _);
    }

    private static Task RejectAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return context.Response.WriteAsJsonAsync(new ProblemDetails { Status = 401, Title = "Unauthorized", Detail = "The session is expired, revoked, or invalid." });
    }
}
