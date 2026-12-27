using Bakery.Application.Common;
using Bakery.Domain.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.API.Middleware;

/// <summary>Maps exceptions to RFC 7807 problem responses without leaking internals.</summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request cancelled by client");
            context.Response.StatusCode = 499;
        }
        catch (Exception ex)
        {
            if (context.Response.HasStarted)
            {
                _logger.LogError(ex, "Unhandled exception after the response started");
                throw;
            }

            await WriteProblemAsync(context, ex);
        }
    }

    private async Task WriteProblemAsync(HttpContext context, Exception ex)
    {
        ProblemDetails problem;
        switch (ex)
        {
            case RequestValidationException v:
                problem = new ValidationProblemDetails(v.Errors) { Status = 400, Title = "Validation failed." };
                break;
            case NotFoundException:
                problem = Create(404, "Not found", ex.Message);
                break;
            case ConflictException:
                problem = Create(409, "Conflict", ex.Message);
                break;
            case DbUpdateConcurrencyException:
                problem = Create(409, "Conflict", "The record was modified by someone else. Reload and try again.");
                break;
            case BusinessRuleException:
            case DomainException:
                problem = Create(422, "Business rule violation", ex.Message);
                break;
            case AuthenticationFailedException:
                problem = Create(401, "Authentication failed", ex.Message);
                break;
            case UnauthorizedAccessException:
                problem = Create(401, "Unauthorized", "Authentication is required.");
                break;
            default:
                _logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
                problem = Create(500, "Server error", "An unexpected error occurred.");
                break;
        }

        problem.Extensions["traceId"] = context.TraceIdentifier;
        context.Response.StatusCode = problem.Status ?? 500;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, contentType: "application/problem+json");
    }

    private static ProblemDetails Create(int status, string title, string detail) =>
        new() { Status = status, Title = title, Detail = detail };
}
