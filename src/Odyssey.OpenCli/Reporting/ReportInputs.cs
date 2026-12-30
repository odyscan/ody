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
    /// <summary>
    /// The manifests that run the integration's version. <see cref="ManifestPaths"/> also has those that declare another.
    /// </summary>
    public required IReadOnlyList<string> CurrentVersionPaths { get; init; }

    /// <summary>The advisories an update report states that this scan retires because its target was withdrawn.</summary>
    private IReadOnlyList<SecurityAdvisory> Orphaned { get; init; } = [];

    public bool HasAdvisory => Advisories.Count > 0;

    /// <summary>
    /// The inputs once <paramref name="withdrawn"/> is retired. Its advisories count as stated on the current version,
    /// so a check that cannot run keeps them.
    /// </summary>
    /// <param name="withdrawn">The open update report whose target was withdrawn.</param>
    public ReportInputs Without(ChangeReportRecord withdrawn) =>
        this with
        {
            Existing = [.. Existing.Where(r => !r.HasSameKey(withdrawn))],
            Orphaned = withdrawn.Content.SecurityAdvisories,
        };

    public ChangeReportRecord? OpenCurrentVersionReport(string version) =>
        Existing.FirstOrDefault(r => r.IsCurrentVersionReport
            && string.Equals(r.FromVersion, version, StringComparison.Ordinal));

    /// <summary>The advisories an open update report from <paramref name="version"/> states, or none.</summary>
    public IReadOnlyList<SecurityAdvisory> CarriedAdvisories(string version) =>
        Existing.FirstOrDefault(r => r.CarriesAdvisory && r.IsUpdateFrom(version))?.Content.SecurityAdvisories ?? [];

    public IReadOnlyList<SecurityAdvisory> StatedCurrentVersionAdvisories(string version) =>
        [.. (OpenCurrentVersionReport(version)?.Content.SecurityAdvisories ?? []).UnionBy(Orphaned, a => a.Id)];

    /// <summary>
    /// Whether an open update report from <paramref name="version"/> states every advisory known on it: those this run
    /// found or, when its check could not run, those the open current-version report states.
    /// </summary>
    /// <param name="version">The version the workspace runs.</param>
    public bool UpdateStatesAdvisories(string version)
    {
        var known = AdvisoryUnavailable ? StatedCurrentVersionAdvisories(version) : Advisories;
        var stated = CarriedAdvisories(version).Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
        return stated.Count > 0 && known.All(a => stated.Contains(a.Id));
    }

    /// <summary>Whether the open update report states an advisory no open row stated in <paramref name="before"/>.</summary>
    /// <param name="before">The inputs as this scan read them.</param>
    /// <param name="version">The version the workspace runs.</param>
    public bool UpdateStatesMoreThan(ReportInputs before, string version) =>
        CarriedAdvisories(version)
            .ExceptBy(
                before.CarriedAdvisories(version).Concat(before.StatedCurrentVersionAdvisories(version)).Select(a => a.Id),
                a => a.Id)
            .Any();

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
            HasStatedAdvisory = StatedCurrentVersionAdvisories(version).Count > 0 || CarriedAdvisories(version).Count > 0,
            Deprecation = deprecation,
        };
    }
}
