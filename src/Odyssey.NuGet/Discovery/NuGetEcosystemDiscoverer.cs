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
        TargetFrameworkResolver.ResolveFrameworks(
            MsBuildProperties.ResolveDeclarations(declarations, propertiesByFile, _logger), propertiesByFile);
}
