using System.Text.Json;

namespace Odyssey.OpenCli.E2E.Tests;

internal sealed class IncrementalScanE2ETests
{
    [Test]
    [MethodDataSource(typeof(SampleRepos), nameof(SampleRepos.All))]
    public async Task ReScan_UnchangedRegistry_AddsNoReport(Sample sample)
    {
        using var workspace = TempWorkspace.Create($"ody-e2e-incremental-{sample.Ecosystem}");
        using var registries = new HermeticRegistries();
        await DiscoverAndScanAsync(sample, workspace.Root, registries);

        await Assert.That(await ListReportsAsync(workspace.Root)).HasSingleItem();

        var requestsBeforeRescan = registries.Requests.Count;
        var (rescanExit, _, _) = await OdyCli.InvokeAsync("scan", "--path", workspace.Root, "--no-enrichment");
        await Assert.That(rescanExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(await ListReportsAsync(workspace.Root)).HasSingleItem();

        if (sample.VerifyUnchangedRescanTraffic is { } verifyRescanTraffic)
        {
            await verifyRescanTraffic(registries.Requests.Skip(requestsBeforeRescan).ToList());
        }

        await Assert.That(registries.UnexpectedRequests).IsEmpty();
    }

    [Test]
    [MethodDataSource(typeof(SampleRepos), nameof(SampleRepos.All))]
    public async Task ReScan_ANewRegistryVersion_SupersedesTheReport(Sample sample)
    {
        using var workspace = TempWorkspace.Create($"ody-e2e-incremental-{sample.Ecosystem}");
        using var registries = new HermeticRegistries();
        await DiscoverAndScanAsync(sample, workspace.Root, registries);
        await Assert.That(await ListReportsAsync(workspace.Root)).HasSingleItem();
        var (unchangedExit, _, _) = await OdyCli.InvokeAsync("scan", "--path", workspace.Root, "--no-enrichment");
        await Assert.That(unchangedExit).IsEqualTo(ExitCodes.Success);
        await Assert.That(await ListReportsAsync(workspace.Root)).HasSingleItem();

        sample.SeedEvolvedVersion(registries);
        var (rescanExit, _, _) = await OdyCli.InvokeAsync("scan", "--path", workspace.Root, "--no-enrichment");
        await Assert.That(rescanExit).IsEqualTo(ExitCodes.Success);

        var reports = await ListReportsAsync(workspace.Root);
        await Assert.That(reports).HasSingleItem();
        await Assert.That(reports[0].GetProperty("toVersion").GetString()).IsEqualTo(sample.EvolvedVersion);
        await Assert.That(registries.Requests).IsNotEmpty()
            .Because("an empty list would mean the fake was never in the loop");
        await Assert.That(registries.UnexpectedRequests).IsEmpty();
    }

    private static async Task DiscoverAndScanAsync(Sample sample, string root, HermeticRegistries registries)
    {
        sample.SeedNextVersion(registries);
        sample.Write(root);

        var (discoverExit, _, _) = await OdyCli.InvokeAsync("discover", "--path", root, "--no-enrichment");
        await Assert.That(discoverExit).IsEqualTo(ExitCodes.Success);
        var (scanExit, _, _) = await OdyCli.InvokeAsync("scan", "--path", root, "--no-enrichment");
        await Assert.That(scanExit).IsEqualTo(ExitCodes.Success);
    }

    private static async Task<List<JsonElement>> ListReportsAsync(string root)
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("report", "list", "--path", root, "--json");
        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        return document.RootElement.GetProperty("reports").EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
