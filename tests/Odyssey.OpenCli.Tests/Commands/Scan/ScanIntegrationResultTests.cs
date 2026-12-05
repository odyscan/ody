using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanIntegrationResultTests
{
    private static ScanIntegrationResult Result(ScanIntegrationStatus status, string error) =>
        new(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = "nuget",
                Identifier = "Serilog",
                ResolvedVersion = "1.0.0",
                DiscoveredAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            },
            VersionsFound: 0,
            ReportsCreated: 0,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: 0,
            status,
            error);

    [Test]
    public async Task OkResult_WithAnError_IsRejected()
    {
        await Assert.That(() => Result(ScanIntegrationStatus.Ok, "registry blew up"))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task FailedResult_KeepsItsError()
    {
        var result = Result(ScanIntegrationStatus.Failed, "registry blew up");

        await Assert.That(result.Error).IsEqualTo("registry blew up");
    }
}
