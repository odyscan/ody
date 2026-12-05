using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Advisories.Tests.OsvAdvisoryClientSetup;

namespace Odyssey.Orchestration.Advisories.Tests;

public sealed class OsvAdvisoryClientDetailParsingTests
{
    [Test]
    public async Task QueryAsync_DatabaseSpecificSeverity_PreferredOverCvssBand()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-band"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-band",
            """{"id":"GHSA-band","summary":"Band only","database_specific":{"severity":"MODERATE"},"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].Severity).IsEqualTo("Medium")
            .Because("a textual OSV band with no CVSS score keeps its band, normalized");
        await Assert.That(results[0].Advisories[0].CvssScore).IsNull();
    }

    [Test]
    public async Task QueryAsync_SeverityEntryMissingType_DoesNotThrowAndUsesScore()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-notype"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-notype",
            """{"id":"GHSA-notype","summary":"No type","severity":[{"score":"7.0"}],"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Checked).IsTrue()
            .Because("a CVSS entry with a score but no \"type\" field would throw on a case-sensitive Type.Equals");
        await Assert.That(results[0].Advisories[0].Severity).IsEqualTo("High");
        await Assert.That(results[0].Advisories[0].CvssScore).IsEqualTo(7.0);
    }

    [Test]
    [Arguments("""[{"type":"CVSS_V3","score":"7.5"},{"type":"CVSS_V4","score":"9.1"}]""", 9.1)]
    [Arguments("""[{"type":"OTHER","score":"5.0"},{"type":"CVSS_V3","score":"7.5"}]""", 7.5)]
    public async Task QueryAsync_SeveralCvssEntries_PrefersV4ThenV3(string severityJson, double expectedScore)
    {
        var client = CreateClientReturningDetail($$"""{"id":"{{FlaggedId}}","severity":{{severityJson}}}""");

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].CvssScore).IsEqualTo(expectedScore);
    }

    [Test]
    public async Task QueryAsync_AffectedEntryWithoutRangesOrEvents_KeepsTheDetail()
    {
        var client = CreateClientReturningDetail(
            $$"""
            {"id":"{{FlaggedId}}","summary":"Kept",
             "affected":[{"versions":["1.0.0"]},{"ranges":[{"type":"SEMVER"},{"events":[{"fixed":"1.2.0"}]}]}]}
            """);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].Summary).IsEqualTo("Kept")
            .Because("OSV may list an affected entry by versions only, or a range with no events");
        await Assert.That(results[0].Advisories[0].FixedVersion).IsEqualTo("1.2.0");
    }

    [Test]
    public async Task QueryAsync_CvssVectorOnly_KeptVerbatimAndNotScored()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"CVE-vec"}]}]}""");
        handler.AddResponse("v1/vulns/CVE-vec",
            """{"id":"CVE-vec","summary":"Vector","severity":[{"type":"CVSS_V3","score":"CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H"}],"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        var advisory = results[0].Advisories[0];
        await Assert.That(advisory.Severity).IsEqualTo("CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H");
        await Assert.That(advisory.CvssScore).IsNull()
            .Because("no score is derived from a CVSS vector");
    }

    [Test]
    public async Task QueryAsync_ScoreOutsideTheCvssRange_DropsTheScoreAndKeepsTheBand()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-oob"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-oob",
            """{"id":"GHSA-oob","summary":"Impossible score","severity":[{"type":"CVSS_V3","score":"99.9"}],"affected":[]}""");
        var client = CreateClient(handler);

        var bounds = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.AdvisoryBoundsApplied);
        var tags = bounds.Select(m => m.JoinTags("field", "outcome"));
        using (bounds)
        {
            var results = await client.QueryAsync([Lodash], CancellationToken.None);

            await Assert.That(results[0].Advisories[0].CvssScore).IsNull();
            await Assert.That(results[0].Advisories[0].Severity).IsEqualTo("Critical")
                .Because("a score of 99.9 is impossible, but the band is still Critical, so only the number is lost");
        }

        await Assert.That(tags).Contains("cvss_score:cleared")
            .Because("only the counter shows a feed stating impossible scores");
    }

    [Test]
    public async Task QueryAsync_ScoreOnTheRangeCeiling_IsKeptWhole()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-ten"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-ten",
            """{"id":"GHSA-ten","summary":"Maximum score","severity":[{"type":"CVSS_V3","score":"10.0"}],"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].CvssScore).IsEqualTo(10.0);
    }

    [Test]
    public async Task QueryAsync_BandAndNumericScore_KeepsTheStatedBandAndTheNumber()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-both"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-both",
            """{"id":"GHSA-both","summary":"Both","database_specific":{"severity":"CRITICAL"},"severity":[{"type":"CVSS_V3","score":"7.5"}],"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].Severity).IsEqualTo("Critical")
            .Because("GHSA states a band and a number that need not agree, and the stated band wins so a Critical is never downgraded");
        await Assert.That(results[0].Advisories[0].CvssScore).IsEqualTo(7.5);
    }

    [Test]
    public async Task QueryAsync_BandAndCvssVector_IsStillNotScored()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[{"id":"GHSA-vec"}]}]}""");
        handler.AddResponse("v1/vulns/GHSA-vec",
            """{"id":"GHSA-vec","summary":"Vector","database_specific":{"severity":"MODERATE"},"severity":[{"type":"CVSS_V3","score":"CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H"}],"affected":[]}""");
        var client = CreateClient(handler);

        var results = await client.QueryAsync([Lodash], CancellationToken.None);

        await Assert.That(results[0].Advisories[0].Severity).IsEqualTo("Medium");
        await Assert.That(results[0].Advisories[0].CvssScore).IsNull()
            .Because("the common GHSA shape is a band plus a vector, and no score is derived from the vector");
    }
}
