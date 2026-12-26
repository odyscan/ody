using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Enriches a NuGet version from its catalog <c>releaseNotes</c>, falling back to a line built from its
/// deprecation.
/// </summary>
internal sealed class NuGetMetadataEnricher(
    INuGetServiceIndex serviceIndex,
    INuGetReleaseNotesProvider releaseNotesProvider,
    ILogger<NuGetMetadataEnricher> logger) : IVersionEnricher
{
    /// <inheritdoc/>
    public async Task<VersionEnrichment?> EnrichVersionAsync(
        SourceDescriptor source,
        string version,
        DateTime? releasedAt,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(source.PackageId))
            return null;

        NuGetReleaseNotes? releaseNotes = null;
        try
        {
            releaseNotes = await releaseNotesProvider.GetReleaseNotesAsync(
                source.Url, source.PackageId, version, source.Credential, cancellationToken);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogWarning(ex,
                "Failed to fetch NuGet releaseNotes for {PackageId} {Version}",
                source.PackageId, version);
            ReadGaps.Report();
        }

        if (releaseNotes is not null)
            return new VersionEnrichment(ScanSourceType.NuGet, releaseNotes.Text, releaseNotes.Url, releaseNotes.Kind);

        NuGetVersionMetadata? meta;
        try
        {
            var client = await serviceIndex.GetRegistrationClientAsync(
                source.Url, source.Credential, cancellationToken);

            meta = await client.GetVersionAsync(source.PackageId, version, cancellationToken);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogWarning(ex,
                "Failed to enrich NuGet metadata for {PackageId} {Version}",
                source.PackageId, version);
            ReadGaps.Report();
            return null;
        }

        return meta?.DeprecationLine() is { } line
            ? new VersionEnrichment(ScanSourceType.NuGet, line, Kind: EnrichmentKind.RegistryMetadata)
            : null;
    }
}
