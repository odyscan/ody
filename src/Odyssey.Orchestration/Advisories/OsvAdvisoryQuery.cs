namespace Odyssey.Orchestration.Advisories;

/// <summary>A package version to check against OSV.</summary>
/// <param name="OsvEcosystem">The OSV ecosystem name (such as "npm" or "NuGet"). The caller maps its ecosystem
/// and applies the public-feed check; this client queries whatever it is given.</param>
/// <param name="Identifier">The package identifier as OSV knows it.</param>
/// <param name="Version">The exact version to check.</param>
public sealed record OsvAdvisoryQuery(string OsvEcosystem, string Identifier, string Version);
