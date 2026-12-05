using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Odyssey.OpenCli.Tests;

public sealed class OpenCliLoggingTests
{
    [Test]
    public async Task Logging_NotVerbose_FiltersOnlyTheConsole()
    {
        var recorded = new RecordingLoggerProvider();
        OpenCliHostFactory.HostConfigurationHook = services => services.AddLogging(b => b.AddProvider(recorded));
        try
        {
            await using var provider = OpenCliHostFactory.BuildEngines(verbose: false);

            provider.GetRequiredService<ILoggerFactory>().CreateLogger("probe").LogInformation("hello");

            await Assert.That(recorded.Messages).Contains("hello")
                .Because("--verbose only affects the console; other providers, the log exporter included, get Information");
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
