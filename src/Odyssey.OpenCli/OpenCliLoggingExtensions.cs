using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Odyssey.ConsoleUi.Telemetry;

namespace Odyssey.OpenCli;

internal static class OpenCliLoggingExtensions
{
    extension(ILoggingBuilder logging)
    {
        /// <summary>
        /// The CLI's console logging: from <see cref="LogLevel.Information"/> under <c>--verbose</c>, otherwise
        /// from <see cref="LogLevel.Warning"/>, every line on stderr so stdout stays clean for piped and JSON
        /// output. Log export is not affected.
        /// </summary>
        public ILoggingBuilder AddOpenCliConsole(bool verbose) =>
            logging
                .AddFilter<ConsoleLoggerProvider>(null, verbose ? LogLevel.Information : LogLevel.Warning)
                .AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace)
                .AddCliLogExport();
    }
}
