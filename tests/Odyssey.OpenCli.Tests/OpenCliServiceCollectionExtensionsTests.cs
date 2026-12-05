using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Orchestration.Discovery.Services;
using Odyssey.Orchestration.Scanning;
using Odyssey.Reporting.Generators;

namespace Odyssey.OpenCli.Tests;

public sealed class OpenCliServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(bool verbose = false) =>
        new ServiceCollection().AddOpenCliEngines(verbose).BuildServiceProvider();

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
    public async Task AddOpenCliEngines_Default_StopsAtWarning()
    {
        await using var provider = BuildProvider();

        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Odyssey.Test");

        await Assert.That(logger.IsEnabled(LogLevel.Information)).IsFalse();
        await Assert.That(logger.IsEnabled(LogLevel.Warning)).IsTrue();
    }

    [Test]
    public async Task AddOpenCliEngines_Verbose_RestoresInformation()
    {
        await using var provider = BuildProvider(verbose: true);

        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Odyssey.Test");

        await Assert.That(logger.IsEnabled(LogLevel.Information)).IsTrue();
    }
}
