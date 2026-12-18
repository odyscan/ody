using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Logging;
using Odyssey.ConsoleUi.Telemetry;

namespace Odyssey.OpenCli;

internal static class OpenCliLoggingExtensions
{
    extension(ILoggingBuilder logging)
    {
        /// <summary>
        /// The CLI's logging: the run's log file, and stderr under <c>--verbose</c>. stdout stays clean for piped
        /// and JSON output. Log export gets the same level.
        /// </summary>
        public ILoggingBuilder AddOpenCliLog(RunLog log) =>
            logging
                .SetMinimumLevel(log.MinimumLevel)
                .AddProvider(log)
                .AddCliLogExport();
    }
}
