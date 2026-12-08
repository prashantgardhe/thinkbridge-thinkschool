using Microsoft.AspNetCore.Mvc;

namespace QuotesApi.Middleware;

public sealed class ExceptionMiddleware
{
    public const int StatusCodeClientClosedRequest = 499;

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    public ExceptionMiddleware(
        RequestDelegate next, ILogger<ExceptionMiddleware> logger)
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
        catch (OperationCanceledException)
            when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Request {Method} {Path} was cancelled by the client",
                context.Request.Method, context.Request.Path);

            // The client is gone and will never see this, but server-side logs
            // and metrics should not record an aborted request as a 200.
            // 499 "Client Closed Request" is the de facto (nginx) convention.
            if (!context.Response.HasStarted)
                context.Response.StatusCode = StatusCodeClientClosedRequest;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Unhandled exception for {Method} {Path}",
                context.Request.Method, context.Request.Path);

            if (context.Response.HasStarted)
                throw;

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Type = "https://www.rfc-editor.org/rfc/rfc9110#section-15.6.1",
                Instance = context.Request.Path
            };

            await context.Response.WriteAsJsonAsync(
                problem, cancellationToken: context.RequestAborted);
        }
    }
}
