namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// What kind of text a <see cref="VersionEnrichment"/> holds, not how good it is. The order is the precedence: the
/// scan pipeline keeps the notes with <c>MaxBy(e =&gt; e.Kind)</c>, so renumbering reorders every stored choice.
/// </summary>
public enum EnrichmentKind
{
    /// <summary>The enricher did not say. Stored only when nothing else answered.</summary>
    Unspecified = 0,

    /// <summary>
    /// A registry field for this version, such as release-notes metadata or a deprecation notice. Often the
    /// same text on every version.
    /// </summary>
    RegistryMetadata = 1,

    /// <summary>
    /// This version's section of a changelog file. Found by heading, so it can pick up the wrong version's text.
    /// </summary>
    ChangelogSection = 2,

    /// <summary>The release published for this exact tag, so it cannot belong to another version.</summary>
    PublishedRelease = 3,
}
