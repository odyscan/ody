using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// Keyed detector and enricher registrations, the same seam an ecosystem package plugs into, so the scanner's
/// real source routing runs in every test.
/// </summary>
internal sealed class FakeScannerRegistrations : IKeyedServiceProvider
{
    private readonly Dictionary<(Type, object?), object> _services = [];

    public void AddDetector(string ecosystem, IVersionDetector detector) =>
        _services[(typeof(IVersionDetector), ecosystem)] = detector;

    public void AddEnricher(ScanSourceType sourceType, IVersionEnricher enricher) =>
        _services[(typeof(IVersionEnricher), sourceType)] = enricher;

    public void AddPackageChangelogLocator(ScanSourceType sourceType, IPackageChangelogLocator locator) =>
        _services[(typeof(IPackageChangelogLocator), sourceType)] = locator;

    public void AddCommitReader(ScanSourceType sourceType, IPublishedCommitReader reader) =>
        _services[(typeof(IPublishedCommitReader), sourceType)] = reader;

    public IntegrationScannerService CreateScanner(
        ILogger<IntegrationScannerService>? logger = null,
        TimeProvider? timeProvider = null,
        ISavedAnswerStore? savedAnswers = null) =>
        new(new VersionSourceFactory(this, NullLogger<VersionSourceFactory>.Instance),
            logger ?? NullLogger<IntegrationScannerService>.Instance,
            timeProvider ?? new FakeTimeProvider(DateTimeOffset.UtcNow) { SkipsWaits = true },
            [],
            BuiltInEcosystems.Facts,
            savedAnswers ?? new NoSavedAnswerStore());

    public object? GetService(Type serviceType) => null;

    public object? GetKeyedService(Type serviceType, object? serviceKey) =>
        _services.GetValueOrDefault((serviceType, serviceKey));

    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
        GetKeyedService(serviceType, serviceKey)
        ?? throw new InvalidOperationException($"No {serviceType.Name} registered for '{serviceKey}'.");
}
