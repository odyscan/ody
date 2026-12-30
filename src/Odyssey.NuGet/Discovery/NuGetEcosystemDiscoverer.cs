using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Runs the NuGet file discoverers and merges their results into one integration per package.</summary>
/// <remarks>
/// Central Package Management needs no extra work: a version-less <c>PackageReference</c> and its
/// <c>PackageVersion</c> merge as occurrences of the same integration.
/// </remarks>
internal sealed class NuGetEcosystemDiscoverer(
    [FromKeyedServices(NuGetEcosystem.Key)] IEnumerable<IProjectFileDiscoverer> discoverers,
    ILogger<NuGetEcosystemDiscoverer> logger)
    : EcosystemDiscovererBase(discoverers, NuGetTelemetry.Source, NuGetTelemetry.DiscoverSpanName, logger)
{
    private readonly ILogger<NuGetEcosystemDiscoverer> _logger = logger;

    public override string Ecosystem => NuGetEcosystem.Key;

    protected override StringComparer IdentifierComparer => NuGetEcosystem.IdentifierComparer;

    /// <inheritdoc />
    protected override IReadOnlyList<DiscoveredIntegration> ResolveDeclarations(
        IReadOnlyList<DiscoveredIntegration> declarations,
        IReadOnlyDictionary<string, IReadOnlyList<DeclaredProperty>?> propertiesByFile) =>
        MsBuildProperties.ResolveDeclarations(declarations, propertiesByFile, _logger);

    /// <summary>
    /// Gives each SDK project occurrence without its own target framework the one from the nearest ancestor
    /// <c>Directory.Build.props</c>, as MSBuild does.
    /// </summary>
    /// <remarks>MSBuild stops at the nearest props, so one that declares no framework gives none.</remarks>
    protected override IReadOnlyList<ConsolidatedIntegration> EnrichConsolidated(
        IReadOnlyList<ConsolidatedIntegration> consolidated,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        IReadOnlyList<EnvironmentContextFile> environmentContexts)
    {
        var tfmByDirectory = NearestAncestorContextResolver.BuildDirectoryMap(environmentContexts);
        if (tfmByDirectory.Count == 0)
            return consolidated;

        return consolidated
            .Select(c => c with { Occurrences = BackfillInheritedTfms(c.Occurrences, tfmByDirectory) })
            .ToList();
    }

    private static IReadOnlyList<IntegrationOccurrence> BackfillInheritedTfms(
        IReadOnlyList<IntegrationOccurrence> occurrences,
        IReadOnlyDictionary<string, string> tfmByDirectory) =>
        occurrences
            .Select(occurrence =>
            {
                if (!IsSdkProjectOccurrence(occurrence) || NuGetOccurrenceMetadata.HasTfms(occurrence.Metadata))
                    return occurrence;

                var inherited = NearestAncestorContextResolver.Resolve(tfmByDirectory, occurrence.ManifestPath);
                if (inherited is null)
                    return occurrence;

                var tfms = SplitMonikerList(inherited);
                return tfms.Length == 0
                    ? occurrence
                    : occurrence with { Metadata = NuGetOccurrenceMetadata.WithTfms(occurrence.Metadata, tfms) };
            })
            .ToList();

    private static string[] SplitMonikerList(string monikers) =>
        monikers.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool IsSdkProjectOccurrence(IntegrationOccurrence occurrence) =>
        SdkProjectFileDiscoverer.ProjectExtensions.Contains(
            Path.GetExtension(occurrence.ManifestPath), StringComparer.OrdinalIgnoreCase);
}
