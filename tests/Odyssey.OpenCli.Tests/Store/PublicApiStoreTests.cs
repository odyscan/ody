using Odyssey.Abstractions.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.OpenCli.Tests.Reporting;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class PublicApiStoreTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task SaveAsync_LaterUpgrade_ReplacesTheEarlierOne()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var package = await _fixture.SeedAsync("nuget", "Test.Package", "1.0.0", "app.csproj");
        var store = new PublicApiStore(_fixture.Connection);
        var second = new PublicApiComparison([new RemovedApi("Test.Kept", ["Run"], "lib/net8.0/Test.dll")], ["Test.Old is now obsolete."]);
        await store.SaveAsync(package, "1.0.0", "2.0.0", PublicApiComparison.Impossible("too big"), CancellationToken.None);

        await store.SaveAsync(package, "1.0.0", "3.0.0", second, CancellationToken.None);

        var kept = await store.GetAsync(package, "1.0.0", "3.0.0", CancellationToken.None);
        await Assert.That(await store.GetAsync(package, "1.0.0", "2.0.0", CancellationToken.None)).IsNull();
        await Assert.That(kept!.Removed.Single().Members).IsEquivalentTo(["Run"]);
        await Assert.That(kept.Obsoleted).IsEquivalentTo(second.Obsoleted);
    }
}
