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
internal sealed class LinkedChangelogReader(IVersionEnricher? enricher, string? packageId, TimeProvider clock, ILogger logger)
{
    private readonly FallbackReads _reads = new("linked changelogs", clock, logger);

    /// <inheritdoc cref="FallbackReads.MayHaveMissed"/>
    public bool MayHaveMissed(string version) => _reads.MayHaveMissed(version);

    /// <summary>
    /// <paramref name="notes"/> with the linked changelog's section ahead of the rest, so it wins a tie,
    /// or <paramref name="notes"/> unchanged. Notes that are the whole file are dropped for its section.
    /// </summary>
    public async Task<List<VersionEnrichment>> AddToAsync(
        List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        if (enricher is null || _reads.IsLimitReached)
            return notes;

        var link = FindLink(notes, versionString, cancellationToken);
        if (link.Length == 0)
            return notes;

        var section = await _reads.ReadAsync(
            $"The linked changelog {link}",
            versionString,
            () => enricher.EnrichVersionAsync(
                new SourceDescriptor(ScanSourceType.Changelog, link, AuthCredential.None, packageId),
                versionString,
                releasedAt: null,
                cancellationToken),
            cancellationToken);
        return section is null ? notes : [section, .. notes.Where(n => !IsTheFile(n, link))];
    }

    private string FindLink(List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        try
        {
            return GitHubUrl.FindLinkedChangelog(string.Join('\n', notes
                .Where(n => n.Kind == EnrichmentKind.RegistryMetadata)
                .Select(n => n.Url.Length > 0 ? n.Url : n.Text)));
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            _reads.Record(ex, "The linked changelog", versionString);
            return string.Empty;
        }
    }

    private static bool IsTheFile(VersionEnrichment note, string link) =>
        note.Kind == EnrichmentKind.RegistryMetadata && GitHubUrl.FindLinkedChangelog(note.Url) == link;
}
