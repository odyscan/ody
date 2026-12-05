using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Telemetry;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherRateLimitTests
{
    [Test]
    public async Task EnrichVersionAsync_RetryAfterOnTheList_IsCountedFromTheInjectedClock()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var (enricher, handler, _) = CreateEnricherWithLogger(new FakeTimeProvider(now));
        handler.AddResponse(ListUrl, HttpStatusCode.TooManyRequests, string.Empty,
            new Dictionary<string, string> { ["Retry-After"] = "60" });

        var transient = await Assert.ThrowsAsync<TransientHttpRequestException>(
            () => enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None));

        await Assert.That(transient!.RetryAfter).IsEqualTo(now.AddSeconds(60));
    }

    [Test]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    public async Task EnrichVersionAsync_AnonymousRateLimited_WarnsThatATokenRaisesTheLimit(HttpStatusCode status)
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, status, string.Empty,
            new Dictionary<string, string> { ["X-RateLimit-Remaining"] = "0" });

        await Assert.ThrowsAsync<TransientHttpRequestException>(async () =>
            await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None));

        await Assert.That(logger.Warnings.Single()).Contains("rate-limited an anonymous request")
            .Because("GitHub says the cap is hit as a drained-quota 403 or a 429");
    }

    [Test]
    public async Task EnrichVersionAsync_AnonymousServerError_SaysNothingAboutRateLimits()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, HttpStatusCode.BadGateway, string.Empty);

        await Assert.ThrowsAsync<TransientHttpRequestException>(async () =>
            await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None));

        await Assert.That(logger.Warnings).IsEmpty().Because("a token would not have prevented a bad gateway");
    }

    [Test]
    [Arguments(null, "anonymous")]
    [Arguments("ghp_abc", "authenticated")]
    public async Task EnrichVersionAsync_RateLimited_CountsItByWhetherTheRequestWasAuthenticated(
        string? token, string expectedOutcome)
    {
        var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.GitHubEnrichmentRateLimits);
        using (outcomes)
        {
            var (enricher, handler) = CreateEnricher();
            handler.AddResponse(ListUrl, HttpStatusCode.Forbidden, string.Empty,
                new Dictionary<string, string> { ["X-RateLimit-Remaining"] = "0" });
            var source = MakeSource(credential: token is null
                ? AuthCredential.None
                : new AuthCredential(token, CredentialScheme.BearerToken));

            await Assert.ThrowsAsync<TransientHttpRequestException>(async () =>
                await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None));

            await Assert.That(outcomes).Contains(expectedOutcome)
                .Because("a log line cannot be aggregated, and the anonymous share shows whether a token reaches GitHub");
        }
    }

    [Test]
    public async Task EnrichVersionAsync_AuthenticatedRateLimited_IsDebugNotAWarning()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, HttpStatusCode.Forbidden, string.Empty,
            new Dictionary<string, string> { ["X-RateLimit-Remaining"] = "0" });
        var source = MakeSource(credential: new AuthCredential("ghp_abc", CredentialScheme.BearerToken));

        await Assert.ThrowsAsync<TransientHttpRequestException>(async () =>
            await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None));

        await Assert.That(logger.Warnings).IsEmpty();
        await Assert.That(logger.Messages(LogLevel.Debug))
            .Contains(m => m.Contains("rate-limited an authenticated request"));
    }

    [Test]
    public async Task EnrichVersionAsync_TagLookupRateLimitedAnonymously_Warns()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/", HttpStatusCode.TooManyRequests, string.Empty);

        await Assert.ThrowsAsync<TransientHttpRequestException>(async () =>
            await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None));

        await Assert.That(logger.Warnings.Single()).Contains("rate-limited an anonymous request")
            .Because("the per-tag lookup is a second GitHub read on the same quota");
    }

    /// <summary>
    /// A 403 with budget remaining is a real forbidden: nothing to retry, and the source's failure, so it is
    /// thrown for the scan to count against the source.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_Forbidden403WithBudgetRemaining_ThrowsNamingTheCredential()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, HttpStatusCode.Forbidden, string.Empty,
            new Dictionary<string, string> { ["X-RateLimit-Remaining"] = "57" });

        var failure = await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<HttpRequestException>();

        await Assert.That(failure!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(failure.Message).Contains("credential");
    }
}
