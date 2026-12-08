namespace QuotesApi.Common;

/// <summary>
/// Real clock. Holds no state, so a single instance is safely shared
/// by every request: registered as a Singleton.
/// </summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
