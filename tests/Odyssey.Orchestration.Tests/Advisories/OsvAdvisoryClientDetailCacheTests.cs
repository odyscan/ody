using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Advisories.Tests.OsvAdvisoryClientSetup;

namespace Odyssey.Orchestration.Advisories.Tests;

public sealed class OsvAdvisoryClientDetailCacheTests
{
    /// <summary>A cache that never expires and exposes its entries for assertions.</summary>
    private sealed class RecordingDetailCache : IAdvisoryDetailCache
    {
        public Dictionary<string, SecurityAdvisory> Entries { get; } = new(StringComparer.Ordinal);

        public bool TryGet(string id, out SecurityAdvisory advisory) => Entries.TryGetValue(id, out advisory!);

        public void Set(string id, SecurityAdvisory advisory) => Entries[id] = advisory;
    }

    [Test]
    public async Task QueryAsync_CachedDetail_IsNotRehydrated()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-cached"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-cached",
            """{"id":"GHSA-cached","summary":"Once","severity":[{"type":"CVSS_V3","score":"7.5"}],"affected":[]}""");
        var cache = new RecordingDetailCache();
        var client = CreateClient(handler, cache);

        await client.QueryAsync([Lodash], CancellationToken.None);
        var second = await client.QueryAsync([Lodash], CancellationToken.None);

        var hydrations = handler.SentRequests.Count(r => r.RequestUri!.ToString().Contains("v1/vulns/"));
        await Assert.That(hydrations).IsEqualTo(1)
            .Because("the second run reads the detail from the cache");
        await Assert.That(second[0].Advisories[0].Summary).IsEqualTo("Once");
    }

    [Test]
    public async Task QueryAsync_FailedHydration_IsNotCached()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-retry"}]}]}""");
        var cache = new RecordingDetailCache();
        var client = CreateClient(handler, cache);

        await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(cache.Entries).IsEmpty()
            .Because("with no detail response, hydration falls back to id and url, and that fallback must not stop the next run retrying");
    }

    [Test]
    public async Task QueryAsync_DetailNotFoundWithAJsonBody_KeepsTheFindingAndCachesNothing()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{FlaggedId}}"}]}]}""");
        handler.AddResponse(
            $"v1/vulns/{FlaggedId}", HttpStatusCode.NotFound, """{"code":5,"message":"Bug not found."}""");
        var cache = new RecordingDetailCache();
        var client = CreateClient(handler, cache);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories.Single().Id).IsEqualTo(FlaggedId);
        await Assert.That(cache.Entries).IsEmpty()
            .Because("OSV's real 404 body is JSON, so it parses, and only the status says there is no detail");
    }

    [Test]
    public async Task QueryAsync_DetailTimesOut_KeepsTheFindingAndCachesNothing()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{FlaggedId}}"}]}]}""");
        handler.ThrowFor($"v1/vulns/{FlaggedId}", new TaskCanceledException("timed out"));
        var cache = new RecordingDetailCache();
        var logger = new CapturingLogger<OsvAdvisoryClient>();
        var client = new OsvAdvisoryClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.osv.dev/") }, logger, cache);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        var advisory = results[0].Advisories.Single();
        await Assert.That(advisory.Id).IsEqualTo(FlaggedId);
        await Assert.That(advisory.Url).IsEqualTo($"https://osv.dev/vulnerability/{FlaggedId}");
        await Assert.That(cache.Entries).IsEmpty();
        await Assert.That(logger.Messages(LogLevel.Error)).IsEmpty()
            .Because("a timeout is an expected miss, so it is a warning rather than the unexpected-failure error");
    }

    [Test]
    public async Task QueryAsync_UnexpectedErrorDuringOneDetailLookup_KeepsTheFindingWithoutDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{FlaggedId}}"}]}]}""");
        var client = CreateClient(handler, new ThrowingDetailCache());

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        var advisory = results[0].Advisories.Single();
        await Assert.That(advisory.Id).IsEqualTo(FlaggedId)
            .Because("Parallel.ForEachAsync cancels every sibling on the first unhandled error, so one bad advisory would fail the whole query");
        await Assert.That(advisory.Summary).IsEmpty();
    }

    private sealed class ThrowingDetailCache : IAdvisoryDetailCache
    {
        public bool TryGet(string id, out SecurityAdvisory advisory) =>
            throw new InvalidOperationException("cache is broken");

        public void Set(string id, SecurityAdvisory advisory) { }
    }
}
