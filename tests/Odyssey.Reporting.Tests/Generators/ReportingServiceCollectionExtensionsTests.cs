using Microsoft.Extensions.DependencyInjection;
using Odyssey.Reporting.Generators;

namespace Odyssey.Reporting.Tests.Generators;

public sealed class ReportingServiceCollectionExtensionsTests
{
    [Test]
    [Arguments(ServiceLifetime.Scoped)]
    [Arguments(ServiceLifetime.Singleton)]
    public async Task AddRuleBasedReportGenerator_RegistersTheGeneratorWithTheGivenLifetime(ServiceLifetime lifetime)
    {
        var services = new ServiceCollection();

        services.AddRuleBasedReportGenerator(lifetime);

        var registration = services.Single(descriptor => descriptor.ServiceType == typeof(IReportGenerator));
        await Assert.That(registration.ImplementationType).IsEqualTo(typeof(RuleBasedReportGenerator));
        await Assert.That(registration.Lifetime).IsEqualTo(lifetime);
    }
}
