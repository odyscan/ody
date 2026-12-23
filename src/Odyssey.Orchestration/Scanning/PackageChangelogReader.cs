using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Reads the changelog a published package ships, for a version no source gave a changelog section. Read anonymously,
/// and not a source: a failure is logged and charged to no one.
/// </summary>
/// <remarks>One per scan. Versions are read one at a time, so the counts need no lock.</remarks>
internal sealed class PackageChangelogReader(
    IReadOnlyList<(SourceDescriptor RegistrySource, IPackageChangelogLocator Locator)> locators,
    IVersionEnricher? enricher,
    ILogger logger)
{
    /// <summary>
    /// Lookups that found no changelog file after which the scan stops looking, so a package that never ships one
    /// does not cost a listing per version. Versions go oldest first, and older ones are the likelier to ship none.
    /// </summary>
    internal const int MaxLookupsWithoutChangelog = 50;

    private readonly FailedVersionLimit _failures = new("package changelogs", logger);

    private int _lookupsWithoutChangelog;

    /// <inheritdoc cref="FailedVersionLimit.MayHaveMissed"/>
    public bool MayHaveMissed(string version) => _failures.MayHaveMissed(version);

    /// <summary>
    /// <paramref name="notes"/> with the package changelog's section added when they hold no changelog section or
    /// release of their own, or <paramref name="notes"/> unchanged.
    /// </summary>
    public async Task<List<VersionEnrichment>> AddToAsync(
        List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        if (enricher is null || notes.Any(n => n.Kind >= EnrichmentKind.ChangelogSection))
            return notes;

        foreach (var (registrySource, locator) in locators)
        {
            if (_failures.IsReached || _lookupsWithoutChangelog >= MaxLookupsWithoutChangelog)
                return notes;

            try
            {
                if (await locator.FindAsync(registrySource, versionString, cancellationToken) is not { } url)
                {
                    _lookupsWithoutChangelog++;
                    continue;
                }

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
                _failures.Record(ex, $"The changelog in package {registrySource.PackageId}", versionString);
                return notes;
            }
        }

        return notes;
    }
}
