namespace Odyssey.NuGet.Discovery;

/// <summary>A NuGet package found in a .NET manifest file.</summary>
/// <param name="PackageId">The id from the manifest's package reference, with its casing kept.</param>
/// <param name="ResolvedVersion">The floor or exact version; null when only a scan or lock file can tell.</param>
/// <param name="TargetFrameworks">The TFMs the manifest declares for this reference; empty when it declares none.</param>
/// <param name="Constraint">The raw version range; null for a bare version.</param>
/// <param name="IsFrozen">True only for a bracketed exact version (<c>[1.2.3]</c>).</param>
internal sealed record DiscoveredPackage(
    string PackageId,
    string? ResolvedVersion,
    IReadOnlyList<string> TargetFrameworks,
    string? Constraint,
    bool IsFrozen
);
