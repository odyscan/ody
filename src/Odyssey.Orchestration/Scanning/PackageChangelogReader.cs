using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Reads the changelog a published package ships, for a version no source gave a changelog section. Read anonymously,
/// and not a source: a failure is logged and charged to no one.
/// </summary>
/// <remarks>One per scan. Versions are read one at a time, so the failure count needs no lock.</remarks>
internal sealed class PackageChangelogReader(
    IReadOnlyList<(SourceDescriptor RegistrySource, IPackageChangelogLocator Locator)> locators,
    IVersionEnricher? enricher,
    ILogger logger)
{
    /// <summary>Failed versions after which package changelogs are skipped for the rest of the scan.</summary>
    private const int MaxFailedVersions = 2;

    private int _failedVersions;

    /// <summary>
    /// <paramref name="notes"/> with the package changelog's section added when they hold no changelog section or
    /// release of their own, or <paramref name="notes"/> unchanged.
    /// </summary>
    public async Task<List<VersionEnrichment>> AddToAsync(
        List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        if (enricher is null || _failedVersions >= MaxFailedVersions || notes.Any(n => n.Kind >= EnrichmentKind.ChangelogSection))
            return notes;

        foreach (var (registrySource, locator) in locators)
        {
            try
            {
                if (await locator.FindAsync(registrySource, versionString, cancellationToken) is not { } url)
                    continue;

                var section = await enricher.EnrichVersionAsync(
                    new SourceDescriptor(ScanSourceType.Changelog, url, AuthCredential.None),
                    versionString,
                    releasedAt: null,
                    cancellationToken);
                if (section is not null)
                    return [section, .. notes];
            }
            catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
            {
                if (++_failedVersions >= MaxFailedVersions)
                {
                    logger.LogWarning(ex,
                        "The changelog in package {Package} could not be read for {Version}; skipping package changelogs for the rest of this scan.",
                        registrySource.PackageId, versionString);
                }
                else
                {
                    logger.LogWarning(ex, "The changelog in package {Package} could not be read for {Version}.", registrySource.PackageId, versionString);
                }

                return notes;
            }
        }

        return notes;
    }
}
