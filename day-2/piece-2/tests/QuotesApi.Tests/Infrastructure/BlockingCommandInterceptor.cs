using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace QuotesApi.Tests.Infrastructure;

/// <summary>
/// An EF Core command interceptor that, once armed, parks the next matching SQL
/// command *inside EF Core* until the token EF was given is cancelled.
///
/// This is the deterministic "slow database" for the cancellation tests:
/// - <see cref="Started"/> completes when the command is in flight, so the test
///   knows exactly when to cancel (no Task.Delay guessing).
/// - It waits on the very token EF Core received. If any layer (endpoint →
///   repository → EF) dropped the token, EF would pass CancellationToken.None,
///   the wait would never be cancelled, and <see cref="CancellationObserved"/>
///   would never complete, so the test fails.
/// </summary>
public sealed class BlockingCommandInterceptor : DbCommandInterceptor
{
    // Safety net only: a broken token chain makes the test fail after this,
    // instead of hanging the test run forever.
    private static readonly TimeSpan MaxBlock = TimeSpan.FromSeconds(10);

    private string? _armedSqlFragment;

    public TaskCompletionSource Started { get; private set; } = NewSignal();

    public TaskCompletionSource CancellationObserved { get; private set; } = NewSignal();

    /// <summary>True if the blocked command was released without being cancelled.</summary>
    public bool CompletedWithoutCancellation { get; private set; }

    /// <summary>Whether the token EF Core handed to the command could ever be cancelled.</summary>
    public bool ReceivedCancellableToken { get; private set; }

    /// <summary>Block the next command whose SQL contains <paramref name="sqlFragment"/>.</summary>
    public void Arm(string sqlFragment)
    {
        Started = NewSignal();
        CancellationObserved = NewSignal();
        CompletedWithoutCancellation = false;
        ReceivedCancellableToken = false;
        Volatile.Write(ref _armedSqlFragment, sqlFragment);
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        await BlockIfArmedAsync(command, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await BlockIfArmedAsync(command, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        await BlockIfArmedAsync(command, cancellationToken);
        return result;
    }

    private async Task BlockIfArmedAsync(DbCommand command, CancellationToken cancellationToken)
    {
        var fragment = Volatile.Read(ref _armedSqlFragment);
        if (fragment is null || !command.CommandText.Contains(fragment, StringComparison.Ordinal))
            return;

        // Disarm atomically so only one command is ever blocked per Arm().
        if (Interlocked.CompareExchange(ref _armedSqlFragment, null, fragment) != fragment)
            return;

        ReceivedCancellableToken = cancellationToken.CanBeCanceled;
        Started.TrySetResult();

        try
        {
            await Task.Delay(MaxBlock, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            CancellationObserved.TrySetResult();
            throw; // let cancellation flow back up through EF → repository → endpoint
        }

        CompletedWithoutCancellation = true;
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
