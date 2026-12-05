using System.Diagnostics;

namespace Odyssey.Reporting;

internal static class ReportingTelemetry
{
    public const string Name = "Odyssey.Reporting";
    public const string GenerateSpanName = "odyssey.report.generate";
    public static readonly ActivitySource Source = new(Name);
}
