using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using System.Net;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherCacheTests
{
    /// <summary>
    /// Every version of a dependency reads the same file, so without a cache a 31-version upgrade
    /// downloads one changelog 31 times.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_ChangelogFetched_IsCachedAcrossVersions()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "0.9.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>
    /// No changelog at any path costs a request per candidate per version. Safe to cache, because a
    /// transient answer throws instead of returning null.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_RepositoryWithNoChangelog_CachesTheMiss()
    {
        var (enricher, handler) = CreateEnricher();
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        var candidatesTried = handler.SentRequests.Count;
        await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None);

        await Assert.That(candidatesTried).IsGreaterThan(1);
        await Assert.That(handler.SentRequests.Count).IsEqualTo(candidatesTried);
    }

    /// <summary>
    /// A rate limit is the one answer that must not stick: caching it would report "no changelog" for
    /// every remaining version of the repository until the window closed.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_TransientFailure_IsNotCached()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", HttpStatusCode.TooManyRequests, string.Empty);
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    /// <summary>
    /// A private repository answers differently per token, so two tokens must not share a cache entry.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_DifferentCredentials_DoNotShareTheCachedChangelog()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));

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
    public async Task EnrichVersionAsync_CachedChangelogExpires_RefetchesIt()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var (enricher, handler) = CreateEnricher(time);
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        time.Advance(GitHubChangelogEnricher.CacheDuration + TimeSpan.FromSeconds(1));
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
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));

        for (var i = 0; i <= GitHubChangelogEnricher.MaxCacheEntries; i++)
        {
            await enricher.EnrichVersionAsync(
                MakeSource(url: $"https://github.com/owner/repo{i}"), "1.0.0", null, CancellationToken.None);
        }

        var callsBefore = handler.SentRequests.Count;
        await enricher.EnrichVersionAsync(
            MakeSource(url: "https://github.com/owner/repo0"), "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(callsBefore + 1);
    }

    /// <summary>GitHub treats owner and repository case-insensitively, so two spellings cost one fetch.</summary>
    [Test]
    public async Task EnrichVersionAsync_RepositorySpeltInAnotherCase_SharesOneCacheEntry()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));

        await enricher.EnrichVersionAsync(
            MakeSource(url: "https://github.com/Owner/Repo"), "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(
            MakeSource(url: "https://github.com/owner/repo"), "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>
    /// A 404 stays true until someone writes the file; a 401 or plain 403 stops being true when a token or
    /// permission changes. Only the 404 is cached.
    /// </summary>
    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task EnrichVersionAsync_CredentialCannotReadTheCandidate_IsNotCached(HttpStatusCode status)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", status, string.Empty);
        var source = MakeSource(
            credential: new AuthCredential("token", CredentialScheme.BearerToken));

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();
        var candidatesTried = handler.SentRequests.Count;
        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(candidatesTried).IsGreaterThan(1);
        await Assert.That(handler.SentRequests.Count).IsEqualTo(candidatesTried * 2);
    }

    /// <summary>
    /// Each line costs roughly 40 bytes beyond its characters, so a file of very short lines is mostly line
    /// objects. Past the bound the changelog is still served, just not cached.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_ChangelogWithTooManyLines_IsServedButNotCached()
    {
        var (enricher, handler) = CreateEnricher();
        var filler = string.Join('\n', Enumerable.Repeat("x", GitHubChangelogEnricher.MaxCacheableLines + 1));
        handler.AddResponse("CHANGELOG.md", $"# Changelog\n\n## [1.0.0] - 2024-01-01\n- Initial release\n{filler}");
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    /// <summary>Characters are bounded apart from lines, since either alone can be the whole cost.</summary>
    [Test]
    public async Task EnrichVersionAsync_ChangelogTooLargeToHold_IsServedButNotCached()
    {
        var (enricher, handler) = CreateEnricher();
        var body = new string('x', GitHubChangelogEnricher.MaxCacheableChars + 1);
        handler.AddResponse("CHANGELOG.md", $"# Changelog\n\n## [1.0.0] - 2024-01-01\n{body}");
        var source = MakeSource();

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_ChangelogAsBigAsAngulars_IsCached()
    {
        const int angularsChangelogChars = 1_100_000;
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", $"# Changelog\n\n## [1.0.0] - 2024-01-01\n{new string('x', angularsChangelogChars)}");
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1)
            .Because("a workspace with a dozen Angular packages read this file 2,710 times in one scan");
    }

    [Test]
    public async Task EnrichVersionAsync_ChangelogWithinTheCacheableBound_IsStillCached()
    {
        var (enricher, handler) = CreateEnricher();
        var filler = string.Join('\n', Enumerable.Repeat("x", GitHubChangelogEnricher.MaxCacheableLines - 10));
        handler.AddResponse("CHANGELOG.md", $"# Changelog\n\n## [1.0.0] - 2024-01-01\n- Initial release\n{filler}");
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }
}
