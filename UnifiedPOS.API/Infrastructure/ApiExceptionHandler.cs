using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.API.Loyalty;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.API.Infrastructure;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            PosException pos => (pos.StatusCode, "Request failed", pos.Message),
            DomainError domain => (LoyaltyApiAttribute.StatusFor(domain.Code), "Request failed", domain.Message),
            DbUpdateConcurrencyException => (409, "Concurrency conflict", "The record changed while the request was being processed. Retry the operation."),
            DbUpdateException => (409, "Data conflict", "The operation conflicts with existing data."),
            OperationCanceledException when context.RequestAborted.IsCancellationRequested => (499, "Request cancelled", "The request was cancelled."),
            _ => (500, "Unexpected error", "An unexpected error occurred.")
        };
        if (status >= 500) logger.LogError(exception, "Request failed. TraceId: {TraceId}", context.TraceIdentifier);
        else logger.LogWarning("Request rejected with status {Status}. TraceId: {TraceId}; Reason: {Reason}", status, context.TraceIdentifier, detail);
        context.Response.StatusCode = status;
        var extensions = new Dictionary<string, object?> { ["traceId"] = context.TraceIdentifier };
        if (exception is DomainError coded) extensions["code"] = coded.Code;
        if (exception is FieldValidationException validation) extensions["errors"] = validation.Errors;
        if (exception is ProductConflictException conflict) extensions["similarProducts"] = conflict.SimilarProducts;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context, Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail, Extensions = extensions }
        });
    }
}
