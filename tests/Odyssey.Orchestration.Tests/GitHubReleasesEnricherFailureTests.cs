using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Scanner;
using System.Net;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherFailureTests
{
    [Test]
    public async Task EnrichVersionAsync_WireLevelFailure_ThrowsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        var reset = new HttpRequestException("connection reset");
        handler.ThrowFor(ListUrl, reset);

        var transient = await Assert.ThrowsAsync<TransientHttpRequestException>(
            () => enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None));

        await Assert.That(transient!.Message).Contains("release list for owner/repo");
        await Assert.That(transient.InnerException).IsSameReferenceAs(reset);
    }

    /// <summary>The message names the tag as it went on the wire, never the raw manifest text.</summary>
    [Test]
    public async Task EnrichVersionAsync_WireLevelFailureOnTagLookup_ThrowsTransientNamingTheEscapedTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.ThrowFor("releases/tags/", new HttpRequestException("connection reset"));

        var transient = await Assert.ThrowsAsync<TransientHttpRequestException>(
            () => enricher.EnrichVersionAsync(MakeSource(), "1.0\n.0", null, CancellationToken.None));

        await Assert.That(transient!.Message).Contains("release tag lookup for owner/repo 1.0%0A.0");
    }

    [Test]
    public async Task EnrichVersionAsync_TagLookupRefused_LogsTheEscapedTag()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/", HttpStatusCode.Unauthorized, string.Empty);

        await enricher.EnrichVersionAsync(MakeSource(), "1.0\n.0", null, CancellationToken.None);

        var refusals = logger.Debugs.Where(message => message.Contains("not retrying")).ToList();
        await Assert.That(refusals).IsNotEmpty();
        await Assert.That(refusals).All(message => message.Contains("%0A") && !message.Contains('\n'))
            .Because("a newline in a tag would forge a line in a text log sink");
    }

    [Test]
    public async Task EnrichVersionAsync_UserCancellation_Propagates()
    {
        var (enricher, _) = CreateEnricher();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(() => enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task EnrichVersionAsync_HttpTimeout_ThrowsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        handler.ThrowFor(ListUrl, new TaskCanceledException("timed out"));

        await Assert.That(() => enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("the caller's token is not cancelled, so the cancel is the HttpClient timeout");
    }

    [Test]
    public async Task EnrichVersionAsync_OversizedReleaseList_IsTerminalAndSaysWhy()
    {
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.ThrowFor(
            ListUrl, new ResponseTooLargeException("https://api.github.com/repos/owner/repo/releases", 1024, 2048));

        const string version = "1.0.0-oversized";
        var failure = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None))
            .ThrowsExactly<ResponseTooLargeException>();

        await Assert.That(failure!.Message).Contains("byte limit");
        var endings = activities
            .Where(activity => activity.GetTagItem("version")?.ToString() == version)
            .Select(activity => activity.GetTagItem("enrichment.miss")?.ToString());
        await Assert.That(endings).Contains("unreachable")
            .Because("the listener hears every test's spans, so only this test asks for this version");
    }

    [Test]
    [Arguments("X-RateLimit-Remaining", "0")]
    [Arguments("Retry-After", "60")]
    public async Task EnrichVersionAsync_ForbiddenWithARateLimitSignal_ThrowsTransient(string header, string headerValue)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, HttpStatusCode.Forbidden, string.Empty,
            new Dictionary<string, string> { [header] = headerValue });

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("GitHub signals a spent quota as a 403 with X-RateLimit-Remaining: 0, and its secondary limit as a 403 "
                + "with Retry-After while the quota is untouched");
    }

    [Test]
    [Arguments(HttpStatusCode.TooManyRequests, "X-RateLimit-Remaining", "42")]
    [Arguments(HttpStatusCode.InternalServerError, "X-RateLimit-Remaining", "42")]
    public async Task EnrichVersionAsync_TransientListFailure_Throws(
        HttpStatusCode status, string header, string headerValue)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, status, string.Empty,
            new Dictionary<string, string> { [header] = headerValue });

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    /// <summary>
    /// GitHub lists a repository with no releases as an empty page, so a 404 is a repository that is gone,
    /// or hidden from this credential.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_RepositoryNotFound_Throws()
    {
        var (enricher, _) = CreateEnricher();

        var failure = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(failure!.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// A missing, expired or under-scoped token is our gap; "no-source" would claim the repository publishes nothing.
    /// </summary>
    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task EnrichVersionAsync_TerminalListFailure_TagsTheSpanUnreachable(HttpStatusCode status)
    {
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, status, string.Empty,
            new Dictionary<string, string> { ["X-RateLimit-Remaining"] = "57" });

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(activities.Select(activity => activity.GetTagItem("enrichment.miss")?.ToString()))
            .Contains("unreachable");
    }

    [Test]
    public async Task EnrichVersionAsync_TransientTagLookupFailure_Throws()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/", HttpStatusCode.TooManyRequests, string.Empty);

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    /// <summary>
    /// Malformed JSON is terminal, and it is the source failing rather than this version having no notes.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_MalformedListJson_ThrowsInvalidData()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, "{ not json");

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<InvalidDataException>();
    }
}
