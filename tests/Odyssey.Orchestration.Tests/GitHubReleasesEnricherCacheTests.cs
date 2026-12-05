using Odyssey.Abstractions.Security.CredentialTrust;
using System.Net;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherCacheTests
{
    /// <summary>Most repositories' whole release history fits in one page.</summary>
    [Test]
    public async Task EnrichVersionAsync_ManyVersionsOfOneRepo_CostOneListCall()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("13.0.4", "13.0.3", "13.0.2"));
        var source = MakeSource();

        foreach (var version in new[] { "13.0.4", "13.0.3", "13.0.2" })
        {
            await Assert.That(await enricher.EnrichVersionAsync(source, version, null, CancellationToken.None))
                .IsNotNull();
        }

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>
    /// A private repository answers differently per token, so two tokens must not share a cache entry.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_DifferentCredentials_DoNotShareTheCachedList()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0"));

        await enricher.EnrichVersionAsync(
            MakeSource(credential: new AuthCredential("token-a", CredentialScheme.BearerToken)),
            "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(
            MakeSource(credential: new AuthCredential("token-b", CredentialScheme.BearerToken)),
            "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    /// <summary>The enricher is a singleton, so in a long-running process the cache outlives the scan.</summary>
    [Test]
    public async Task EnrichVersionAsync_CachedListExpires_RefetchesIt()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var (enricher, handler, _) = CreateEnricherWithLogger(time);
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0"));
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        time.Advance(GitHubReleasesEnricher.CacheDuration + TimeSpan.FromSeconds(1));
        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    /// <summary>
    /// The key holds a repository URL from user data, so without a bound the cache grows at a rate an
    /// untrusted party chooses.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_CacheAtCapacity_EvictsRatherThanGrowing()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0"));

        for (var i = 0; i <= GitHubReleasesEnricher.MaxCacheEntries; i++)
            await enricher.EnrichVersionAsync(MakeSource($"owner/repo{i}"), "1.0.0", null, CancellationToken.None);

        var callsBefore = handler.SentRequests.Count;
        await enricher.EnrichVersionAsync(MakeSource("owner/repo0"), "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(callsBefore + 1);
    }

    /// <summary>
    /// A missing repository stays missing for the window, so each later version fails from the cache
    /// rather than spending another list call on it.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_RepositoryNotFound_IsCachedAcrossVersions()
    {
        var (enricher, handler) = CreateEnricher();
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();
        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>Cached, one bad token would report "no release notes" for every version of the repository.</summary>
    [Test]
    public async Task EnrichVersionAsync_TerminalListFailure_IsNotCached()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, HttpStatusCode.Unauthorized, string.Empty);
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();
        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_SuccessfulList_IsCachedAcrossVersions()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0", "2.0.0"));
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }
}
