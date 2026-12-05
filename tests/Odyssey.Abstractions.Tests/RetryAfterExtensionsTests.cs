using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests;

public sealed class RetryAfterExtensionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 08, 26, 12, 00, 00, TimeSpan.Zero);

    [Test]
    public async Task RetryAfterInstant_ForADelayInSeconds_IsMeasuredFromTheSuppliedClock()
    {
        using var response = new HttpResponseMessage();
        response.Headers.TryAddWithoutValidation("Retry-After", "30");

        await Assert.That(response.RetryAfterInstant(new FakeTimeProvider(Now)))
            .IsEqualTo(Now.AddSeconds(30));
    }

    [Test]
    public async Task RetryAfterInstant_ForAnHttpDate_IsThatInstant()
    {
        var until = Now.AddMinutes(15);
        using var response = new HttpResponseMessage();
        response.Headers.TryAddWithoutValidation("Retry-After", until.ToString("R"));

        await Assert.That(response.RetryAfterInstant(new FakeTimeProvider(Now))).IsEqualTo(until);
    }

    [Test]
    public async Task RetryAfterInstant_WithNoHeader_IsNull()
    {
        using var response = new HttpResponseMessage();

        await Assert.That(response.RetryAfterInstant(new FakeTimeProvider(Now))).IsNull();
    }
}
