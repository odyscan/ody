using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class RateLimitedHostHandlerTests
{
    private const string RawUrl = "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md";

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));
    private readonly MockHttpMessageHandler _mock = new();

    [Test]
    public async Task SendAsync_HostAnswers429_ThrowsNamingTheHost()
    {
        _mock.When(RawUrl).Respond(HttpStatusCode.TooManyRequests);
        var client = CreateClient(new RateLimitedHosts(_clock));

        var thrown = await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        await Assert.That(thrown!.Host).IsEqualTo("raw.githubusercontent.com");
    }

    [Test]
    public async Task SendAsync_AfterA429_SendsThatHostNothingMore()
    {
        var limited = _mock.When(RawUrl).Respond(HttpStatusCode.TooManyRequests);
        var client = CreateClient(new RateLimitedHosts(_clock));
        await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        await Assert.That(_mock.GetMatchCount(limited)).IsEqualTo(1);
    }

    [Test]
    public async Task SendAsync_AnotherHost_StillAsked()
    {
        _mock.When(RawUrl).Respond(HttpStatusCode.TooManyRequests);
        _mock.When("https://github.com/owner/repo").Respond(HttpStatusCode.OK);
        var client = CreateClient(new RateLimitedHosts(_clock));
        await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        using var response = await client.GetAsync("https://github.com/owner/repo");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task SendAsync_TheWaitHasPassed_AsksTheHostAgain()
    {
        var limited = _mock.When(RawUrl).Respond(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30)) },
        });
        var client = CreateClient(new RateLimitedHosts(_clock));
        await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        _clock.Advance(TimeSpan.FromSeconds(31));
        await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        await Assert.That(_mock.GetMatchCount(limited)).IsEqualTo(2);
    }

    /// <summary>Handlers are rebuilt as the client factory rotates them, so the parked hosts outlive each one.</summary>
    [Test]
    public async Task SendAsync_ANewHandlerOnTheSameHosts_KeepsTheHostParked()
    {
        var limited = _mock.When(RawUrl).Respond(HttpStatusCode.TooManyRequests);
        var hosts = new RateLimitedHosts(_clock);
        await Assert.That(async () => await CreateClient(hosts).GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        await Assert.That(async () => await CreateClient(hosts).GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        await Assert.That(_mock.GetMatchCount(limited)).IsEqualTo(1);
    }

    private HttpClient CreateClient(RateLimitedHosts hosts) =>
        new(new RateLimitedHostHandler(hosts) { InnerHandler = _mock });
}
