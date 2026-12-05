using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Logs the <c>change_reports</c> rows a report write retires.</summary>
internal static class RetiredReportLoggerExtensions
{
    extension(ILogger logger)
    {
        public void LogRetired(IEnumerable<ChangeReportRecord> rows, string reason)
        {
            foreach (var row in rows)
            {
                logger.LogDebug(
                    "Retired {Reason} change report {Ecosystem}/{Name} {From}→{To}.",
                    reason,
                    row.Ecosystem,
                    row.Identifier,
                    row.FromVersion,
                    row.ToVersion);
            }
        }
    }
}
