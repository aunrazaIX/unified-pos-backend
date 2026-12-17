using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.API.Loyalty;

/// <summary>The body of every loyalty error: <c>{"error": {"code": "INSUFFICIENT_POINTS", "message": "..."}}</c>.</summary>
public sealed record LoyaltyErrorResponse(LoyaltyErrorBody Error);

/// <param name="Fields">For <c>VALIDATION_ERROR</c> from request checks: messages per JSON field.</param>
public sealed record LoyaltyErrorBody(
    string Code,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string[]>? Fields = null);

/// <summary>A request body that checks its own fields; the filter answers <c>VALIDATION_ERROR</c> with the messages per JSON field.</summary>
public interface ILoyaltyRequest
{
    IReadOnlyDictionary<string, string[]> Validate();
}

/// <summary>
/// Marks the loyalty controllers: snake_case JSON in and out (<see cref="LoyaltyJson"/>), loyalty error bodies, and
/// request validation. The rest of the POS API keeps its own conventions.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LoyaltyApiAttribute : Attribute, IActionFilter, IExceptionFilter
{
    public const string RoutePrefix = "api/v1/loyalty";

    public static bool AppliesTo(HttpContext context) => context.GetEndpoint()?.Metadata.GetMetadata<LoyaltyApiAttribute>() is not null;

    public void OnActionExecuting(ActionExecutingContext context)
    {
        foreach (var request in context.ActionArguments.Values.OfType<ILoyaltyRequest>())
        {
            var fields = request.Validate();
            if (fields.Count > 0)
            {
                context.Result = Error(StatusCodes.Status400BadRequest, ErrorCodes.ValidationError, FirstMessage(fields), fields);
                return;
            }
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }

    public void OnException(ExceptionContext context)
    {
        if (context.Exception is OperationCanceledException && context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger<LoyaltyApiAttribute>();
        var request = context.HttpContext.Request;
        if (context.Exception is DomainError error)
        {
            var status = StatusFor(error.Code);
            // Expected outcomes (a wrong code, too few points): logged for support, not as failures.
            logger.LogInformation("{Method} {Path} refused with {Status} {Code}", request.Method, request.Path, status, error.Code);
            context.Result = Error(status, error.Code, error.Message);
        }
        else if (context.Exception is PosException refusal)
        {
            // Access and lookup refusals from the POS rules the loyalty services reuse (session, role, store).
            var code = PosRefusalCode(refusal.StatusCode);
            logger.LogInformation("{Method} {Path} refused with {Status} {Code}", request.Method, request.Path, refusal.StatusCode, code);
            context.Result = Error(refusal.StatusCode, code, refusal.Message);
        }
        else
        {
            logger.LogError(context.Exception, "{Method} {Path} failed", request.Method, request.Path);
            context.Result = Error(StatusCodes.Status500InternalServerError, ErrorCodes.InternalError, "Something went wrong. Try again.");
        }
        context.ExceptionHandled = true;
    }

    /// <summary>The same body for model binding failures (malformed JSON, wrong types).</summary>
    public static IActionResult FromModelState(ActionContext context)
    {
        var fields = context.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .ToDictionary(
                e => LoyaltyJson.FieldName(e.Key.TrimStart('$', '.')),
                e => e.Value!.Errors.Select(m => string.IsNullOrEmpty(m.ErrorMessage) ? "The value could not be read." : m.ErrorMessage).ToArray());
        return Error(StatusCodes.Status400BadRequest, ErrorCodes.ValidationError, FirstMessage(fields), fields);
    }

    private static string PosRefusalCode(int status) => status switch
    {
        StatusCodes.Status401Unauthorized => ErrorCodes.Unauthorized,
        StatusCodes.Status403Forbidden => ErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => ErrorCodes.NotFound,
        _ => ErrorCodes.ValidationError,
    };

    /// <summary>HTTP status for each error code.</summary>
    public static int StatusFor(string code) => code switch
    {
        ErrorCodes.ValidationError or ErrorCodes.SettingInvalid => StatusCodes.Status400BadRequest,
        ErrorCodes.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorCodes.Forbidden or ErrorCodes.ForbiddenStore or ErrorCodes.AccountSuspended => StatusCodes.Status403Forbidden,
        ErrorCodes.NotFound or ErrorCodes.CustomerNotFound => StatusCodes.Status404NotFound,
        ErrorCodes.EmailTaken or ErrorCodes.PhoneTaken or ErrorCodes.DuplicateTransaction
            or ErrorCodes.TransactionAlreadyVoided or ErrorCodes.RaffleAlreadyDrawn => StatusCodes.Status409Conflict,
        ErrorCodes.OtpInvalid or ErrorCodes.OtpExpired or ErrorCodes.InsufficientPoints
            or ErrorCodes.InvalidRedemptionAmount or ErrorCodes.RaffleNotReady => StatusCodes.Status422UnprocessableEntity,
        ErrorCodes.OtpTooManyAttempts or ErrorCodes.OtpResendTooSoon => StatusCodes.Status429TooManyRequests,
        ErrorCodes.InternalError => StatusCodes.Status500InternalServerError,
        _ => StatusCodes.Status400BadRequest,
    };

    private static string FirstMessage(IReadOnlyDictionary<string, string[]> fields) =>
        fields.Values.SelectMany(m => m).FirstOrDefault() ?? "The request is not valid.";

    private static ObjectResult Error(int status, string code, string message, IReadOnlyDictionary<string, string[]>? fields = null) =>
        new(new LoyaltyErrorResponse(new LoyaltyErrorBody(code, message, fields))) { StatusCode = status };
}
