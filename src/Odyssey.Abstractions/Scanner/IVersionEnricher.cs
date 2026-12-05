namespace Odyssey.Abstractions.Scanner;

/// <summary>Adds changelog text to a detected version, for the report generator to read changes from.</summary>
public interface IVersionEnricher
{
    /// <summary>
    /// The changelog text for <paramref name="version"/>, or null when there is none. <paramref name="releasedAt"/> is
    /// the registry publish date, read as UTC whatever its kind. Throws when the source could not be read (a denied
    /// credential, a missing repository, a bad response): a throw counts against the source's health, and null would
    /// hide it.
    /// </summary>
    Task<VersionEnrichment?> EnrichVersionAsync(
        SourceDescriptor source,
        string version,
        DateTime? releasedAt,
        CancellationToken cancellationToken);
}
