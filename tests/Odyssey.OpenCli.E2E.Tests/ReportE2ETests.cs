namespace Odyssey.OpenCli.E2E.Tests;

/// <summary><c>ody report list</c> shows the report a scan stored, and <c>ody report show</c> renders it.</summary>
internal sealed class ReportE2ETests
{
    [Test]
    [MethodDataSource(typeof(SampleRepos), nameof(SampleRepos.All))]
    public async Task Report_ListsAndShows_TheScanProducedReport(Sample sample)
    {
        using var workspace = TempWorkspace.Create($"ody-e2e-report-{sample.Ecosystem}");
        using var registries = new HermeticRegistries();
        sample.SeedNextVersion(registries);
        sample.Write(workspace.Root);

        await OdyCli.InvokeAsync("discover", "--path", workspace.Root, "--no-enrichment");
        await OdyCli.InvokeAsync("scan", "--path", workspace.Root, "--no-enrichment");

        var (listExit, listStdout, _) = await OdyCli.InvokeAsync(
            "report", "list", "--path", workspace.Root);
        await Assert.That(listExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(listStdout).Contains(sample.Package);

        var (showExit, showStdout, _) = await OdyCli.InvokeAsync(
            "report", "show", "-e", sample.Ecosystem, "-n", sample.Package, "--path", workspace.Root);
        await Assert.That(showExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(showStdout).Contains(sample.Package);
        await Assert.That(showStdout).Contains(sample.ToVersion);
        await Assert.That(showStdout).Contains("**Declared in:**");
    }
}
