using System.Net;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmRetryDelayTests
{
    private static readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.Zero));

    [Test]
    public async Task GetRetryDelay_WithRetryAfterSeconds_WaitsThatLong()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.Add("Retry-After", "5");

        var delay = NpmHttpClientExtensions.GetRetryDelay(response, attempt: 0, retryDelayBaseMs: 100, Clock);

        await Assert.That(delay).IsEqualTo(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task GetRetryDelay_WithRetryAfterDate_WaitsUntilThen()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.Add("Retry-After", "Fri, 13 Nov 2026 12:00:30 GMT");

        var delay = NpmHttpClientExtensions.GetRetryDelay(response, attempt: 0, retryDelayBaseMs: 100, Clock);

        await Assert.That(delay).IsEqualTo(TimeSpan.FromSeconds(30));
    }

    [Test]
    public async Task GetRetryDelay_WithRetryAfterDateInThePast_RetriesAtOnce()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.Add("Retry-After", "Fri, 13 Nov 2026 11:59:00 GMT");

        var delay = NpmHttpClientExtensions.GetRetryDelay(response, attempt: 0, retryDelayBaseMs: 100, Clock);

        await Assert.That(delay).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    [Arguments(0, 100)]
    [Arguments(1, 200)]
    [Arguments(2, 400)]
    public async Task GetRetryDelay_WithoutRetryAfter_DoublesTheBaseEachAttempt(int attempt, int expectedMs)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);

        var delay = NpmHttpClientExtensions.GetRetryDelay(response, attempt, retryDelayBaseMs: 100, Clock);

        await Assert.That(delay).IsEqualTo(TimeSpan.FromMilliseconds(expectedMs));
    }
}
