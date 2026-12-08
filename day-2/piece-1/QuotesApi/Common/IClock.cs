namespace QuotesApi.Common;

/// <summary>
/// Abstraction over "now". Production code asks the clock instead of calling
/// DateTimeOffset.UtcNow directly, so tests can substitute a fixed time.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
