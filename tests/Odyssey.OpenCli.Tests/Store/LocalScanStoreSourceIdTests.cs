using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

/// <summary>Pins the derived ids to known values: a re-scan must find the rows an earlier CLI version wrote.</summary>
public sealed class LocalScanStoreSourceIdTests
{
    private static readonly Guid IntegrationId = Guid.Parse("0190a5f0-1234-7abc-8def-0123456789ab");

    [Test]
    public async Task DeriveSourceId_ReturnsKnownId() =>
        await Assert.That(LocalScanStore.DeriveSourceId(IntegrationId))
            .IsEqualTo(Guid.Parse("0190a5f1-1234-7abc-8def-0123456789ab"));

    [Test]
    public async Task DeriveEnrichmentSourceId_ReturnsKnownId() =>
        await Assert.That(LocalScanStore.DeriveEnrichmentSourceId(IntegrationId, "https://github.com/App-vNext/Polly/releases"))
            .IsEqualTo(Guid.Parse("0190a5f2-1234-7abc-b73b-b8b99014df50"));

    [Test]
    public async Task DeriveSentinelLatestKnownVersionId_ReturnsKnownId() =>
        await Assert.That(LocalScanStore.DeriveSentinelLatestKnownVersionId(IntegrationId))
            .IsEqualTo(Guid.Parse("0190a5f0-1234-7abc-8def-01234567892b"));
}
