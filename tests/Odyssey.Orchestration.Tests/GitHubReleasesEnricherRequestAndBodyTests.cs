using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security;
using System.Text.Json;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherRequestAndBodyTests
{
    /// <summary>A draft's tag need not exist in the repository, so its body is not this version's notes.</summary>
    [Test]
    public async Task EnrichVersionAsync_DraftRelease_IsNotUsed()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(new[] { MakeRelease("13.0.4", draft: true) }));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "13.0.4", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments(" \n ")]
    [Arguments("&nbsp;")]
    [Arguments("\u00A0")]
    [Arguments("&#160;")]
    [Arguments("&#8203;")]
    [Arguments("​ ‌‍\n﻿")]
    public async Task EnrichVersionAsync_ReleaseWithBlankBody_ReturnsNullAndLogsIt(string body)
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(new[] { MakeRelease("1.0.0", body: body) }));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(ReleaseMisses(logger).SingleOrDefault()).IsNotNull().And.Contains("1.0.0");
    }

    [Test]
    [Arguments("Fixed &amp; improved")]
    [Arguments("&nbsp;Fixed&nbsp;")]
    public async Task EnrichVersionAsync_BodyWithTextAndEntities_IsStoredUndecoded(string body)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(new[] { MakeRelease("1.0.0", body: body) }));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(body);
    }

    [Test]
    [Arguments("https://gitlab.com/owner/repo")]
    [Arguments("not-a-url")]
    public async Task EnrichVersionAsync_UrlThatIsNotAGitHubRepo_ReturnsNull(string url)
    {
        var (enricher, _) = CreateEnricher();

        var result = await enricher.EnrichVersionAsync(MakeSource(url), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    [Arguments("git@github.com:owner/repo.git")]
    [Arguments("owner/repo")]
    [Arguments("https://api.github.com/repos/owner/repo/releases")]
    public async Task EnrichVersionAsync_AlternateRepoUrlForm_ParsedCorrectly(string url)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0"));

        var result = await enricher.EnrichVersionAsync(MakeSource(url), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).IsEqualTo("Notes for 1.0.0");
    }

    [Test]
    public async Task EnrichVersionAsync_BearerCredential_SetsAuthorizationHeader()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0"));
        var credential = new AuthCredential("secret-token", CredentialScheme.BearerToken);

        await enricher.EnrichVersionAsync(MakeSource(credential: credential), "1.0.0", null, CancellationToken.None);

        var sentRequest = handler.SentRequests[0];
        await Assert.That(sentRequest.Headers.Authorization).IsNotNull();
        await Assert.That(sentRequest.Headers.Authorization!.Scheme).IsEqualTo("Bearer");
        await Assert.That(sentRequest.Headers.Authorization.Parameter).IsEqualTo("secret-token");
    }

    /// <summary>
    /// The direct lookup is where a caller's version reaches a URL, and "." or ".." can arrive as the whole segment.
    /// </summary>
    [Test]
    [Arguments("../../../evil", "releases/tags/..%2F..%2F..%2Fevil")]
    [Arguments("1.0.0?x=1", "releases/tags/1.0.0%3Fx%3D1")]
    [Arguments("1.0.0#frag", "releases/tags/1.0.0%23frag")]
    [Arguments("core/1.2.3", "releases/tags/core%2F1.2.3")]
    public async Task EnrichVersionAsync_CraftedVersion_StaysOneTagSegment(string version, string expectedPath)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());

        await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        var tagRequests = handler.SentRequests
            .Select(request => request.RequestUri!)
            .Where(uri => uri.AbsoluteUri.Contains("releases/tags/", StringComparison.Ordinal))
            .ToList();

        await Assert.That(tagRequests).IsNotEmpty();
        foreach (var uri in tagRequests)
        {
            await Assert.That(uri.AbsoluteUri)
                .StartsWith("https://api.github.com/repos/owner/repo/releases/tags/");
            await Assert.That(uri.Query).IsEmpty();
            await Assert.That(uri.Fragment).IsEmpty();
        }

        await Assert.That(tagRequests.Select(uri => uri.AbsoluteUri))
            .Contains($"https://api.github.com/repos/owner/repo/{expectedPath}");
    }

    /// <summary>
    /// A relative segment cannot be made safe, so it is refused. Uri strips dot segments from the sent URL, so a
    /// sent ".." would read ".../releases/"; only the usable "v" spelling may follow the list request.
    /// </summary>
    [Test]
    [Arguments("..")]
    [Arguments(".")]
    public async Task EnrichVersionAsync_RelativeSegmentVersion_IsRefusedRatherThanRequested(string version)
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());

        await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(logger.Warnings)
            .Contains(warning => warning.Contains(UriPathSegmentExtensions.UnusableSegmentMessage(version)));
        await Assert.That(handler.SentRequests.Skip(1).Select(request => request.RequestUri!.AbsolutePath))
            .IsEquivalentTo([$"/repos/owner/repo/releases/tags/v{version}"]);
    }

    [Test]
    public async Task EnrichVersionAsync_OrdinaryVersion_TagSegmentIsUnescaped()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0-beta.1", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Select(request => request.RequestUri!.AbsoluteUri))
            .Contains("https://api.github.com/repos/owner/repo/releases/tags/1.0.0-beta.1");
    }
}
