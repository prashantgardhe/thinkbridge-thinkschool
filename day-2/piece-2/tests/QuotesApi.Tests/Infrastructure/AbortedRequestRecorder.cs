using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// Outermost test middleware that records how the server finished a request the
/// client aborted. The client never sees that response (it already threw), so this
/// is the only way to observe the server-side outcome, e.g. the 499 status code
/// and that no exception escaped the pipeline.
/// </summary>
public sealed class AbortedRequestRecorder : IStartupFilter
{
    public TaskCompletionSource<AbortedRequestOutcome> Outcome { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (HttpContext context, Func<Task> nextMiddleware) =>
        {
            Exception? escaped = null;
            try
            {
                await nextMiddleware();
            }
            catch (Exception exception)
            {
                escaped = exception;
                throw;
            }
            finally
            {
                if (context.RequestAborted.IsCancellationRequested)
                    Outcome.TrySetResult(new AbortedRequestOutcome(
                        context.Response.StatusCode, escaped));
            }
        });

        next(app);
    };
}

public sealed record AbortedRequestOutcome(int StatusCode, Exception? EscapedException);
