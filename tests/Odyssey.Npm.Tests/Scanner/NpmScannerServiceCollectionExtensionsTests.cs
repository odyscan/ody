using Microsoft.Extensions.DependencyInjection;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmScannerServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddNpmScanner_CalledTwice_RegistersOneOfEachComparer()
    {
        var provider = new ServiceCollection().AddLogging().AddNpmScanner().AddNpmScanner().BuildServiceProvider();

        var comparers = provider.GetServices<IVersionMetadataComparer>();

        await Assert.That(comparers).HasSingleItem();
        await Assert.That(comparers.Single()).IsTypeOf<NpmVersionMetadataComparer>();
        await Assert.That(provider.GetServices<IPublicApiComparer>()).HasSingleItem();
    }
}
