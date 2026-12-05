namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Where a repository's history as an enrichment source starts: the version below
/// <paramref name="FirstVersion"/> names <paramref name="PreviousRepositoryUrl"/> instead. The prober checks that
/// the previous repository isn't the same one under an older name.
/// </summary>
public sealed record SourceStart(string FirstVersion, string PreviousRepositoryUrl);
