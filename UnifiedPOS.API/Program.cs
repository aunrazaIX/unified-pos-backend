using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using UnifiedPOS.API.Infrastructure;
using UnifiedPOS.API.Loyalty;
using UnifiedPOS.BackgroundServices.Services;
using UnifiedPOS.Application;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Infrastructure;
using UnifiedPOS.Infrastructure.Bootstrap;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContext, RequestContext>();
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers(options => options.Filters.Add(new ProducesAttribute("application/json")))
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
        LoyaltyApiAttribute.AppliesTo(context.HttpContext)
            ? LoyaltyApiAttribute.FromModelState(context)
            : new BadRequestObjectResult(new ValidationProblemDetails(context.ModelState)
            {
                Title = "Request validation failed.", Status = StatusCodes.Status400BadRequest
            }));
builder.Services.AddLoyaltyJson();
builder.Services.AddLoyaltyProviders(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddLoyaltyJobs(builder.Configuration);

builder.Services.AddOptions<JwtSettings>().Bind(builder.Configuration.GetSection("Jwt")).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<PosSettings>().Bind(builder.Configuration.GetSection("Pos")).ValidateDataAnnotations().ValidateOnStart();
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
        ValidIssuer = jwt.Issuer, ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        NameClaimType = JwtClaims.UserId, RoleClaimType = JwtClaims.Role, ClockSkew = TimeSpan.FromSeconds(30)
    };
}).AddLoyaltyCustomerAuth(jwt);
builder.Services.AddScoped<LoyaltyCustomerTokens>();
builder.Services.AddScoped<LoyaltyCustomerLogin>();
builder.Services.AddAuthorization();
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    if (origins.Length > 0) policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddFixedWindowLimiter("authentication", limiter =>
    {
        limiter.PermitLimit = 10;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});
builder.Services.AddApplicationLayer();
builder.Services.AddInfrastructureLayer(builder.Configuration);
builder.Services.AddOpenApi(options =>
{
    options.AddSchemaTransformer((schema, context, ct) =>
    {
        if (context.JsonTypeInfo.Type == typeof(DateTimeOffset?) && context.JsonPropertyInfo?.AttributeProvider is System.Reflection.PropertyInfo property &&
            property.DeclaringType == typeof(UnifiedPOS.Application.DTOs.DiscountDTO.Availability))
        {
            schema.Type = JsonSchemaType.String | JsonSchemaType.Null;
            schema.Format = "date-time";
            schema.Description = "ISO instant with explicit UTC offset or Z; offset-free datetime-local strings are rejected.";
        }
        if (context.JsonPropertyInfo?.AttributeProvider is System.Reflection.PropertyInfo numericProperty &&
            numericProperty.DeclaringType?.DeclaringType == typeof(UnifiedPOS.Application.DTOs.DiscountDTO))
        {
            var numericType = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
            if (numericType == typeof(long) || numericType == typeof(int))
            {
                // Nullable numeric custom handling is not reflected by the default schema exporter.
                schema.Type = JsonSchemaType.Integer;
                if (Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) != null) schema.Type |= JsonSchemaType.Null;
                schema.Pattern = null;
            }
        }
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer((document, context, ct) =>
{
    document.Info.Title = "Unified POS API";
    document.Info.Description = "Alpha retail contracts are under /api/v1/alpha. Local completion records entered-price estimates, never processed gateway payments. PlatformAdmin can administer explicitly targeted organizations, stores, tenant accounts (roles 0-3) and catalog creation/review/eligible Pending deletion across organizations without impersonation. Owner/Admin can update their own organization and manage its stores, registers, Managers/Cashiers, assignments, products and reviews without a selected store. Tenant account escalation remains forbidden. ProductView.reviewStatus is independent of syncStatus. Existing tenant boundaries are preserved; cashier, inventory, financial and synchronization mutations remain prohibited for PlatformAdmin. Platform catalog review-queue GET requires organizationId. See docs/ALPHA_API.md for the role/action matrix, scopes, schemas and migration requirements. The current frontend supports alpha routes plus catalog review and password/session authentication. Other legacy routes remain for compatibility or uncertain consumers; publication here does not include them in the supported alpha flow. PIN login remains retired (410); offline sale replay remains disabled (503). See docs/ALPHA_ENDPOINT_INVENTORY.md for per-operation consumers and retention decisions. Discount configuration is PlatformAdmin-only under explicit organization routes. All 20 typed benefits and independent global product exclusions are configuration-only: draft/configured/paused/archived lifecycle never enables execution. Quotes, drafts, completion, payments and inventory are unchanged. See docs/ALPHA_DISCOUNTS.md for DTOs, defaults, revisions, blockers and preview mapping.";
    document.Components ??= new OpenApiComponents();
    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
    document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" };
    document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
    foreach (var path in document.Paths.Where(x => x.Key is "/api/v1/auth/login" or "/api/v1/auth/pin" or "/api/v1/auth/refresh" or "/health"))
        foreach (var operation in path.Value.Operations?.Values.AsEnumerable() ?? []) operation.Security = [];
    return Task.CompletedTask;
});
});
builder.Services.AddOptions<BootstrapOptions>().Bind(builder.Configuration.GetSection("Bootstrap"))
    .Validate(options => options.IsValid(), "Bootstrap requires organization name, uppercase three-letter currency, owner username, and a password of 9–128 characters.")
    .Validate(options => !options.Enabled || builder.Environment.IsDevelopment() || options.AllowProduction,
        "Bootstrap is restricted to Development unless Bootstrap:AllowProduction is enabled.")
    .ValidateOnStart();
builder.Services.AddScoped<OwnerProvisioner>();
builder.Services.AddScoped<CatalogNameNormalizer>();

var app = builder.Build();
if (args.Contains("--normalize-product-names", StringComparer.Ordinal))
{
    await using var maintenanceScope = app.Services.CreateAsyncScope();
    await maintenanceScope.ServiceProvider.GetRequiredService<CatalogNameNormalizer>().NormalizeAsync();
    return;
}
await using (var scope = app.Services.CreateAsyncScope())
{
    var options = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<BootstrapOptions>>().Value;
    await scope.ServiceProvider.GetRequiredService<OwnerProvisioner>().ProvisionAsync(options, app.Environment.IsDevelopment());
}
app.UseMiddleware<ApiCacheMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages(async statusContext =>
{
    var response = statusContext.HttpContext.Response;
    var title = response.StatusCode switch { 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not found", 405 => "Method not allowed", 429 => "Too many requests", _ => "Request failed" };
    await response.WriteAsJsonAsync(new ProblemDetails { Status = response.StatusCode, Title = title,
        Extensions = { ["traceId"] = statusContext.HttpContext.TraceIdentifier } });
});
app.UseMiddleware<CorrelationIdMiddleware>();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<SessionValidationMiddleware>();
app.UseAuthorization();
app.MapOpenApi("/openapi/{documentName}.json");
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwaggerUI(options => options.SwaggerEndpoint("../openapi/v1.json", "Unified POS API v1"));
}
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).AllowAnonymous();
app.Run();

public partial class Program;
