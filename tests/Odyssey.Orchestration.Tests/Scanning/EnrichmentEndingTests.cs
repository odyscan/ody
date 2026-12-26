using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class EnrichmentEndingTests
{
    public static IEnumerable<Func<(EnrichmentEnding Ending, string ReportText, string SpanTag, bool CountsAgainstParking)>> Endings()
    {
        yield return () => (EnrichmentEnding.NoSource, "returned nothing", "no-source", false);
        yield return () => (EnrichmentEnding.Absent, "returned nothing", "absent", false);
        yield return () => (EnrichmentEnding.Unreadable, "returned nothing", "unreadable", false);
        yield return () => (EnrichmentEnding.Unreachable, "unreachable", "unreachable", true);
        yield return () => (EnrichmentEnding.ReturnedNothing, "returned nothing", "", false);
        yield return () => (EnrichmentEnding.BeforeFirstVersion, "before first version", "", false);
        yield return () => (EnrichmentEnding.AfterLastVersion, "after last version", "", false);
        yield return () => (EnrichmentEnding.RateLimited, "rate-limited", "", true);
        yield return () => (EnrichmentEnding.Failing, "failing", "", true);
    }

    [Test]
    [MethodDataSource(nameof(Endings))]
    public async Task Ending_CarriesItsReportTextSpanTagAndParkingCost(
        EnrichmentEnding ending, string reportText, string spanTag, bool countsAgainstParking)
    {
        await Assert.That(ending.ReportText).IsEqualTo(reportText);
        await Assert.That(ending.SpanTag).IsEqualTo(spanTag);
        await Assert.That(ending.CountsAgainstParking).IsEqualTo(countsAgainstParking);
    }

    [Test]
    public async Task SpanTagName_IsTheMissTag()
    {
        await Assert.That(EnrichmentEnding.SpanTagName).IsEqualTo("enrichment.miss");
    }
}
