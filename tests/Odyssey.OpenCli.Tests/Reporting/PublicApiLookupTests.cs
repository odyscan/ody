using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class PublicApiLookupTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task ForAsync_ManyPackagesAtOnce_ComparesTwoAtATime()
    {
        var gathering = new Gathering(PublicApiLookup.ComparisonsAtOnce + 1);
        _fixture.PublicApis.OnCompare = gathering.PassAsync;
        var lookup = new PublicApiLookup(
            [_fixture.PublicApis], new PublicApiStore(_fixture.Connection), NullLogger<PublicApiLookup>.Instance);
        var context = ReportContexts.WithTransitions(Guid.NewGuid(), "1.0.0", [], new Dictionary<string, Guid>()) with
        {
            Sources = [new ConfiguredSource(ScanSourceType.NuGet, "https://feed.test/v3/index.json", "Package", Ecosystem: "nuget") { Credential = AuthCredential.None }],
        };
        var packages = new List<InventoryEntry>();
        foreach (var name in Enumerable.Range(0, 6).Select(i => $"Package{i}"))
        {
            packages.Add(await _fixture.SeedAsync("nuget", name, "1.0.0", "a.csproj"));
        }

        await Task.WhenAll(packages.Select(package =>
            lookup.ForAsync(package, context, "1.0.0", "2.0.0", CancellationToken.None)));

        await Assert.That(_fixture.PublicApis.Asked).Count().IsEqualTo(6);
        await Assert.That(gathering.MostAtOnce).IsEqualTo(PublicApiLookup.ComparisonsAtOnce)
            .Because("each comparison holds two package files in memory");
    }
}
