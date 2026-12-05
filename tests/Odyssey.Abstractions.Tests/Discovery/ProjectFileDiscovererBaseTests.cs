using Odyssey.Abstractions.Discovery;
using DiscoveryResult = Odyssey.Abstractions.Discovery.DiscoveryResult;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class ProjectFileDiscovererBaseTests
{
    [Test]
    [Arguments("")]
    [Arguments("Makefile")]
    [Arguments("src/LICENSE")]
    public async Task CanHandle_AnEmptyPathOrAFileWithNoExtension_IsFalse(string filePath)
    {
        await Assert.That(new ProjectFileDiscoverer().CanHandle(filePath)).IsFalse()
            .Because("otherwise every discoverer would claim LICENSE or Makefile");
    }

    [Test]
    public async Task CanHandle_AFileWithAListedExtension_IsTrue()
    {
        await Assert.That(new ProjectFileDiscoverer().CanHandle("src/App.csproj")).IsTrue();
    }

    private sealed class ProjectFileDiscoverer : ProjectFileDiscovererBase
    {
        public override IReadOnlyCollection<string> Extensions => [".csproj"];

        public override Task<DiscoveryResult> DiscoverAsync(
            string fileContent, string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(DiscoveryResult.Empty);
    }
}
