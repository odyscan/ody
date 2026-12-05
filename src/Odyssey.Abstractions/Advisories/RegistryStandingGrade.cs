namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// How a <see cref="RegistryStanding"/> reads on a current-version report: its sentence and its band.
/// </summary>
public static class RegistryStandingGrade
{
    /// <summary>
    /// The sentence stating what the registry now says about <paramref name="version"/>, or <c>null</c>
    /// when the standing is not a finding.
    /// </summary>
    public static string? Sentence(RegistryStanding? standing, string version) => standing switch
    {
        RegistryStanding.Removed => $"Version {version} is no longer available from its registry.",
        RegistryStanding.Delisted =>
            $"Version {version} has been delisted by its registry and will not be selected again.",
        _ => null,
    };

    public static bool IsFinding(RegistryStanding? standing) =>
        standing is RegistryStanding.Delisted or RegistryStanding.Removed;

    /// <summary>
    /// Whether a scan's conclusion retires a standing finding. Only <see cref="RegistryStanding.Offered"/>
    /// does; no conclusion retires nothing.
    /// </summary>
    public static bool FindingMayRetire(RegistryStanding? concludedStanding) =>
        concludedStanding == RegistryStanding.Offered;

    /// <summary>
    /// The <see cref="ReportBand"/> a standing gives a current-version report. Removed is Critical, since
    /// the deployed build can no longer be restored. Delisted still installs, so it is Medium.
    /// </summary>
    public static ReportBand Band(RegistryStanding? standing) => standing switch
    {
        RegistryStanding.Removed => ReportBand.Critical,
        RegistryStanding.Delisted => ReportBand.Medium,
        _ => ReportBand.Low,
    };
}
