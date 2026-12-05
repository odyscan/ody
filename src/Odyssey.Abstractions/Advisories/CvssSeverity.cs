using System.Globalization;

namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// Maps a numeric CVSS base score to the CVSS v3.x severity rating, for a source that states only a score.
/// </summary>
public static class CvssSeverity
{
    /// <summary>
    /// The band (<c>None</c> to <c>Critical</c>) for a CVSS base score. Scores outside 0–10 take the nearest
    /// band. A non-finite score is unknown and bands to <c>None</c>, not <c>Critical</c>.
    /// </summary>
    public static string Band(double score) => score switch
    {
        _ when !double.IsFinite(score) => "None",
        < 0.1 => "None",
        < 4.0 => "Low",
        < 7.0 => "Medium",
        < 9.0 => "High",
        _ => "Critical",
    };

    /// <summary>
    /// Whether <paramref name="severity"/> is an invariant-culture decimal score; <c>NaN</c> and <c>Infinity</c> are
    /// rejected. Group separators are not allowed, since they would read <c>"1,0"</c> as <c>10</c>.
    /// </summary>
    public static bool TryParseScore(string? severity, out double score) =>
        double.TryParse(severity, NumberStyles.Float, CultureInfo.InvariantCulture, out score)
        && double.IsFinite(score);

    /// <summary>
    /// Maps a severity to a band name where it can: a score through <see cref="Band"/>, a band in any case
    /// to its usual spelling (GHSA's <c>Moderate</c> is <c>Medium</c>). Anything else, such as a CVSS vector,
    /// is returned as is.
    /// </summary>
    public static string NormalizeBand(string severity)
    {
        if (TryParseScore(severity, out var score))
        {
            return Band(score);
        }

        return severity.ToUpperInvariant() switch
        {
            "NONE" => "None",
            "LOW" => "Low",
            "MEDIUM" or "MODERATE" => "Medium",
            "HIGH" => "High",
            "CRITICAL" => "Critical",
            _ => severity,
        };
    }

    /// <summary>Whether <paramref name="score"/> is inside the CVSS range of 0 to 10, both ends included.</summary>
    /// <remarks>
    /// Kept apart from <see cref="TryParseScore"/>, because <see cref="NormalizeBand"/> must still band an
    /// out-of-range score. NaN and both infinities fail the range test.
    /// </remarks>
    public static bool IsScorable(double score) => score is >= 0.0 and <= 10.0;

    /// <summary>
    /// The CVSS base score in <paramref name="severity"/>: <c>Score</c> when in range, else <c>OutOfRange</c> with the
    /// rejected number, which the caller logs and counts. Both are null when no score was stated.
    /// </summary>
    public static (double? Score, double? OutOfRange) ReadScore(string? severity) =>
        !TryParseScore(severity, out var score) ? (null, null)
        : IsScorable(score) ? (score, null)
        : (null, score);
}
