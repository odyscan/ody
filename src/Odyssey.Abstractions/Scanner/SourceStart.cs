namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Where a repository's history as an enrichment source starts: the version below <paramref name="FirstVersion"/>
/// names <paramref name="PreviousRepositoryUrl"/> instead, which is empty when that one has no notes to read. The
/// prober checks that the previous repository isn't the same one under an older name.
/// </summary>
public sealed record SourceStart(string FirstVersion, string PreviousRepositoryUrl)
{
    /// <summary>
    /// Where the previous repository starts, when even older versions name a third one; <see langword="null"/> when
    /// none is known to.
    /// </summary>
    public SourceStart? PreviousStart { get; init; }
}
