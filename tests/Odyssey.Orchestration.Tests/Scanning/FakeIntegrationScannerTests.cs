using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// Suites that use the fake only assert what it was told to answer, so nothing else would notice if its
/// precedence rules flipped.
/// </summary>
public sealed class FakeIntegrationScannerTests
{
    private static ScanRequest Request(Guid integrationId, string? afterVersion = null) =>
        new(integrationId, "Test", "nuget", afterVersion, []);

    private static VersionDelta Delta(string version) => new(version, DateTime.UtcNow, [], null);

    [Test]
    public async Task ScanAsync_WithPerIntegrationVersions_OverridesDefaultFailure()
    {
        var integrationId = Guid.NewGuid();
        var scanner = FakeIntegrationScanner
            .Throwing(new InvalidOperationException("default"))
            .WithVersions(integrationId, Delta("1.0.0"));

        var result = await scanner.ScanAsync(Request(integrationId));

        await Assert.That(result.Versions.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ScanAsync_WithPerIntegrationFailure_OverridesDefaultVersions()
    {
        var integrationId = Guid.NewGuid();
        var scanner = FakeIntegrationScanner
            .Returning(Delta("1.0.0"))
            .FailWith(integrationId, new InvalidOperationException("per id"));

        await Assert.That(async () => await scanner.ScanAsync(Request(integrationId)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ScanAsync_WithUnconfiguredIntegration_FallsBackToTheDefault()
    {
        var scanner = FakeIntegrationScanner
            .Returning(Delta("1.0.0"))
            .WithVersions(Guid.NewGuid(), Delta("2.0.0"), Delta("3.0.0"));

        var result = await scanner.ScanAsync(Request(Guid.NewGuid()));

        await Assert.That(result.Versions.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ScanAsync_WithCancelledToken_ThrowsBeforeProducingAResult()
    {
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await scanner.ScanAsync(Request(Guid.NewGuid()), cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task ScanAsync_CalledRepeatedly_KeepsEveryRequestInOrder()
    {
        var scanner = new FakeIntegrationScanner();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await scanner.ScanAsync(Request(first));
        await scanner.ScanAsync(Request(second));

        await Assert.That(scanner.Calls.Count).IsEqualTo(2);
        await Assert.That(scanner.Calls[0].IntegrationId).IsEqualTo(first);
        await Assert.That(scanner.LastRequest!.IntegrationId).IsEqualTo(second);
    }

    [Test]
    public async Task Calls_IsASnapshot_SoAScanDuringEnumerationCannotBreakIt()
    {
        var scanner = new FakeIntegrationScanner();
        await scanner.ScanAsync(Request(Guid.NewGuid()));

        var calls = scanner.Calls;
        await scanner.ScanAsync(Request(Guid.NewGuid()));

        await Assert.That(calls.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ScanAsync_RespectingTheVersionFloor_KeepsOnlyWhatIsNewerThanAfterVersion()
    {
        var scanner = FakeIntegrationScanner
            .Returning(Delta("1.0.0"), Delta("2.0.0"))
            .RespectingTheVersionFloor();

        var result = await scanner.ScanAsync(Request(Guid.NewGuid(), afterVersion: "1.0.0"));

        await Assert.That(result.Versions.Count).IsEqualTo(1);
        await Assert.That(result.Versions[0].VersionString).IsEqualTo("2.0.0");
    }

    [Test]
    public async Task ScanAsync_RespectingTheVersionFloorWithNothingKnownYet_KeepsEverything()
    {
        var scanner = FakeIntegrationScanner
            .Returning(Delta("1.0.0"), Delta("2.0.0"))
            .RespectingTheVersionFloor();

        var result = await scanner.ScanAsync(Request(Guid.NewGuid()));

        await Assert.That(result.Versions.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ScanAsync_WithoutTheVersionFloor_IgnoresAfterVersion()
    {
        var scanner = FakeIntegrationScanner.Returning(Delta("1.0.0"));

        var result = await scanner.ScanAsync(Request(Guid.NewGuid(), afterVersion: "9.0.0"));

        await Assert.That(result.Versions.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ScanAsync_WithNoConfiguration_FindsNothing()
    {
        var result = await new FakeIntegrationScanner().ScanAsync(Request(Guid.NewGuid()));

        await Assert.That(result.Versions.Count).IsEqualTo(0);
    }
}
