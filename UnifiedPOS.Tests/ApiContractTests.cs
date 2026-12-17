using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using UnifiedPOS.API.Controllers;
using UnifiedPOS.API.Infrastructure;
using UnifiedPOS.API.Loyalty;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;

namespace UnifiedPOS.Tests;

public class ApiContractTests
{
    [Theory]
    [InlineData(nameof(CatalogController.ReviewQueue))]
    [InlineData(nameof(CatalogController.Review))]
    public void CatalogReviewAllowsManagersAndPlatformButNotCashiers(string method)
    {
        var authorization = typeof(CatalogController).GetMethod(method)!.GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal(Roles.CatalogReviewers, authorization?.Roles);
        Assert.DoesNotContain("Cashier", authorization!.Roles!);
    }

    private static readonly Type[] Controllers = typeof(AuthController).Assembly.GetTypes()
        .Where(x => x.IsClass && !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x)).ToArray();

    [Fact]
    public void AllControllersUseApiControllerAndVersionedRoutes()
    {
        Assert.Equal(17, Controllers.Length);
        foreach (var controller in Controllers)
        {
            Assert.NotNull(controller.GetCustomAttribute<ApiControllerAttribute>());
            var route = Assert.Single(controller.GetCustomAttributes<RouteAttribute>()).Template;
            Assert.StartsWith("api/v1", route);
        }
    }

    [Fact]
    public void OnlyAuthenticationEntryPointsAreAnonymous()
    {
        var anonymous = Controllers.SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(method => method.GetCustomAttribute<AllowAnonymousAttribute>() != null)
                .Select(method => $"{type.Name}.{method.Name}"))
            .OrderBy(x => x).ToArray();
        Assert.Equal(["AuthController.Login", "AuthController.Pin", "AuthController.Refresh"], anonymous);
        foreach (var controller in Controllers.Where(x => x != typeof(AuthController) && x.GetCustomAttribute<LoyaltyApiAttribute>() == null))
            Assert.NotNull(controller.GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(typeof(AuthController).GetMethod(nameof(AuthController.Logout))!.GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void EveryMutationExceptAuthenticationAndDisabledSyncRequiresIdempotencyKey()
    {
        var exempt = new HashSet<string> { "AuthController.Login", "AuthController.Pin", "AuthController.Refresh", "AuthController.Logout", "PosController.Sync", "PosController.SelectRegister",
            // Heartbeats are naturally idempotent and frequent; storing an operation per beat would grow the ledger without bound.
            "AlphaController.Heartbeat" };
        // Customer-app calls (sign-up, profile, inbox) are not POS operations: they have no operation ledger and are safe to retry.
        var mutations = Controllers.Where(type => type.GetCustomAttribute<LoyaltyApiAttribute>() == null).SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(method => method.GetCustomAttributes().Any(attribute => attribute is HttpPostAttribute or HttpPutAttribute))
            .Select(method => (Name: $"{type.Name}.{method.Name}", Method: method)));
        foreach (var mutation in mutations.Where(x => !exempt.Contains(x.Name)))
        {
            var key = Assert.Single(mutation.Method.GetParameters(), parameter =>
                parameter.GetCustomAttribute<FromHeaderAttribute>()?.Name == "Idempotency-Key");
            Assert.Equal(typeof(string), key.ParameterType);
        }
    }

    [Fact]
    public void JwtContainsRequiredIdentityAndSessionClaims()
    {
        var settings = Options.Create(new JwtSettings
        {
            Key = "a-production-length-test-key-which-is-not-a-secret",
            Issuer = "tests", Audience = "tests", AccessMinutes = 10
        });
        var user = new User { Id = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), Role = UserRole.Manager };
        var session = new Session { Id = Guid.NewGuid(), UserId = user.Id, RegisterId = Guid.NewGuid() };
        var response = new JwtService(settings).Create(user, session, "refresh");
        var token = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);

        Assert.Equal(user.Id.ToString(), token.Claims.Single(x => x.Type == JwtClaims.UserId).Value);
        Assert.Equal(user.OrganizationId.ToString(), token.Claims.Single(x => x.Type == JwtClaims.OrganizationId).Value);
        Assert.Equal(session.Id.ToString(), token.Claims.Single(x => x.Type == JwtClaims.SessionId).Value);
        Assert.Equal(session.RegisterId.ToString(), token.Claims.Single(x => x.Type == JwtClaims.RegisterId).Value);
        Assert.Equal(UserRole.Manager.ToString(), token.Claims.Single(x => x.Type == JwtClaims.Role).Value);
        Assert.Equal("refresh", response.RefreshToken);
    }

    [Fact]
    public void LoyaltyControllersAreCustomerScopedOrTheSignUpEntryPoint()
    {
        var loyalty = Controllers.Where(x => x.GetCustomAttribute<LoyaltyApiAttribute>() != null).ToArray();
        Assert.Equal(["LoyaltyAdminController", "LoyaltyAdminOperationsController", "LoyaltyAuthController", "LoyaltyCatalogController", "LoyaltyMeController", "LoyaltyPosController"], loyalty.Select(x => x.Name).Order().ToArray());
        foreach (var controller in loyalty)
            Assert.StartsWith(LoyaltyApiAttribute.RoutePrefix, Assert.Single(controller.GetCustomAttributes<RouteAttribute>()).Template);

        // Sign-up and the sign-in code request are the only anonymous loyalty calls; everything else needs a customer token.
        Assert.NotNull(typeof(LoyaltyAuthController).GetCustomAttribute<AllowAnonymousAttribute>());
        var me = typeof(LoyaltyMeController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal(LoyaltyCustomerAuth.Scheme, me?.AuthenticationSchemes);
        Assert.Null(typeof(LoyaltyMeController).GetCustomAttribute<AllowAnonymousAttribute>());

        // The register is for staff only: POS roles, never a customer token and never anonymous.
        var pos = typeof(LoyaltyPosController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Owner,Admin,Manager,Cashier", pos?.Roles);
        Assert.Null(pos?.AuthenticationSchemes);
        Assert.Null(typeof(LoyaltyPosController).GetCustomAttribute<AllowAnonymousAttribute>());

        // Administration: staff roles only; each action that needs more says so (attributes stack, so it can only narrow).
        var admin = typeof(LoyaltyAdminController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Owner,Admin,Manager,PlatformAdmin", admin?.Roles);
        Assert.Null(admin?.AuthenticationSchemes);
        Assert.Null(typeof(LoyaltyAdminController).GetCustomAttribute<AllowAnonymousAttribute>());
        var adminOnly = typeof(LoyaltyAdminController).GetMethods().Where(x => x.GetCustomAttributes<AuthorizeAttribute>().Any()).ToArray();
        Assert.Equal(9, adminOnly.Length);
        Assert.All(adminOnly, x => Assert.Equal(
            x.GetCustomAttribute<HttpGetAttribute>() != null ? "Owner,Admin,PlatformAdmin" : "Owner,Admin",
            x.GetCustomAttribute<AuthorizeAttribute>()!.Roles));

        // Raffles, promotions and jobs: owners and admins change them, platform admins read.
        var operations = typeof(LoyaltyAdminOperationsController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Owner,Admin,PlatformAdmin", operations?.Roles);
        Assert.Null(typeof(LoyaltyAdminOperationsController).GetCustomAttribute<AllowAnonymousAttribute>());
        // Platform admins read only: every action that changes data narrows the controller's roles to owners and admins.
        var changes = typeof(LoyaltyAdminOperationsController)
            .GetMethods(BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.Public)
            .Where(x => x.GetCustomAttribute<HttpGetAttribute>() == null).ToArray();
        Assert.Equal(5, changes.Length);
        Assert.All(changes, x => Assert.Equal("Owner,Admin", x.GetCustomAttribute<AuthorizeAttribute>()?.Roles));

        // Stores and offers are public reads, so the app can show them before sign-in.
        Assert.NotNull(typeof(LoyaltyCatalogController).GetCustomAttribute<AllowAnonymousAttribute>());
        var catalogActions = typeof(LoyaltyCatalogController).GetMethods(BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.Public);
        Assert.All(catalogActions, x => Assert.NotNull(x.GetCustomAttribute<HttpGetAttribute>()));
    }
}
