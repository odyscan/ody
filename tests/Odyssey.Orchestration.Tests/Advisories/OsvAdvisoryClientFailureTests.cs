using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Advisories.Tests.OsvAdvisoryClientSetup;

namespace Odyssey.Orchestration.Advisories.Tests;

public sealed class OsvAdvisoryClientFailureTests
{
    /// <summary>
    /// Refusing an oversized detail body must not cost the finding: the batch call already proved the version
    /// is affected.
    /// </summary>
    [Test]
    public async Task QueryAsync_OversizedAdvisoryDetail_KeepsTheFindingWithoutDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-1234-5678-90ab"}]}]}""");
        handler.AddResponse(
            "v1/vulns/GHSA-1234-5678-90ab",
            $$"""{"id":"GHSA-1234-5678-90ab","summary":"{{new string('x', 4096)}}"}""");

        var client = CreateBoundedClient(handler, maxResponseBytes: 512);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
        await Assert.That(results[0].Advisories[0].Id).IsEqualTo("GHSA-1234-5678-90ab");
        await Assert.That(results[0].Advisories[0].Summary).IsEmpty();
        await Assert.That(results[0].Advisories[0].Url).Contains("GHSA-1234-5678-90ab");
    }

    /// <summary>
    /// An oversized batch response leaves every package in the batch not checked, rather than one advisory
    /// without its detail.
    /// </summary>
    [Test]
    public async Task QueryAsync_OversizedQuerybatch_ReportsNotChecked()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "v1/querybatch",
            $$"""{"results":[{"vulns":[{"id":"GHSA-{{new string('a', 4096)}}"}]}]}""");

        var client = CreateBoundedClient(handler, maxResponseBytes: 512);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsFalse();
        await Assert.That(results[0].Advisories).IsEmpty();
    }

    [Test]
    public async Task QueryAsync_AdvisoryDetailIsJsonNull_KeepsTheFindingWithoutDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-1234-5678-90ab"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-1234-5678-90ab", "null");

        var results = await CreateClient(handler).QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories.Count).IsEqualTo(1)
            .Because("a detail body that reads as null still keeps the finding the batch call proved");
        await Assert.That(results[0].Advisories[0].Id).IsEqualTo("GHSA-1234-5678-90ab");
        await Assert.That(results[0].Advisories[0].Summary).IsEmpty();
    }

    private static OsvAdvisoryClient CreateBoundedClient(
        FakeHttpMessageHandler handler, int maxResponseBytes)
    {
        var bounded = new BoundedResponseHandler(NullLogger<BoundedResponseHandler>.Instance, maxResponseBytes) { InnerHandler = handler };
        return new OsvAdvisoryClient(
            new HttpClient(bounded) { BaseAddress = new Uri("https://api.osv.dev/") },
            NullLogger<OsvAdvisoryClient>.Instance,
            detailCache: null);
    }

    [Test]
    public async Task QueryAsync_BatchFails_AllUnavailable()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", HttpStatusCode.InternalServerError, "boom");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash, Express], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(2);
        await Assert.That(results[0].Checked).IsFalse();
        await Assert.That(results[1].Checked).IsFalse();
    }

    [Test]
    public async Task QueryAsync_BatchTimesOut_AllUnavailable()
    {
        var handler = new FakeHttpMessageHandler();
        handler.ThrowFor("v1/querybatch", new TaskCanceledException("timed out"));
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash, Express], CancellationToken.None);

        await Assert.That(results.Select(r => r.Checked)).IsEquivalentTo([false, false])
            .Because("a TaskCanceledException the caller did not ask for is HttpClient's own timeout");
    }

    [Test]
    [Arguments(typeof(HttpRequestException))]
    [Arguments(typeof(JsonException))]
    [Arguments(typeof(NotSupportedException))]
    [Arguments(typeof(InvalidOperationException))]
    public async Task QueryAsync_BatchFailsWithARecoverableError_AllUnavailable(Type exceptionType)
    {
        var handler = new FakeHttpMessageHandler();
        handler.ThrowFor("v1/querybatch", (Exception)Activator.CreateInstance(exceptionType)!);
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash, Express], CancellationToken.None);

        await Assert.That(results.Select(r => r.Checked)).IsEquivalentTo([false, false]);
    }

    [Test]
    public async Task QueryAsync_HydrationFails_KeepsFindingWithoutDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-nodetail"}]}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[0].Advisories.Count).IsEqualTo(1)
            .Because("the id from the batch is known even when its detail 404s");
        await Assert.That(results[0].Advisories[0].Id).IsEqualTo("GHSA-nodetail");
        await Assert.That(results[0].Advisories[0].Url).IsEqualTo("https://osv.dev/vulnerability/GHSA-nodetail");
    }

    /// <summary>
    /// The feed named this version affected but gave no advisory id. Dropping the entry would mark a
    /// vulnerable version clean, so the query is reported not checked.
    /// </summary>
    [Test]
    [Arguments("\"  \"")]
    [Arguments("\"\"")]
    [Arguments("null")]
    public async Task QueryAsync_BlankVulnId_ReportsNotCheckedRatherThanClean(string idJson)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":{{idJson}}}]}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Checked).IsFalse();
        await Assert.That(results[0].Advisories).IsEmpty();
    }

    [Test]
    public async Task QueryAsync_TruncatedResults_ReportsUnavailableNotClean()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash, Express], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(2);
        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[1].Checked).IsFalse()
            .Because("two queries were sent and one result came back, and the missing one must never read as clean");
    }

    [Test]
    public async Task QueryAsync_CallerCancelsDuringHydration_Throws()
    {
        using var caller = new CancellationTokenSource();
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{FlaggedId}}"}]}]}""");
        handler.AddResponse($"v1/vulns/{FlaggedId}", $$"""{"id":"{{FlaggedId}}","summary":"x"}""");
        handler.CancelAfter("v1/vulns/", caller);
        var client = CreateClient(handler);

        await Assert.That(async () => await client.QueryAsync([Lodash], caller.Token))
            .Throws<OperationCanceledException>();
    }
}
