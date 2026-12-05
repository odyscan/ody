namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// One URL from published metadata, as written there, labeled with its role. The prober picks its
/// strategies from the URL itself.
/// </summary>
public sealed record UrlCandidate(string Url, UrlKind Kind)
{
    /// <summary>
    /// Where the repository this URL names starts; <see langword="null"/> when it applies to every version.
    /// </summary>
    public SourceStart? Start { get; init; }
}
