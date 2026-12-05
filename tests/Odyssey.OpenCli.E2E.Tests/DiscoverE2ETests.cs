namespace Odyssey.OpenCli.E2E.Tests;

/// <summary><c>ody discover</c> on the sample repositories. <see cref="ScanE2ETests"/> checks what it stores.</summary>
internal sealed class DiscoverE2ETests
{
    [Test]
    [MethodDataSource(typeof(SampleRepos), nameof(SampleRepos.All))]
    public async Task Discover_PrintsDiscoveredIntegrations(Sample sample)
    {
        using var workspace = TempWorkspace.Create($"ody-e2e-discover-{sample.Ecosystem}");
        sample.Write(workspace.Root);

        var (exitCode, stdout, stderr) = await OdyCli.InvokeAsync(
            "discover", "--path", workspace.Root, "--no-enrichment");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stderr).DoesNotContain("failed");
        await Assert.That(stdout).Contains(sample.Package);
    }
}
