using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One tracked dependency, identified by <c>(ecosystem, identifier)</c>, with one occurrence per distinct
/// declaration: a project that references it at two versions for two frameworks gives two. <c>ResolvedVersion</c>
/// is the version in effect across the repository, <c>exactVersion ?? lockVersion ?? floor ?? null</c>.
/// <c>Metadata</c> is keyed by ecosystem, such as <c>{ "npm": { "lockFileType": "pnpm" } }</c>; null when none applies.
/// </summary>
public sealed record ConsolidatedIntegration(
    string Ecosystem,
    string Identifier,
    string? ResolvedVersion,
    IReadOnlyList<IntegrationOccurrence> Occurrences,
    JsonObject? Metadata = null)
{
    /// <summary>The repository-relative lock files that resolve the package, at any version.</summary>
    public IReadOnlyList<string> LockFiles { get; init; } = [];
}
