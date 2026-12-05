using Odyssey.Abstractions.Advisories;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// Grades a report through the shared <see cref="ReportBand"/> rule and maps the band onto <see cref="Severity"/>.
/// </summary>
internal static class ReportGradeExtensions
{
    extension(Severity ownGrade)
    {
        /// <summary>The worse of this grade and the advisories a report states.</summary>
        public Severity GradedBy(IReadOnlyList<SecurityAdvisory> advisories) =>
            ReportBand.Graded(ReportBand.Of(ownGrade), advisories.Select(a => a.Severity)).ToSeverity<Severity>();
    }

    extension(CurrentVersionVerdict verdict)
    {
        /// <summary>A current-version report's severity: the worse of its own band and its advisories.</summary>
        public Severity GradedBy(IReadOnlyList<SecurityAdvisory> advisories) =>
            ReportBand.Graded(ReportBand.CurrentVersionOwn(verdict), advisories.Select(a => a.Severity)).ToSeverity<Severity>();
    }
}
