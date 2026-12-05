using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Generators;

/// <summary>The one-line summary a change report leads with.</summary>
/// <remarks>
/// Kept apart from any generator so it is built from the final report. A generator that wraps another can
/// raise the severity and add changes, which would leave the inner generator's sentence stale.
/// </remarks>
public static class ChangeReportSummary
{
    /// <summary>Builds the summary for a report in its final state.</summary>
    /// <param name="request">The request the versions are read from.</param>
    /// <param name="severity">The final severity, after any escalation.</param>
    /// <param name="breakingChangeCount">Breaking changes in the finished report.</param>
    /// <param name="newFeatureCount">New features in the finished report.</param>
    /// <param name="trailingParts">Extra parts appended in order, such as a wrapping generator's counts.</param>
    public static string Format(
        ReportRequest request,
        Severity severity,
        int breakingChangeCount,
        int newFeatureCount,
        params IEnumerable<string> trailingParts)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(breakingChangeCount);
        ArgumentOutOfRangeException.ThrowIfNegative(newFeatureCount);

        var parts = new List<string>
        {
            $"Severity: {severity}",
            $"upgrade {request.FromVersion} → {request.ToVersion}",
        };

        if (breakingChangeCount > 0)
        {
            parts.Add($"{breakingChangeCount} breaking change(s)");
        }

        if (newFeatureCount > 0)
        {
            parts.Add($"{newFeatureCount} new feature(s)");
        }

        parts.AddRange(trailingParts);

        return string.Join(", ", parts);
    }
}
