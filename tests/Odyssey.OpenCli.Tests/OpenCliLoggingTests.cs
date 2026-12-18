using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Logging;

namespace Odyssey.OpenCli.Tests;

public sealed class OpenCliLoggingTests
{
    [Test]
    public async Task Logging_NotVerbose_OtherProvidersGetInformation()
    {
        var recorded = new RecordingLoggerProvider();
        OpenCliHostFactory.HostConfigurationHook = services => services.AddLogging(b => b.AddProvider(recorded));
        try
        {
            using var log = new RunLog("ody", () => TestLogFolder.Path, "probe", verbose: false, TextWriter.Null, TimeProvider.System);
            await using var provider = OpenCliHostFactory.BuildEngines(log);

            provider.GetRequiredService<ILoggerFactory>().CreateLogger("probe").LogInformation("hello");

            await Assert.That(recorded.Messages).Contains("hello")
                .Because("the log exporter gets what the log file gets");
        }
        finally
        {
            OpenCliHostFactory.HostConfigurationHook = null;
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Messages)
            {
                Messages.Add(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }
}
