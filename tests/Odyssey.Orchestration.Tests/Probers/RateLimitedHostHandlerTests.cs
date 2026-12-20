using System.Net;
using System.Net.Http.Headers;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Probers;
using Odyssey.Tests.Common;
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
        var limited = _mock.When(RawUrl).Respond(_ => TooManyRequests(TimeSpan.FromMinutes(2)));
        var client = CreateClient(new RateLimitedHosts(_clock));
        await Assert.That(async () => await client.GetAsync(RawUrl)).Throws<HostRateLimitedException>();

        _clock.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(1));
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

    [Test]
    [Arguments(0, 59, true)]
    [Arguments(0, 61, false)]
    [Arguments(86_400, 3_599, true)]
    [Arguments(86_400, 3_601, false)]
    public async Task Limit_TheStatedWait_IsKeptBetweenAMinuteAndAnHour(int statedSeconds, int secondsLater, bool limited)
    {
        var hosts = new RateLimitedHosts(_clock);
        hosts.Limit(Host, TooManyRequests(TimeSpan.FromSeconds(statedSeconds)));

        _clock.Advance(TimeSpan.FromSeconds(secondsLater));

        await Assert.That(hosts.IsLimited(Host)).IsEqualTo(limited);
    }

    [Test]
    public async Task Limit_AShorterWaitAfterALongerOne_KeepsTheLonger()
    {
        var hosts = new RateLimitedHosts(_clock);
        hosts.Limit(Host, TooManyRequests(TimeSpan.FromMinutes(50)));
        hosts.Limit(Host, TooManyRequests(TimeSpan.FromMinutes(2)));

        _clock.Advance(TimeSpan.FromMinutes(10));

        await Assert.That(hosts.IsLimited(Host)).IsTrue();
    }

    private const string Host = "raw.githubusercontent.com";

    private static HttpResponseMessage TooManyRequests(TimeSpan retryAfter) =>
        new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(retryAfter) } };

    private HttpClient CreateClient(RateLimitedHosts hosts) =>
        new(new RateLimitedHostHandler(hosts) { InnerHandler = _mock });
}
