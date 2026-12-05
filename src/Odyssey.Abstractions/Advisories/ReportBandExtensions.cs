namespace Odyssey.Abstractions.Advisories;

/// <summary>The one grading rule every report writer shares, and the one mapping onto a severity enum.</summary>
public static class ReportBandExtensions
{
    extension(ReportBand)
    {
        /// <summary>The worse of a report's own band and the band of the advisories it states.</summary>
        public static ReportBand Graded(ReportBand ownBand, IEnumerable<string> advisorySeverities) =>
            AdvisoryGrade.Band(advisorySeverities) is { } advisoryBand ? Worse(ownBand, advisoryBand) : ownBand;

        /// <summary>
        /// A current-version report's own band, before advisories: its standing's, or Medium when it states a
        /// sunset or a deprecation.
        /// </summary>
        public static ReportBand CurrentVersionOwn(CurrentVersionVerdict verdict) =>
            ReportBand.CurrentVersionOwn(verdict.StandingFinding, verdict.HasSunset || verdict.HasDeprecation);

        /// <summary>The same band from what a stored row states.</summary>
        public static ReportBand CurrentVersionOwn(RegistryStanding? standingFinding, bool hasMediumFinding) =>
            Worse(RegistryStandingGrade.Band(standingFinding), hasMediumFinding ? ReportBand.Medium : ReportBand.Low);

        /// <summary>
        /// The band named like <paramref name="severity"/>, or Low for a value outside its enum. A caller's
        /// severity enum carries the band names, and its grading tests run every member through this.
        /// </summary>
        public static ReportBand Of<TSeverity>(TSeverity severity)
            where TSeverity : struct, Enum =>
            NamedLike(severity, ReportBand.Low);
    }

    extension(ReportBand band)
    {
        /// <summary>
        /// The member of <typeparamref name="TSeverity"/> named like this band, or its Low when it names none.
        /// </summary>
        public TSeverity ToSeverity<TSeverity>()
            where TSeverity : struct, Enum =>
            NamedLike(band, NamedLike<TSeverity>(ReportBand.Low, default));
    }

    private static TEnum NamedLike<TEnum>(Enum value, TEnum fallback)
        where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value.ToString(), out var named) && Enum.IsDefined(named) ? named : fallback;

    private static ReportBand Worse(ReportBand a, ReportBand b) => a >= b ? a : b;
}
