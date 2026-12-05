namespace Odyssey.Abstractions.Advisories;

/// <summary>The <see cref="ReportBand"/> the advisories on a report give it.</summary>
internal static class AdvisoryGrade
{
    /// <summary>
    /// The worst band among <paramref name="severities"/> (each a <see cref="SecurityAdvisory.Severity"/>),
    /// or null when there are none.
    /// </summary>
    public static ReportBand? Band(IEnumerable<string> severities) =>
        severities.Select(severity => (ReportBand?)Of(severity)).Max();

    private static ReportBand Of(string severity) => CvssSeverity.NormalizeBand(severity) switch
    {
        "None" or "Low" => ReportBand.Low,
        "Medium" => ReportBand.Medium,
        "Critical" => ReportBand.Critical,
        _ => ReportBand.High,
    };
}
