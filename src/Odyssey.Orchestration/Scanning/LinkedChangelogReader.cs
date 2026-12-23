using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Reads the GitHub changelog file that registry notes link to. Read anonymously, and not a source: a
/// failure is logged and charged to no one.
/// </summary>
/// <remarks>One per scan.</remarks>
internal sealed class LinkedChangelogReader(IVersionEnricher? enricher, string? packageId, ILogger logger)
{
    private readonly FailedVersionLimit _failures = new("linked changelogs", logger);

    /// <inheritdoc cref="FailedVersionLimit.MayHaveMissed"/>
    public bool MayHaveMissed(string version) => _failures.MayHaveMissed(version);

    /// <summary>
    /// <paramref name="notes"/> with the linked changelog's section ahead of the rest, so it wins a tie,
    /// or <paramref name="notes"/> unchanged. Notes that are the whole file are dropped for its section.
    /// </summary>
    public async Task<List<VersionEnrichment>> AddToAsync(
        List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        if (enricher is null || _failures.IsReached)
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
                new SourceDescriptor(ScanSourceType.Changelog, link, AuthCredential.None, packageId),
                versionString,
                releasedAt: null,
                cancellationToken);
            return section is null ? notes : [section, .. notes.Where(n => !IsTheFile(n, link))];
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            _failures.Record(ex, $"The linked changelog {link}", versionString);
            return notes;
        }
    }

    private static bool IsTheFile(VersionEnrichment note, string link) =>
        note.Kind == EnrichmentKind.RegistryMetadata && GitHubUrl.FindLinkedChangelog(note.Url) == link;
}
