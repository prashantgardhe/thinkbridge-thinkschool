using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Fakes;

/// <summary>A clock that stands still until a test moves it.</summary>
public sealed class FakeClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; private set; } = utcNow;

    public void Advance(TimeSpan by) => UtcNow += by;
}
