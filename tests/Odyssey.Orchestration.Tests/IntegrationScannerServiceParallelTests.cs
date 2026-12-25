using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A scan looks several versions up at once, and answers as if it had read them one by one.</summary>
public sealed class IntegrationScannerServiceParallelTests
{
    private readonly FakeScannerRegistrations _registrations = new();

    [Test]
    public async Task ScanAsync_ManyVersions_LooksUpEightAtOnce()
    {
        var gathering = new Gathering(EnrichmentRun.VersionsAtOnce + 1);

        await ScanAsync(30, async version =>
        {
            if (!IsReadAlone(version))
                await gathering.PassAsync();
            return version;
        });

        await Assert.That(gathering.MostAtOnce).IsEqualTo(EnrichmentRun.VersionsAtOnce);
    }

    [Test]
    public async Task ScanAsync_LaterVersionsAnsweredFirst_KeepsTheVersionsInOrderWithTheirOwnNotes()
    {
        var lastAnswered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var (result, _) = await ScanAsync(10, async version =>
        {
            if (version == "1.2.9")
                lastAnswered.SetResult();
            if (version == "1.2.2")
                await lastAnswered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            return $"Notes of {version}";
        });

        await Assert.That(result.Versions.Select(v => (v.VersionString, v.Enrichments.Single().Text)))
            .IsEquivalentTo(
                Enumerable.Range(0, 10).Select(i => ($"1.2.{i}", $"Notes of 1.2.{i}")),
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(null)]
    [Arguments("1.2.5")]
    public async Task ScanAsync_ManyVersionsOfASourceThatIsDown_AsksForOnlyTwo(string? firstVersion)
    {
        var (_, asked) = await ScanAsync(30, FailSoonAsync, firstVersion);

        await Assert.That(asked).Count().IsEqualTo(2)
            .Because("a source that is down must not get eight requests before the scan gives up on it");
    }

    [Test]
    public async Task ScanAsync_ASourceThatGoesDownPartway_StopsAskingItAndKeepsTheEarlierNotes()
    {
        var (result, asked) = await ScanAsync(
            30, version => IsReadAlone(version) ? Task.FromResult(version) : FailSoonAsync(version));

        const int mostAsked = 2 + EnrichmentRun.VersionsAtOnce + SourceBudget.MaxFailedVersionsBeforeParking;
        await Assert.That(asked.Count).IsLessThanOrEqualTo(mostAsked);
        await Assert.That(result.Versions.Where(v => v.Enrichments.Count > 0).Select(v => v.VersionString))
            .IsEquivalentTo(["1.2.0", "1.2.1"]);
        await Assert.That(result.Versions.Count(v => v.HasUnansweredSource)).IsEqualTo(28);
    }

    private static bool IsReadAlone(string version) => version is "1.2.0" or "1.2.1";

    private static async Task<string> FailSoonAsync(string version)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        throw new InvalidDataException($"no changelog for {version}");
    }

    private async Task<(ScanResult Result, IReadOnlyList<string> Asked)> ScanAsync(
        int versions, Func<string, Task<string>> answer, string? firstVersion = null)
    {
        var enricher = new FakeVersionEnricher(answer);
        var firstDay = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var request = IntegrationScannerServiceSetup.ScanWith(
            _registrations,
            enricher,
            [.. Enumerable.Range(0, versions).Select(i => new VersionInfo($"1.2.{i}", firstDay.AddDays(i)))]);

        var result = await _registrations.CreateScanner().ScanAsync(
            request with
            {
                Sources = [.. request.Sources.Select(s => s.Type == ScanSourceType.Changelog ? s with { FirstVersion = firstVersion } : s)],
            },
            CancellationToken.None);
        return (result, enricher.Asked);
    }
}
