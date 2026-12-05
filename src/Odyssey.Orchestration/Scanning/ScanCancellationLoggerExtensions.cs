using Microsoft.Extensions.Logging;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Logs the parallel work a cancelled scan leaves faulted.</summary>
internal static class ScanCancellationLoggerExtensions
{
    extension(ILogger logger)
    {
        /// <summary>
        /// On cancel the per-source catch is off, so several tasks can fault while Task.WhenAll throws only one.
        /// </summary>
        /// <param name="tasks">The tasks the scan was awaiting.</param>
        /// <param name="stage">What the tasks were doing, for the log line.</param>
        public void LogFaultsOnCancel(IEnumerable<Task> tasks, string stage)
        {
            foreach (var faulted in tasks.Where(t => t.IsFaulted))
                logger.LogWarning(faulted.Exception, "{Stage} failed while the scan was being cancelled.", stage);
        }
    }
}
