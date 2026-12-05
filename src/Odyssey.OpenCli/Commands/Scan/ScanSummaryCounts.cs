namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// A scan's totals, shared by the text and JSON writers. <paramref name="WithNewVersions"/> counts integrations
/// with a version found, even a frozen one whose report was suppressed. <paramref name="TotalReports"/> counts
/// reports written, overrides included and suppressed ones not. <paramref name="CredentialDenied"/> counts
/// integrations polled anonymously because the trust gate withheld a credential.
/// </summary>
internal sealed record ScanSummaryCounts(
    int Scanned,
    int WithNewVersions,
    int TotalReports,
    int Suppressed,
    int Overrides,
    int NotChecked,
    int Vulnerable,
    int Failed,
    int CredentialDenied)
{
    public static ScanSummaryCounts From(IReadOnlyList<ScanIntegrationResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var withNew = 0;
        var totalReports = 0;
        var suppressed = 0;
        var overrides = 0;
        var notChecked = 0;
        var vulnerable = 0;
        var failed = 0;
        var credentialDenied = 0;

        foreach (var result in results)
        {
            if (result.VersionsFound > 0)
            {
                withNew++;
            }

            totalReports += result.ReportsCreated;
            suppressed += result.Suppressed;
            overrides += result.Overrides;
            notChecked += result.NotChecked;
            vulnerable += result.Vulnerable;

            if (result.IsFailed)
            {
                failed++;
            }

            if (result.CredentialWithheld)
            {
                credentialDenied++;
            }
        }

        return new ScanSummaryCounts(
            results.Count, withNew, totalReports, suppressed, overrides, notChecked, vulnerable, failed, credentialDenied);
    }
}
