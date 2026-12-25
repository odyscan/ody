using System.Text.Json.Serialization;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.Reporting.Models;

/// <summary>A report's changes, sorted into categories.</summary>
public sealed record ChangeReportMetadata(
    string[] BreakingChanges,
    string[] Deprecations,
    string[] NewFeatures,
    string[] MigrationSteps
)
{
    /// <summary>Caveats about the target version that its registry metadata shows.</summary>
    public string[] CompatibilityNotes { get; init; } = [];

    /// <summary>The types that lost public names; each one breaks the code that uses it.</summary>
    public RemovedApi[] RemovedApis { get; init; } = [];

    /// <summary>
    /// The oldest version whose notes state each breaking change, by the change's text. Empty on reports stored
    /// before it; a change that registry metadata shows has no entry.
    /// </summary>
    public IReadOnlyDictionary<string, string> BreakingChangeVersions { get; init; } =
        new Dictionary<string, string>();

    /// <summary>The versions the report covers, oldest first.</summary>
    public ReportedVersion[] Versions { get; init; } = [];

    /// <summary>The two ends' licenses when they differ, otherwise null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LicenseChange? LicenseChange { get; init; }
}
