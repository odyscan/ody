using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// One kind of source the scan parked, summed over integrations: one per source type and reason. Each integration
/// has its own budget, so an exhausted quota parks the source again in every integration after the first.
/// <paramref name="VersionsWithoutNotes"/> counts the versions those integrations were left without release notes
/// for. <paramref name="Remedy"/> says how to stop it happening, or is empty when Odyssey knows of none.
/// </summary>
internal sealed record ParkedSourceSummary(
    string SourceType, EnrichmentEnding Reason, int Integrations, int VersionsWithoutNotes, string Remedy)
{
    /// <summary>
    /// One summary per source type and reason parked across <paramref name="results"/>, ordered by type word.
    /// <paramref name="tokenReader"/> is read only when a GitHub quota was hit, since the read can launch gh.
    /// </summary>
    public static async Task<IReadOnlyList<ParkedSourceSummary>> FromAsync(
        IReadOnlyList<ScanIntegrationResult> results, AmbientGitHubTokenReader tokenReader)
    {
        var parked = results.SelectMany(r => r.Parked).ToList();
        var gitHubAnonymous = parked.Any(p => IsAnonymousGitHubQuota(p.SourceType, p.Reason))
            && await tokenReader.GetCredentialAsync().ConfigureAwait(false) == AuthCredential.None;
        return Summarize(parked, gitHubAnonymous);
    }

    private static IReadOnlyList<ParkedSourceSummary> Summarize(IEnumerable<ParkedSource> parked, bool gitHubAnonymous) =>
    [
        .. parked
            .GroupBy(p => (p.SourceType, p.Reason))
            .OrderBy(g => g.Key.SourceType.Word, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Reason.ReportText, StringComparer.Ordinal)
            .Select(g => new ParkedSourceSummary(
                g.Key.SourceType.Word,
                g.Key.Reason,
                g.Count(),
                g.Sum(p => p.VersionsWithoutNotes),
                gitHubAnonymous && IsAnonymousGitHubQuota(g.Key.SourceType, g.Key.Reason)
                    ? $"set {AmbientGitHubToken.VariableSummary}, or sign in with gh, to raise the limit"
                    : string.Empty)),
    ];

    private static bool IsAnonymousGitHubQuota(ScanSourceType sourceType, EnrichmentEnding reason) =>
        sourceType == ScanSourceType.GitHubReleases && reason == EnrichmentEnding.RateLimited;
}
