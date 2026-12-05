using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Reads the GitHub changelog file that registry notes link to. Read anonymously, and not a source: a
/// failure is logged and charged to no one.
/// </summary>
/// <remarks>One per scan. Versions are read one at a time, so the failure count needs no lock.</remarks>
internal sealed class LinkedChangelogReader(IVersionEnricher? enricher, ILogger logger)
{
    /// <summary>
    /// Failed versions after which linked changelogs are skipped for the rest of the scan, so a GitHub
    /// outage stops costing a request per version.
    /// </summary>
    private const int MaxFailedVersions = 2;

    private int _failedVersions;

    /// <summary>
    /// <paramref name="notes"/> with the linked changelog's section ahead of the rest, so it wins a tie,
    /// or <paramref name="notes"/> unchanged.
    /// </summary>
    public async Task<List<VersionEnrichment>> AddToAsync(
        List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        if (enricher is null || _failedVersions >= MaxFailedVersions)
            return notes;

        var link = string.Empty;
        try
        {
            link = GitHubUrl.FindLinkedChangelog(string.Join('\n', notes
                .Where(n => n.Kind == EnrichmentKind.RegistryMetadata)
                .Select(n => n.Url.Length > 0 ? n.Url : n.Text)));
            if (link.Length == 0)
                return notes;

            var section = await enricher.EnrichVersionAsync(
                new SourceDescriptor(ScanSourceType.Changelog, link, AuthCredential.None),
                versionString,
                releasedAt: null,
                cancellationToken);
            return section is null ? notes : [section, .. notes];
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            if (++_failedVersions >= MaxFailedVersions)
            {
                logger.LogWarning(ex,
                    "The linked changelog {Url} could not be read for {Version}; skipping linked changelogs for the rest of this scan.",
                    link, versionString);
            }
            else
            {
                logger.LogWarning(ex, "The linked changelog {Url} could not be read for {Version}.", link, versionString);
            }

            return notes;
        }
    }
}
