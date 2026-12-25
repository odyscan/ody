using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubPaceTests
{
    private static readonly AuthCredential Token = new("one", CredentialScheme.BearerToken);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));

    private readonly GitHubPace _pace;

    public GitHubPaceTests() => _pace = new GitHubPace(_clock);

    [Test]
    public async Task Reserve_AMinutesWorthOfRequests_PutsTheNextOneAMinuteAfterTheFirst()
    {
        var first = _pace.Reserve(Token);
        _clock.Advance(TimeSpan.FromSeconds(20));
        Reserve(GitHubPace.RequestsPerMinute - 1, Token);

        await Assert.That(first).IsEqualTo(TimeSpan.Zero);
        await Assert.That(_pace.Reserve(Token)).IsEqualTo(TimeSpan.FromSeconds(40));
        await Assert.That(_pace.Reserve(Token)).IsEqualTo(TimeSpan.FromMinutes(1));
        await Assert.That(_pace.Reserve(Token with { Token = "two" })).IsEqualTo(TimeSpan.Zero)
            .Because("GitHub counts each token's requests apart");
    }

    [Test]
    public async Task Reserve_WithManyOtherTokens_KeepsEachTokensCount()
    {
        Reserve(GitHubPace.RequestsPerMinute, Token);
        foreach (var other in Enumerable.Range(0, 2000))
            _pace.Reserve(Token with { Token = $"other {other}" });

        await Assert.That(_pace.Reserve(Token)).IsEqualTo(TimeSpan.FromMinutes(1));
    }

    [Test]
    public async Task Reserve_WithRequestsQueuedForMinutes_KeepsTheQueue()
    {
        Reserve(4 * GitHubPace.RequestsPerMinute, Token);
        _clock.Advance(TimeSpan.FromMinutes(2.5));
        _pace.Reserve(Token with { Token = "two" });

        await Assert.That(_pace.Reserve(Token)).IsEqualTo(TimeSpan.FromMinutes(1.5));
    }

    [Test]
    public async Task Reserve_WithoutAToken_NeverWaits()
    {
        Reserve(GitHubPace.RequestsPerMinute, AuthCredential.None);

        await Assert.That(_pace.Reserve(AuthCredential.None)).IsEqualTo(TimeSpan.Zero)
            .Because("GitHub allows only 60 such requests an hour, and one scan must not hold up another");
    }

    [Test]
    public async Task EnrichVersionAsync_AfterAMinutesWorthOfRequests_WaitsBeforeTheNext()
    {
        var (enricher, handler, _) = CreateEnricherWithLogger(_clock);
        for (var sent = 0; sent < GitHubPace.RequestsPerMinute; sent++)
        {
            handler.AddResponse($"owner/repo{sent}/{ListUrl}", MakeReleaseListJson("1.0.0"));
            await enricher.EnrichVersionAsync(
                MakeSource($"https://github.com/owner/repo{sent}", Token), "1.0.0", null, CancellationToken.None);
        }

        using var cancellation = new CancellationTokenSource();
        var next = enricher.EnrichVersionAsync(
            MakeSource("https://github.com/owner/last", Token), "1.0.0", null, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.That(() => next).Throws<OperationCanceledException>();
        await Assert.That(handler.SentRequests).Count().IsEqualTo(GitHubPace.RequestsPerMinute);
    }

    private void Reserve(int requests, AuthCredential credential)
    {
        for (var sent = 0; sent < requests; sent++)
            _pace.Reserve(credential);
    }
}
