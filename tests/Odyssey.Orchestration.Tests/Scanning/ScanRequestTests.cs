using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class ScanRequestTests
{
    private static ScanRequest Request(string? untilVersion) =>
        new(Guid.NewGuid(), "Test", "nuget", null, []) { UntilVersion = untilVersion };

    [Test]
    [Arguments(null, "9.0.0", true)]
    [Arguments("1.3.0", "1.2.0", true)]
    [Arguments("1.3.0", "1.3.0", true)]
    [Arguments("1.3.0", "1.4.0", false)]
    public async Task IsWithinUntil_ComparesTheVersionWithTheBound(string? untilVersion, string version, bool within)
    {
        await Assert.That(Request(untilVersion).IsWithinUntil(version)).IsEqualTo(within);
    }
}
