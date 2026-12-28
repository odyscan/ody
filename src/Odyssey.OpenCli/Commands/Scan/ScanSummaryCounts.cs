namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>A scan's totals, shared by the text and JSON writers.</summary>
internal sealed record ScanSummaryCounts
{
    public required int Scanned { get; init; }

    /// <summary>Integrations with a version found, even a frozen one whose report was suppressed.</summary>
    public required int WithNewVersions { get; init; }

    /// <summary>Reports written, overrides included and suppressed ones not.</summary>
    public required int TotalReports { get; init; }

    public required int Suppressed { get; init; }

    public required int Overrides { get; init; }

    public required int NotChecked { get; init; }

    public required int Vulnerable { get; init; }

    public required int Failed { get; init; }

    /// <summary>Integrations polled anonymously because the trust gate withheld a credential.</summary>
    public required int CredentialDenied { get; init; }

    public required int NotesRecovered { get; init; }

    public required int NotesUpgraded { get; init; }

    public required int ReportsUpdated { get; init; }

    public static ScanSummaryCounts From(IReadOnlyList<ScanIntegrationResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        return new ScanSummaryCounts
        {
            Scanned = results.Count,
            WithNewVersions = results.Count(r => r.VersionsFound > 0),
            TotalReports = results.Sum(r => r.ReportsCreated),
            Suppressed = results.Sum(r => r.Suppressed),
            Overrides = results.Sum(r => r.Overrides),
            NotChecked = results.Sum(r => r.NotChecked),
            Vulnerable = results.Sum(r => r.Vulnerable),
            Failed = results.Count(r => r.IsFailed),
            CredentialDenied = results.Count(r => r.CredentialWithheld),
            NotesRecovered = results.Sum(r => r.NotesRecovered),
            NotesUpgraded = results.Sum(r => r.NotesUpgraded),
            ReportsUpdated = results.Sum(r => r.ReportsUpdated),
        };
    }
}
