using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationVersionTests
{
    [Test]
    public async Task Unheld_CandidateWithNoReleaseDate_StoresNone()
    {
        var version = IntegrationVersion.Unheld(new VersionInfo("1.0.0", null));

        await Assert.That(version.ReleasedAt).IsNull();
    }
}
