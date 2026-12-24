using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Routes each configured source to the detector and enricher registered for it in keyed DI.</summary>
internal sealed class VersionSourceFactory(
    IServiceProvider serviceProvider,
    ILogger<VersionSourceFactory> logger)
{
    /// <summary>
    /// The version detector registered under the <paramref name="ecosystem"/> key. An empty ecosystem,
    /// as on an enrichment source, resolves nothing.
    /// </summary>
    public IVersionDetector? GetDetector(string ecosystem)
        => ecosystem.Length == 0 ? null : serviceProvider.GetKeyedService<IVersionDetector>(ecosystem);

    /// <summary>The version enricher registered under the <paramref name="sourceType"/> key.</summary>
    public IVersionEnricher? GetEnricher(ScanSourceType sourceType)
        => serviceProvider.GetKeyedService<IVersionEnricher>(sourceType);

    /// <summary>The package changelog locator registered under the <paramref name="sourceType"/> key.</summary>
    public IPackageChangelogLocator? GetPackageChangelogLocator(ScanSourceType sourceType)
        => serviceProvider.GetKeyedService<IPackageChangelogLocator>(sourceType);

    /// <summary>The reader of published commits registered under the <paramref name="sourceType"/> key.</summary>
    public IPublishedCommitReader? GetCommitReader(ScanSourceType sourceType)
        => serviceProvider.GetKeyedService<IPublishedCommitReader>(sourceType);

    /// <summary>
    /// Splits sources by what is registered to handle them: detectors by ecosystem, enrichers by source
    /// type. A source can be both, as a NuGet feed is polled for versions and read for release notes.
    /// </summary>
    public (IReadOnlyList<ConfiguredSource> detectors, IReadOnlyList<ConfiguredSource> enrichers)
        SeparateSources(IReadOnlyList<ConfiguredSource> sources)
    {
        var detectorList = new List<ConfiguredSource>();
        var enricherList = new List<ConfiguredSource>();

        foreach (var source in sources)
        {
            if (GetDetector(source.Ecosystem) is not null)
            {
                detectorList.Add(source);
            }
            else if (source.IsRegistrySource)
            {
                logger.LogWarning(
                    "Source '{SourceType}' at {Url} names ecosystem '{Ecosystem}', which has no " +
                    "version detector; it will not be checked for versions.",
                    source.Type.Word, source.SafeUrl, source.Ecosystem);
            }

            if (GetEnricher(source.Type) is not null)
                enricherList.Add(source);
        }

        return (detectors: detectorList, enrichers: enricherList);
    }
}
