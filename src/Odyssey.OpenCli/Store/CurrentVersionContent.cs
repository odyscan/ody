using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Store;

/// <summary>What a report on the current version says, for <see cref="ChangeReportRecord.OnCurrentVersion"/>.</summary>
/// <param name="Summary">The report's summary line.</param>
/// <param name="Severity">How severe the report is.</param>
/// <param name="Paths">The manifests or lock files that pin the version.</param>
/// <param name="Advisories">The security advisories that affect the version.</param>
internal sealed record CurrentVersionContent(
    string Summary, Severity Severity, IReadOnlyList<string> Paths, IReadOnlyList<SecurityAdvisory> Advisories)
{
    /// <summary>The registry standing, when it is a finding.</summary>
    public RegistryStanding? Standing { get; init; }

    /// <summary>The registry's deprecation message, or empty when the version is not deprecated.</summary>
    public string Deprecation { get; init; } = string.Empty;
}
