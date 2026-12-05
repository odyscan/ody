using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using IVersionDetector = Odyssey.Abstractions.Scanner.IVersionDetector;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class VersionSourceFactoryTests
{
    private const string EcosystemNoSourceTypeSpells = "rest-api";

    private static VersionSourceFactory BuildOpenSourceFactory()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIntegrationScanner();
        return services.BuildServiceProvider().GetRequiredService<VersionSourceFactory>();
    }

    [Test]
    public async Task GetDetector_ForNuGetEcosystem_ReturnsNonNullDetector()
    {
        var factory = BuildOpenSourceFactory();

        var detector = factory.GetDetector(NuGetEcosystem.Key);

        await Assert.That(detector).IsNotNull();
    }

    [Test]
    public async Task GetDetector_ForNpmEcosystem_ReturnsNonNullDetector()
    {
        var factory = BuildOpenSourceFactory();

        var detector = factory.GetDetector(NpmEcosystem.Key);

        await Assert.That(detector).IsNotNull();
    }

    [Test]
    public async Task GetDetector_ForRestApiWithoutRestApiScanner_ReturnsNull()
    {
        var factory = BuildOpenSourceFactory();

        var detector = factory.GetDetector(EcosystemNoSourceTypeSpells);

        await Assert.That(detector).IsNull().Because("a host adds this detector; this package does not register one");
    }

    [Test]
    public async Task GetDetector_ForUnknownEcosystem_ReturnsNull()
    {
        var factory = BuildOpenSourceFactory();

        var detector = factory.GetDetector("unknown-ecosystem");

        await Assert.That(detector).IsNull();
    }

    [Test]
    public async Task GetDetector_ForASourceNamingNoEcosystem_ReturnsNull()
    {
        var factory = BuildOpenSourceFactory();

        var detector = factory.GetDetector(string.Empty);

        await Assert.That(detector).IsNull()
            .Because("SeparateSources asks about every source, and an enrichment source has an empty ecosystem");
    }

    [Test]
    public async Task SeparateSources_ChoosesDetectorsByEcosystem_NotBySourceType()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton(EcosystemNoSourceTypeSpells, Substitute.For<IVersionDetector>());
        services.AddKeyedSingleton(NuGetEcosystem.Key, Substitute.For<IVersionDetector>());
        var factory = new VersionSourceFactory(
            services.BuildServiceProvider(), new CapturingLogger<VersionSourceFactory>());

        var restSource = new ConfiguredSource(
            ScanSourceType.OpenApiSpec,
            "https://api.example.com/openapi.json",
            Ecosystem: EcosystemNoSourceTypeSpells)
        { Credential = AuthCredential.None };
        var enrichmentSource = new ConfiguredSource(
            ScanSourceType.NuGet,
            "https://api.nuget.org/v3/index.json")
        { Credential = AuthCredential.None };

        var (detectors, _) = factory.SeparateSources([restSource, enrichmentSource]);

        await Assert.That(detectors).IsEquivalentTo(new[] { restSource })
            .Because("no detector is keyed by the first source's type and one is keyed by the second's, so only "
                + "routing on the ecosystem gets both right");
    }

    [Test]
    public async Task SeparateSources_SourceNamesAnEcosystemNothingHandles_LogsWarning()
    {
        var logger = new CapturingLogger<VersionSourceFactory>();
        var factory = new VersionSourceFactory(new ServiceCollection().BuildServiceProvider(), logger);

        var orphan = new ConfiguredSource(
            ScanSourceType.NuGet,
            "https://api.nuget.org/v3/index.json",
            Ecosystem: NuGetEcosystem.Key)
        { Credential = AuthCredential.None };

        var (detectors, _) = factory.SeparateSources([orphan]);

        await Assert.That(detectors).IsEmpty();
        await Assert.That(logger.Warnings).HasSingleItem()
            .Because("a wiring mistake left silent would read as a clean \"no new versions\"");
        await Assert.That(logger.Warnings.Single()).Contains(NuGetEcosystem.Key);
    }

    [Test]
    public async Task SeparateSources_EnrichmentSourceNamingNoEcosystem_IsDroppedQuietly()
    {
        var logger = new CapturingLogger<VersionSourceFactory>();
        var factory = new VersionSourceFactory(new ServiceCollection().BuildServiceProvider(), logger);

        var changelog = new ConfiguredSource(
            ScanSourceType.Changelog, "https://example.com/CHANGELOG.md")
        { Credential = AuthCredential.None };

        var (detectors, _) = factory.SeparateSources([changelog]);

        await Assert.That(detectors).IsEmpty();
        await Assert.That(logger.Warnings).IsEmpty()
            .Because("an empty ecosystem means \"not a registry source\", so a warning would fire on every changelog source");
    }
}
