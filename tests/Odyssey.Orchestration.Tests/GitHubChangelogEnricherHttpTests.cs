using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Scanner;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Enrichers.Tests.Fakes;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherHttpTests
{
    /// <summary>
    /// An oversized file is the same size next scan, so it is terminal, not transient: the enricher skips that
    /// candidate and carries on.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_OversizedCandidate_IsSkippedRatherThanEscaping()
    {
        var enricher = CreateEnricherWith(new ThrowingHttpMessageHandler(
            () => new ResponseTooLargeException(
                "https://raw.githubusercontent.com/owner/repo/CHANGELOG.md", 1024, 2048)));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    /// <summary>
    /// An unclassified failure is still the source failing, not this version lacking notes, so it reaches the
    /// scan and counts against the source's health.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_UnclassifiedFailure_Throws()
    {
        var enricher = CreateEnricherWith(new ThrowingHttpMessageHandler(
            () => new InvalidOperationException("unexpected")));

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .ThrowsExactly<InvalidOperationException>();
    }

    [Test]
    public async Task EnrichVersionAsync_TightensTheResponseCapToTheChangelogLimit()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        var cap = handler.SentRequests[0].MaxResponseBytes();
        await Assert.That(cap).IsEqualTo(GitHubChangelogEnricher.MaxChangelogBytes);
    }

    /// <summary>
    /// A long-lived project's whole <c>CHANGELOG.md</c> must fit under the cap; a tight cap would refuse the
    /// popular dependencies the reports are for.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_MegabyteChangelog_StillEnriches()
    {
        var handler = new FakeHttpMessageHandler();
        var bounded = new BoundedResponseHandler(NullLogger<BoundedResponseHandler>.Instance, int.MaxValue)
        {
            InnerHandler = handler
        };
        var enricher = CreateEnricherWith(bounded);
        var padding = string.Join('\n', Enumerable.Repeat("- an older entry that is no longer relevant", 25_000));
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release") + "\n" + padding);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("## [1.0.0] - 2024-01-01\n- Initial release");
    }

    [Test]
    public async Task EnrichVersionAsync_RateLimited429_ThrowsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.TooManyRequests, string.Empty);
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("raw.githubusercontent.com rate-limits with 429, which must not read as \"no changelog\"");
    }

    [Test]
    public async Task EnrichVersionAsync_RateLimited403_ThrowsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.Forbidden, string.Empty,
            new Dictionary<string, string> { ["X-RateLimit-Remaining"] = "0" });
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task EnrichVersionAsync_AnonymousRateLimited_WarnsThatATokenRaisesTheLimit()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.TooManyRequests, string.Empty);

        await Assert.That(async () =>
                await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        await Assert.That(logger.Warnings.Single()).Contains("rate-limited an anonymous request")
            .Because("the changelog fetch spends the same anonymous quota as the releases API, so it must say why notes are empty");
    }

    [Test]
    public async Task EnrichVersionAsync_RetryAfter_IsCountedFromTheInjectedClock()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var (enricher, handler) = CreateEnricher(new FakeTimeProvider(now));
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.TooManyRequests, string.Empty,
            new Dictionary<string, string> { ["Retry-After"] = "60" });

        var transient = await Assert.ThrowsAsync<TransientHttpRequestException>(
            () => enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None));

        await Assert.That(transient!.RetryAfter).IsEqualTo(now.AddSeconds(60));
    }

    [Test]
    public async Task EnrichVersionAsync_ServerError500_ThrowsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.InternalServerError, string.Empty);
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task EnrichVersionAsync_SecondaryRateLimit403WithRetryAfter_ThrowsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("raw.githubusercontent.com", HttpStatusCode.Forbidden, string.Empty,
            new Dictionary<string, string> { ["Retry-After"] = "60", ["X-RateLimit-Remaining"] = "42" });
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("GitHub's secondary limit is a 403 with Retry-After while X-RateLimit-Remaining can still be non-zero");
    }

    [Test]
    public async Task EnrichVersionAsync_NetworkFailure_ThrowsTransient()
    {
        var enricher = CreateEnricherWith(
            new ThrowingHttpMessageHandler(() => new HttpRequestException("connection reset")));
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("a wire-level failure (DNS, reset, TLS) hits every candidate file the same way");
    }

    [Test]
    public async Task EnrichVersionAsync_HttpTimeout_ThrowsTransient()
    {
        var enricher = CreateEnricherWith(
            new ThrowingHttpMessageHandler(() => new TaskCanceledException("timed out")));
        var source = MakeSource();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("the caller's token is not cancelled, so the TaskCanceledException is the HttpClient timeout");
    }

    [Test]
    public async Task EnrichVersionAsync_UserCancellation_Propagates()
    {
        var enricher = CreateEnricherWith(
            new ThrowingHttpMessageHandler(() => new HttpRequestException("unused")));
        var source = MakeSource();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await enricher.EnrichVersionAsync(source, "1.0.0", null, cts.Token))
            .Throws<OperationCanceledException>();
    }
}
