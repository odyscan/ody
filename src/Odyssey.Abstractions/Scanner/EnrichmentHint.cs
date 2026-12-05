namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// The labeled URLs from an integration's published metadata, to probe for enrichment sources. A
/// discoverer emits every URL it finds and never drops one for its host, except that the NuGet discoverer
/// swaps the .NET VMR repository for <c>dotnet/core</c> and drops <c>dotnet/corefx</c> and <c>dotnet/coreclr</c>.
/// </summary>
/// <param name="Candidates">The URLs, in the order the discoverer found them.</param>
public sealed record EnrichmentHint(IReadOnlyList<UrlCandidate> Candidates)
{
    /// <summary>
    /// A hint from <c>(url, kind)</c> pairs in priority order, skipping blank URLs. Null when none is left.
    /// </summary>
    public static EnrichmentHint? From(params ReadOnlySpan<(string? Url, UrlKind Kind)> slots)
    {
        var candidates = new List<UrlCandidate>();
        foreach (var (url, kind) in slots)
        {
            if (!string.IsNullOrWhiteSpace(url))
                candidates.Add(new UrlCandidate(url, kind));
        }

        return candidates.Count == 0 ? null : new EnrichmentHint(candidates);
    }

    /// <summary>
    /// The hint with <paramref name="start"/> set on the candidates naming one of <paramref name="repos"/>,
    /// the <c>owner/repo</c> names whose older versions were walked. Other candidates have histories of their own.
    /// </summary>
    public EnrichmentHint WithStart(SourceStart start, IReadOnlySet<string> repos) =>
        new([.. Candidates.Select(c =>
            GitHubRepo.Parse(c.Url)?.FullName is { } repo && repos.Contains(repo) ? c with { Start = start } : c)]);
}
