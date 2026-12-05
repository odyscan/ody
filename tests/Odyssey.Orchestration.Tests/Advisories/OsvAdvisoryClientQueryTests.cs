using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Advisories.Tests.OsvAdvisoryClientSetup;

namespace Odyssey.Orchestration.Advisories.Tests;

public sealed class OsvAdvisoryClientQueryTests
{
    [Test]
    public async Task QueryAsync_NoQueries_MakesNoCalls()
    {
        var handler = new FakeHttpMessageHandler();
        var client = CreateClient(handler);

        var results = await client.QueryAsync([], CancellationToken.None);

        await Assert.That(results).IsEmpty();
        await Assert.That(handler.SentRequests).IsEmpty();
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task QueryAsync_AdvisoryIdIsARelativeSegment_IsNotHydrated(string advisoryId)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{advisoryId}}"}]}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1)
            .Because("the feed controls the advisory id and it lands in a request path, so only the batch call is sent");
        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
        await Assert.That(results[0].Advisories[0].Id).IsEqualTo(advisoryId);
    }

    [Test]
    public async Task QueryAsync_OrdinaryAdvisoryId_IsHydrated()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-1234-5678-90ab"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-1234-5678-90ab", """{"id":"GHSA-1234-5678-90ab","summary":"x"}""");
        var client = CreateClient(handler);

        await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(2)
            .Because("the guard must not pass by refusing every id");
    }

    [Test]
    public async Task QueryAsync_CleanPackage_ReturnsCheckedCleanWithoutHydrating()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[0].Advisories).IsEmpty();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task QueryAsync_VulnerablePackage_HydratesFullDetail()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-aaaa-bbbb-cccc"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-aaaa-bbbb-cccc",
            """{"id":"GHSA-aaaa-bbbb-cccc","summary":"Prototype pollution","severity":[{"type":"CVSS_V3","score":"9.8"}],"affected":[{"ranges":[{"events":[{"introduced":"0"},{"fixed":"4.17.21"}]}]}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
        var advisory = results[0].Advisories[0];
        await Assert.That(advisory.Id).IsEqualTo("GHSA-aaaa-bbbb-cccc");
        await Assert.That(advisory.Summary).IsEqualTo("Prototype pollution")
            .Because("querybatch returns only the id, and hydration fills in the rest");
        await Assert.That(advisory.Severity).IsEqualTo("Critical");
        await Assert.That(advisory.CvssScore).IsEqualTo(9.8)
            .Because("a numeric score becomes its band and also fills CvssScore, so every consumer shows the same value");
        await Assert.That(advisory.FixedVersion).IsEqualTo("4.17.21");
        await Assert.That(advisory.Url).IsEqualTo("https://osv.dev/vulnerability/GHSA-aaaa-bbbb-cccc");
    }

    [Test]
    public async Task QueryAsync_SameAdvisoryAcrossPackages_HydratesOnce()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch",
            """{"results":[{"vulns":[{"id":"GHSA-dup"}]},{"vulns":[{"id":"GHSA-dup"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-dup",
            """{"id":"GHSA-dup","summary":"Shared","severity":[{"type":"CVSS_V3","score":"7.5"}],"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash, Express], CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(2);
        await Assert.That(results[0].Advisories[0].Id).IsEqualTo("GHSA-dup");
        await Assert.That(results[1].Advisories[0].Id).IsEqualTo("GHSA-dup");
        var hydrations = handler.SentRequests.Count(r => r.RequestUri!.ToString().Contains("v1/vulns/"));
        await Assert.That(hydrations).IsEqualTo(1);
    }

    [Test]
    public async Task QueryAsync_MoreThanBatchLimit_SplitsIntoBoundedChunks()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{}]}""");
        var client = CreateClient(handler);

        var queries = Enumerable.Range(0, 1001)
            .Select(i => new OsvAdvisoryQuery("npm", $"pkg-{i}", "1.0.0"))
            .ToList();

        await client.QueryAsync(queries, CancellationToken.None);

        var batchCalls = handler.SentRequests.Count(r => r.RequestUri!.ToString().Contains("v1/querybatch"));
        await Assert.That(batchCalls).IsEqualTo(2)
            .Because("OSV takes at most 1000 queries per batch");
    }

    [Test]
    public async Task QueryAsync_ExactlyTheBatchLimit_SendsOneBatch()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{}]}""");
        var client = CreateClient(handler);
        var queries = Enumerable.Range(0, 1000)
            .Select(i => new OsvAdvisoryQuery("npm", $"pkg-{i}", "1.0.0"))
            .ToList();

        await client.QueryAsync(queries, CancellationToken.None);

        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task QueryAsync_Batch_PostsEachPackageEcosystemAndVersion()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{},{}]}""");
        var client = CreateClient(handler);

        await client.QueryAsync([Lodash, new OsvAdvisoryQuery("NuGet", "Serilog", "3.1.0")], CancellationToken.None);

        var body = await handler.SentRequests.Single().Content!.ReadAsStringAsync();
        await Assert.That(body).IsEqualTo(
            """{"queries":[{"package":{"name":"lodash","ecosystem":"npm"},"version":"4.17.20"},{"package":{"name":"Serilog","ecosystem":"NuGet"},"version":"3.1.0"}]}""");
    }
}
