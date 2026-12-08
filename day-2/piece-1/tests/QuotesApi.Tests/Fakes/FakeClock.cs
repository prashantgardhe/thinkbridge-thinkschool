using QuotesApi.Common;

namespace QuotesApi.Tests.Fakes;

/// <summary>
/// A clock the test controls. Time only moves when the test says so,
/// which makes "now" a known, assertable value.
/// </summary>
public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = start;

    public void Set(DateTimeOffset value) => UtcNow = value;

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}
