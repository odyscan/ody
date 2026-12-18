using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Logging;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Orchestration.Scanning;
using Odyssey.Reporting.Generators;

namespace Odyssey.OpenCli.Tests;

public sealed class OpenCliServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(RunLog? log = null) =>
        new ServiceCollection().AddOpenCliEngines(log).BuildServiceProvider();

    private static RunLog Log(bool verbose) =>
        new("ody", () => TestLogFolder.Path, "probe", verbose, TextWriter.Null, TimeProvider.System);

    [Test]
    public async Task AddOpenCliEngines_RegistersIntegrationScanner()
    {
        await using var provider = BuildProvider();

        await Assert.That(provider.GetService<IIntegrationScanner>()).IsNotNull();
    }

    [Test]
    public async Task AddOpenCliEngines_RegistersDiscoveryEngine()
    {
        await using var provider = BuildProvider();

        await Assert.That(provider.GetService<IDiscoveryEngine>()).IsNotNull();
    }

    [Test]
    public async Task AddOpenCliEngines_RegistersReportGenerator_ResolvableFromRootProvider()
    {
        await using var provider = BuildProvider();

        await Assert.That(provider.GetService<IReportGenerator>()).IsNotNull();
    }

    [Test]
    public async Task AddOpenCliEngines_Default_LogsFromInformation()
    {
        using var log = Log(verbose: false);
        await using var provider = BuildProvider(log);

        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Odyssey.Test");

        await Assert.That(logger.IsEnabled(LogLevel.Debug)).IsFalse();
        await Assert.That(logger.IsEnabled(LogLevel.Information)).IsTrue();
    }

    [Test]
    public async Task AddOpenCliEngines_Verbose_LogsFromDebug()
    {
        using var log = Log(verbose: true);
        await using var provider = BuildProvider(log);

        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Odyssey.Test");

        await Assert.That(logger.IsEnabled(LogLevel.Debug)).IsTrue();
    }
}
