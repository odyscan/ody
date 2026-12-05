using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

internal static class MarkdownReportFormatterSetup
{
    internal static ChangeReportResult Report(string summary, Severity severity) =>
        new(summary, severity, new ChangeReportMetadata([], [], [], []));

    /// <summary>A report row on a declared integration, for rendering.</summary>
    internal static ChangeReportRecord Row(
        string ecosystem, string identifier, string fromVersion, string toVersion, ChangeReportContent content) =>
        new()
        {
            IntegrationId = Guid.Empty,
            Ecosystem = ecosystem,
            Identifier = identifier,
            FromVersion = fromVersion,
            ToVersion = toVersion,
            GeneratedAt = DateTime.MinValue,
            Content = content,
        };
}
