using System.Text.Json;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Advisories.Tests.OsvAdvisoryClientSetup;

namespace Odyssey.Orchestration.Advisories.Tests;

public sealed class OsvAdvisoryClientBoundsTests
{
    /// <summary>
    /// A feed can stay under the response-size cap and still write oversized text into every advisory.
    /// Prose is cut, since a description's tail is not needed. The fixture is a literal so it cannot follow
    /// the constant.
    /// </summary>
    [Test]
    public async Task QueryAsync_SummaryPastTheBound_IsTruncatedToIt()
    {
        var client = CreateClientReturningDetail(
            $$"""{"id":"{{FlaggedId}}","summary":"{{new string('x', 5000)}}"}""");

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
        await Assert.That(results[0].Advisories[0].Summary.Length)
            .IsEqualTo(AdvisoryBounds.MaxSummaryLength);
    }

    /// <summary>
    /// A summary exactly on the bound comes back whole, so a clamp that trims everything cannot pass.
    /// </summary>
    [Test]
    public async Task QueryAsync_SummaryAtTheBound_IsUntouched()
    {
        var summary = new string('x', AdvisoryBounds.MaxSummaryLength);
        var client = CreateClientReturningDetail(
            $$"""{"id":"{{FlaggedId}}","summary":"{{summary}}"}""");

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].Summary).IsEqualTo(summary);
    }

    /// <summary>
    /// A character straddling the bound is dropped whole: half a surrogate pair is invalid UTF-16, and a JSON
    /// writer rejects it.
    /// </summary>
    [Test]
    public async Task QueryAsync_SummaryWithAnAstralCharacterOnTheBound_KeepsValidUtf16()
    {
        var emojiStraddlingTheBound = new string('x', AdvisoryBounds.MaxSummaryLength - 1) + "😀tail";
        var client = CreateClientReturningDetail($$"""{"summary":"{{emojiStraddlingTheBound}}"}""");

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        var truncated = results[0].Advisories[0].Summary;
        await Assert.That(truncated.Length).IsEqualTo(AdvisoryBounds.MaxSummaryLength - 1);
        await Assert.That(truncated.Any(char.IsSurrogate)).IsFalse();
        await Assert.That(JsonSerializer.Serialize(truncated)).IsNotNull()
            .Because("an unpaired surrogate would throw here");
    }

    /// <summary>Half a CVSS vector is garbage, so an oversized severity is cleared to "not stated" instead.</summary>
    [Test]
    public async Task QueryAsync_SeverityPastTheBound_IsCleared()
    {
        var severity = "CVSS:3.1/" + new string('A', 2000);
        var client = CreateClientReturningDetail(
            $$$"""{"id":"{{{FlaggedId}}}","database_specific":{"severity":"{{{severity}}}"}}""");

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
        await Assert.That(results[0].Advisories[0].Severity).IsEmpty();
    }

    /// <summary>
    /// A trimmed "1.2.30" reads as "1.2", which points at the wrong version, so it is cleared instead.
    /// </summary>
    [Test]
    public async Task QueryAsync_FixedVersionPastTheBound_IsCleared()
    {
        var client = CreateClientReturningDetail(
            $$"""{"id":"{{FlaggedId}}","affected":[{"ranges":[{"events":[{"fixed":"{{new string('9', 1000)}}"}]}]}]}""");

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
        await Assert.That(results[0].Advisories[0].FixedVersion).IsEmpty();
    }

    /// <summary>
    /// A value exactly on its bound survives whole, so a <c>&gt;=</c> in place of <c>&gt;</c> cannot pass.
    /// </summary>
    [Test]
    public async Task QueryAsync_ClearedFieldsAtTheirBound_AreUntouched()
    {
        var severity = new string('A', AdvisoryBounds.MaxSeverityLength);
        var fixedVersion = new string('9', AdvisoryBounds.MaxFixedVersionLength);
        var client = CreateClientReturningDetail(
            $$"""
            {"id":"{{FlaggedId}}",
             "database_specific":{"severity":"{{severity}}"},
             "affected":[{"ranges":[{"events":[{"fixed":"{{fixedVersion}}"}]}]}]}
            """);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].Severity).IsEqualTo(severity);
        await Assert.That(results[0].Advisories[0].FixedVersion).IsEqualTo(fixedVersion);
    }

    /// <summary>An id exactly on the bound is a legal id, so its version stays checked.</summary>
    [Test]
    public async Task QueryAsync_AdvisoryIdAtTheBound_StaysChecked()
    {
        var id = new string('a', AdvisoryBounds.MaxIdLength);
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{id}}"}]}]}""");
        handler.AddResponse($"v1/vulns/{id}", $$"""{"id":"{{id}}","summary":"x"}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[0].Advisories.Count).IsEqualTo(1);
    }

    /// <summary>
    /// An id is the advisory's identity, so it cannot be trimmed, and dropping the advisory would mark the
    /// version clean. Not checked is the honest answer.
    /// </summary>
    [Test]
    public async Task QueryAsync_AdvisoryIdPastTheBound_ReportsNotCheckedRatherThanClean()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "v1/querybatch",
            $$"""{"results":[{"vulns":[{"id":"GHSA-{{new string('a', 500)}}"}]}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsFalse();
        await Assert.That(results[0].Advisories).IsEmpty();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1)
            .Because("the unusable id is never hydrated");
    }

    /// <summary>One unusable id fails its whole query, since a partial advisory set would read as complete.</summary>
    [Test]
    public async Task QueryAsync_OneUnusableIdAmongGoodOnes_ReportsTheWholeQueryNotChecked()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "v1/querybatch",
            $$"""
            {"results":[{"vulns":[{"id":"GHSA-1234-5678-90ab"},{"id":"GHSA-{{new string('a', 500)}}"}]}]}
            """);
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsFalse();
        await Assert.That(results[0].Advisories).IsEmpty();
    }

    [Test]
    public async Task QueryAsync_UnusableIdInOneQuery_LeavesTheOtherQueryChecked()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "v1/querybatch",
            $$"""
            {"results":[{"vulns":[{"id":"GHSA-{{new string('a', 500)}}"}]},{"vulns":[{"id":"GHSA-1234-5678-90ab"}]}]}
            """);
        handler.AddResponse("v1/vulns/GHSA-1234-5678-90ab", """{"id":"GHSA-1234-5678-90ab","summary":"x"}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash, Express], CancellationToken.None);

        await Assert.That(results[0].Checked).IsFalse();
        await Assert.That(results[1].Checked).IsTrue();
        await Assert.That(results[1].Advisories.Count).IsEqualTo(1);
    }

    [Test]
    public async Task QueryAsync_UnusableIdInOneQuery_LogsHowManyQueriesAndTheBound()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "v1/querybatch",
            $$"""
            {"results":[{"vulns":[{"id":"GHSA-{{new string('a', 500)}}"}]},{"vulns":[]}]}
            """);
        var logger = new CapturingLogger<OsvAdvisoryClient>();
        var client = new OsvAdvisoryClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.osv.dev/") }, logger, null);

        await client.QueryAsync([Lodash, Express], CancellationToken.None);

        var warning = logger.Warnings.Single();
        await Assert.That(warning).Contains("1 of 2 package versions");
        await Assert.That(warning).Contains($"over {AdvisoryBounds.MaxIdLength} characters");
    }

    /// <summary>
    /// The count cap keeps the version flagged vulnerable; only the full list is lost. A feed that reaches it
    /// is broken.
    /// </summary>
    [Test]
    public async Task QueryAsync_MoreAdvisoriesThanTheCap_KeepsTheCapAndStaysVulnerable()
    {
        var vulns = string.Join(",", Enumerable.Range(0, 250).Select(i => $"{{\"id\":\"GHSA-{i:0000}\"}}"));
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{{vulns}}]}]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsTrue();
        await Assert.That(results[0].Advisories.Count).IsEqualTo(AdvisoryBounds.MaxAdvisoriesPerVersion);
        await Assert.That(handler.SentRequests.Count)
            .IsEqualTo(AdvisoryBounds.MaxAdvisoriesPerVersion + 1)
            .Because("the cap runs before hydration, so a capped-away advisory costs no request");
    }

    /// <summary>The counter tells a user which feed is clamping advisories, and no other assertion sees it.</summary>
    [Test]
    public async Task QueryAsync_FieldsPastTheirBounds_CountsEachFieldWithItsOutcome()
    {
        var bounds = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.AdvisoryBoundsApplied);
        var tags = bounds.Select(m => m.JoinTags("field", "outcome"));
        using (bounds)
        {
            var client = CreateClientReturningDetail(
                $$$"""
                {"id":"{{{FlaggedId}}}",
                 "summary":"{{{new string('x', 5000)}}}",
                 "database_specific":{"severity":"{{{new string('A', 2000)}}}"},
                 "affected":[{"ranges":[{"events":[{"fixed":"{{{new string('9', 1000)}}}"}]}]}]}
                """);

            await client.QueryAsync([Lodash], CancellationToken.None);
        }

        await Assert.That(tags).Contains("summary:truncated");
        await Assert.That(tags).Contains("severity:cleared");
        await Assert.That(tags).Contains("fixed_version:cleared");
    }

    /// <summary>These two outcomes are counted per query, and their warnings are one line per batch.</summary>
    [Test]
    public async Task QueryAsync_IdAndCountBounds_CountTheirOwnOutcomes()
    {
        var bounds = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.AdvisoryBoundsApplied);
        var tags = bounds.Select(m => m.JoinTags("field", "outcome"));
        using (bounds)
        {
            var capped = string.Join(",", Enumerable.Range(0, 250).Select(i => $"{{\"id\":\"GHSA-{i:0000}\"}}"));
            var handler = new FakeHttpMessageHandler();
            handler.AddResponse(
                "v1/querybatch",
                $$"""
                {"results":[{"vulns":[{{capped}}]},{"vulns":[{"id":"GHSA-{{new string('a', 500)}}"}]}]}
                """);

            await CreateClient(handler).QueryAsync([Lodash, Express], CancellationToken.None);
        }

        await Assert.That(tags).Contains("advisory_count:truncated");
        await Assert.That(tags).Contains("id:not_checked");
    }

    /// <summary>Ids are deduplicated before the cap, so copies of one id cannot push real advisories out.</summary>
    [Test]
    public async Task QueryAsync_RepeatedAdvisoryId_SpendsOneCapSlotAndOneRequest()
    {
        var duplicated = string.Join(",", Enumerable.Repeat("""{"id":"GHSA-dupe"}""", 150));
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse(
            "v1/querybatch",
            $$"""{"results":[{"vulns":[{{duplicated}},{"id":"GHSA-real"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-dupe", """{"id":"GHSA-dupe","summary":"dupe"}""");
        handler.AddResponse("v1/vulns/GHSA-real", """{"id":"GHSA-real","summary":"real"}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories.Count).IsEqualTo(2);
        await Assert.That(results[0].Advisories.Select(a => a.Id)).Contains("GHSA-real");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(3);
    }
}
