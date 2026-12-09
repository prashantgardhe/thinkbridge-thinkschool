namespace QuotesApi.Auth;

/// <summary>
/// The current time, as a dependency. Services that stamp or compare times (token issue/expiry,
/// refresh-token rotation) ask this instead of DateTime.UtcNow, so tests can pin and move time.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }
}

/// <summary>The real clock, registered as a singleton.</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
