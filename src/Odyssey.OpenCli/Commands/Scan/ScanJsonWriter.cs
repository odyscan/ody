using System.Text.Json;
using System.Text.Json.Nodes;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>Writes the <c>ody scan</c> result as one JSON object.</summary>
internal static class ScanJsonWriter
{
    public static void Write(TextWriter output, ScanOutcome outcome, bool pretty)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome.RepositoryPath);
        ArgumentNullException.ThrowIfNull(outcome.Results);
        ArgumentNullException.ThrowIfNull(outcome.CredentialDenials);
        ArgumentNullException.ThrowIfNull(outcome.Transitive);

        var root = new JsonObject
        {
            ["command"] = ScanCommand.Name,
            ["path"] = outcome.RepositoryPath,
            ["results"] = new JsonArray([.. outcome.OrderedResults.Select(Result)]),
            ["credentialDenials"] = new JsonArray([.. outcome.CredentialDenials.Select(Denial)]),
            ["parkedSources"] = new JsonArray([.. outcome.ParkedSources.Select(Parked)]),
            ["notesGaps"] = new JsonArray([.. outcome.NotesGaps.Select(Gap)]),
            ["transitive"] = Transitive(outcome.Transitive),
            ["summary"] = Summary(outcome),
        };

        output.WriteLine(root.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }

    private static JsonNode Result(ScanIntegrationResult result) => new JsonObject
    {
        ["ecosystem"] = result.Entry.Ecosystem,
        ["identifier"] = result.Entry.Identifier,
        ["currentVersion"] = result.Entry.ResolvedVersion,
        ["status"] = result.StatusWord,
        ["versionsFound"] = result.VersionsFound,
        ["reportsCreated"] = result.ReportsCreated,
        ["suppressed"] = result.Suppressed,
        ["securityOverrides"] = result.Overrides,
        ["securityAdvisories"] = result.Vulnerable,
        ["notVulnChecked"] = result.NotChecked,
        ["credentialWithheld"] = result.CredentialWithheld,
        ["error"] = string.IsNullOrEmpty(result.Error) ? null : result.Error,
    };

    private static JsonNode Denial(CredentialDenialReport report) => new JsonObject
    {
        ["host"] = report.Denial.Host,
        ["configFile"] = report.Denial.DeclaringConfigPath,
        ["reason"] = report.Denial.Reason.MetricOutcome,
        ["description"] = report.Denial.Reason.Description,
        ["remedy"] = report.Remedy,
        ["identifiers"] = JsonSerializer.SerializeToNode(report.Identifiers),
    };

    private static JsonNode Parked(ParkedSourceSummary parked) => new JsonObject
    {
        ["sourceType"] = parked.SourceType,
        ["reason"] = parked.Reason.ReportText,
        ["integrations"] = parked.Integrations,
        ["versionsWithoutNotes"] = parked.VersionsWithoutNotes,
        ["remedy"] = string.IsNullOrEmpty(parked.Remedy) ? null : parked.Remedy,
    };

    private static JsonNode Gap(NotesGap gap) => new JsonObject
    {
        ["reason"] = gap.Reason,
        ["versions"] = gap.Versions,
        ["largest"] = new JsonArray([
            .. gap.Largest.Select(p => new JsonObject { ["identifier"] = p.Identifier, ["versions"] = p.Versions }),
        ]),
        ["otherPackages"] = gap.OtherPackages,
    };

    private static JsonObject Transitive(TransitiveScanSummary transitive) => new()
    {
        ["checked"] = transitive.Result.Checked,
        ["securityAdvisories"] = transitive.Result.Vulnerable,
        ["reportsCreated"] = transitive.Result.Written,
        ["notVulnChecked"] = transitive.Result.NotChecked,
        ["privateFeed"] = transitive.Result.PrivateFeed,
        ["noLockFile"] = JsonSerializer.SerializeToNode(transitive.NoLockFile),
    };

    private static JsonObject Summary(ScanOutcome outcome)
    {
        var counts = ScanSummaryCounts.From(outcome.Results);
        return new JsonObject
        {
            ["scanned"] = counts.Scanned,
            ["withNewVersions"] = counts.WithNewVersions,
            ["reportsCreated"] = counts.TotalReports,
            ["suppressed"] = counts.Suppressed,
            ["securityOverrides"] = counts.Overrides,
            ["securityAdvisories"] = counts.Vulnerable,
            ["notVulnChecked"] = counts.NotChecked,
            ["pruned"] = outcome.PrunedReports,
            ["failed"] = counts.Failed,
            ["credentialDenied"] = counts.CredentialDenied,
            ["notesRecovered"] = outcome.Results.Sum(r => r.NotesRecovered),
            ["notesUpgraded"] = outcome.Results.Sum(r => r.NotesUpgraded),
            ["reportsUpdated"] = outcome.Results.Sum(r => r.ReportsUpdated),
        };
    }
}
