using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// What a report write grades one integration by: its advisory check (unavailable is never clean), its freeze,
/// its open rows, and its manifest paths, sorted for a stable <c>**Declared in:**</c> line.
/// </summary>
internal sealed record ReportInputs(
    InventoryEntry Entry,
    IReadOnlyList<string> ManifestPaths,
    FrozenState Frozen,
    IReadOnlyList<SecurityAdvisory> Advisories,
    bool AdvisoryUnavailable,
    IReadOnlyList<ChangeReportRecord> Existing)
{
    public bool HasAdvisory => Advisories.Count > 0;

    public ChangeReportRecord? OpenCurrentVersionReport(string version) =>
        Existing.FirstOrDefault(r => r.IsCurrentVersionReport
            && string.Equals(r.FromVersion, version, StringComparison.Ordinal));

    /// <summary>The advisories an open update report from <paramref name="version"/> states, or none.</summary>
    public IReadOnlyList<SecurityAdvisory> CarriedAdvisories(string version) =>
        Existing.FirstOrDefault(r => r.CarriesAdvisory && r.IsUpdateFrom(version))?.Content.SecurityAdvisories ?? [];

    public IReadOnlyList<SecurityAdvisory> StatedCurrentVersionAdvisories(string version) =>
        OpenCurrentVersionReport(version)?.Content.SecurityAdvisories ?? [];

    /// <summary>Whether no open row has <paramref name="row"/>'s key, so writing it creates a report.</summary>
    /// <param name="row">The row about to be written.</param>
    public bool IsNew(ChangeReportRecord row) => !Existing.Any(r => r.HasSameKey(row));

    /// <summary>What this run knows about <paramref name="version"/>, to grade it as a current version.</summary>
    /// <param name="version">The version to grade.</param>
    /// <param name="concludedStanding">The standing this scan concluded on the version, or null.</param>
    /// <param name="deprecation">The registry's deprecation note on the version, or empty.</param>
    public CurrentVersionFacts FactsOn(
        string version, RegistryStanding? concludedStanding, string deprecation)
    {
        var open = OpenCurrentVersionReport(version);
        return new()
        {
            FrozenState = Frozen,
            HasAdvisory = HasAdvisory,
            AdvisoryUnavailable = AdvisoryUnavailable,
            ConcludedStanding = concludedStanding,
            StatedStanding = open?.Content.Standing,
            HasStatedAdvisory = open?.CarriesAdvisory == true,
            Deprecation = deprecation,
        };
    }
}
