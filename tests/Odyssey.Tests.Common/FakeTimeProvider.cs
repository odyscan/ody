namespace Odyssey.Tests.Common;

/// <summary>A clock a test moves by hand, so an expiry window can be crossed without waiting for it.</summary>
public sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public void Advance(TimeSpan by) => _now += by;

    public override DateTimeOffset GetUtcNow() => _now;
}
