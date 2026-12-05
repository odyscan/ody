using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Tests.Telemetry;

public sealed class OdysseyMetricsTests
{
    [Test]
    public async Task MeterName_IsTheProjectName() =>
        await Assert.That(OdysseyMetrics.MeterName).IsEqualTo("Odyssey.Abstractions");

    [Test]
    public async Task Meter_NameMatchesMeterName() =>
        await Assert.That(OdysseyMetrics.Meter.Name).IsEqualTo(OdysseyMetrics.MeterName);

    [Test]
    public async Task ActiveScans_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.ActiveScans.Name).IsEqualTo("odyssey.scans.active");

    [Test]
    public async Task CompletedScans_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.CompletedScans.Name).IsEqualTo("odyssey.scans.completed");

    [Test]
    public async Task ReportsGenerated_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.ReportsGenerated.Name).IsEqualTo("odyssey.reports.generated");

    [Test]
    public async Task ScanDuration_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.ScanDuration.Name).IsEqualTo("odyssey.scan.duration");

    [Test]
    public async Task ScanDuration_HasMillisecondUnit() =>
        await Assert.That(OdysseyMetrics.ScanDuration.Unit).IsEqualTo("ms");

    [Test]
    public async Task DependenciesDiscovered_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.DependenciesDiscovered.Name).IsEqualTo("odyssey.dependencies.discovered");

    [Test]
    public async Task EnrichmentSourcesDiscovered_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.EnrichmentSourcesDiscovered.Name).IsEqualTo("odyssey.enrichment_sources.discovered");

    [Test]
    public async Task VersionsRejectedAsUnparseable_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.VersionsRejectedAsUnparseable.Name)
            .IsEqualTo("odyssey.scan.versions_rejected_unparseable");

    [Test]
    public async Task CredentialRedirects_HasExpectedInstrumentName() =>
        await Assert.That(OdysseyMetrics.CredentialRedirects.Name).IsEqualTo("odyssey.credential_redirects");
}
