namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>
/// <c>ody scan</c> against fake registries: the report it stores names the manifests to edit
/// (<c>**Declared in:**</c>), since a coding agent applies the upgrade, not the CLI.
/// </summary>
internal sealed class ScanE2ETests
{
    [Test]
    [MethodDataSource(typeof(SampleRepos), nameof(SampleRepos.All))]
    public async Task Scan_AfterDiscover_WritesReportWithRemediationHandoff(Sample sample)
    {
        using var workspace = TempWorkspace.Create($"ody-e2e-scan-{sample.Ecosystem}");
        using var registries = new HermeticRegistries();
        sample.SeedNextVersion(registries);
        sample.Write(workspace.Root);

        var (discoverExit, _, discoverStderr) = await OdyCli.InvokeAsync(
            "discover", "--path", workspace.Root, "--no-enrichment");
        await Assert.That(discoverExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(discoverStderr).DoesNotContain("failed");

        var (scanExit, _, scanStderr) = await OdyCli.InvokeAsync(
            "scan", "--path", workspace.Root, "--no-enrichment");
        await Assert.That(scanExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(scanStderr).Contains(", 0 failed");

        var (showExit, markdown, _) = await OdyCli.InvokeAsync(
            "report", "show", "--path", workspace.Root, "-n", sample.Package);
        await Assert.That(showExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(markdown).Contains(sample.Package);
        await Assert.That(markdown).Contains(sample.FromVersion);
        await Assert.That(markdown).Contains(sample.ToVersion);
        await Assert.That(markdown).Contains("**Declared in:**");
        await Assert.That(markdown).Contains(sample.ManifestName);
        await Assert.That(registries.Requests).IsNotEmpty()
            .Because("an empty list would mean the fake was never in the loop");
        await Assert.That(registries.UnexpectedRequests).IsEmpty();
    }
}
