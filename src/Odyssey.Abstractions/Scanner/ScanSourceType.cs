namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// The kind of source a scan reads. An <see cref="IVersionEnricher"/> is registered under the type it reads;
/// a detector is found by ecosystem instead. Stored and sent as its <c>Word</c>.
/// </summary>
public enum ScanSourceType
{
    NuGet,
    Npm,
    GitHubReleases,
    Changelog,

    /// <summary>An RSS or Atom feed.</summary>
    Rss,

    OpenApiSpec,

    /// <summary>A blog or release-notes page.</summary>
    Blog,

    /// <summary>A source with no more specific type.</summary>
    Custom,
}
