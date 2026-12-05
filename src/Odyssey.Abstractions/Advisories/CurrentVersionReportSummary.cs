namespace Odyssey.Abstractions.Advisories;

/// <summary>The summary of a current-version report: one sentence per finding on the version.</summary>
public static class CurrentVersionReportSummary
{
    /// <summary>The summary for a current-version report on <paramref name="version"/>.</summary>
    /// <exception cref="InvalidOperationException">
    /// No fact is a finding. A current-version report exists to state one, and a blank summary would reach
    /// a reader.
    /// </exception>
    public static string Build(
        string version, bool hasAdvisory, RegistryStanding? standing, DateTime? sunsetAt = null, string? deprecation = null)
    {
        var findings = new List<string>(4);

        if (hasAdvisory)
        {
            findings.Add($"Security advisory affects the current version {version}.");
        }

        if (RegistryStandingGrade.Sentence(standing, version) is { } standingSentence)
        {
            findings.Add(standingSentence);
        }

        if (sunsetAt is { } shutdown)
        {
            findings.Add($"The provider announced this API shuts down on {shutdown:yyyy-MM-dd}.");
        }

        if (!string.IsNullOrEmpty(deprecation))
        {
            findings.Add(deprecation);
        }

        if (findings.Count == 0)
        {
            throw new InvalidOperationException(
                $"A current-version report for version {version} was built with no finding.");
        }

        return string.Join(" ", findings);
    }
}
