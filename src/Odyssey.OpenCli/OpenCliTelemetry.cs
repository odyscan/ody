using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Odyssey.OpenCli;

/// <summary>
/// The Open CLI project's source and meter. <see cref="ConsoleUi.Telemetry.CliTraceExport"/> exports them with
/// every other <c>Odyssey.*</c> name.
/// </summary>
internal static class OpenCliTelemetry
{
    /// <summary>The OTel service name a collector shows for <c>ody</c>.</summary>
    public const string ServiceName = "Odyssey Open CLI";

    public const string Name = "Odyssey.OpenCli";

    public static readonly ActivitySource Source = new(Name);

    public static readonly Meter Meter = new(Name);
}
