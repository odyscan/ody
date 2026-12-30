using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

internal static class NuGetEcosystemDiscovererSetup
{
    internal static NuGetEcosystemDiscoverer CreateDiscoverer(
        ILogger<NuGetEcosystemDiscoverer>? logger = null)
    {
        IProjectFileDiscoverer[] discoverers =
        [
            new SdkProjectFileDiscoverer(NullLogger<SdkProjectFileDiscoverer>.Instance),
            new PackagesConfigDiscoverer(NullLogger<PackagesConfigDiscoverer>.Instance),
            new DirectoryPackagesPropsDiscoverer(NullLogger<DirectoryPackagesPropsDiscoverer>.Instance),
            new DotnetToolsManifestDiscoverer(NullLogger<DotnetToolsManifestDiscoverer>.Instance),
            new PackagesLockDiscoverer(NullLogger<PackagesLockDiscoverer>.Instance),
            new DirectoryBuildPropsDiscoverer(NullLogger<DirectoryBuildPropsDiscoverer>.Instance),
        ];
        return new NuGetEcosystemDiscoverer(discoverers, logger ?? NullLogger<NuGetEcosystemDiscoverer>.Instance);
    }

    internal static async Task<IReadOnlyList<ConsolidatedIntegration>> DiscoverAsync(
        IReadOnlyDictionary<string, string> files) => (await DiscoverAllAsync(files)).Integrations;

    internal static Task<EcosystemDiscovery> DiscoverAllAsync(IReadOnlyDictionary<string, string> files) =>
        CreateDiscoverer().DiscoverAsync([.. files.Keys], new FakeDiscoveryFileProvider(files), CancellationToken.None);
}
