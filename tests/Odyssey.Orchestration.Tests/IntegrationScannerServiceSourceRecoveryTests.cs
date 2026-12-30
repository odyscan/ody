using System.Collections.Concurrent;
using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Enrichers.Tests;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A source that fails for a few seconds gets one wait per scan, so it still gives its notes.</summary>
public sealed class IntegrationScannerServiceSourceRecoveryTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 2, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly FakeTimeProvider _clock = new(Start) { SkipsWaits = true };

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(5)]
    public async Task ScanAsync_AHostThatRecoversInFiveSeconds_KeepsTheNotesOfEveryVersion(int healthyAnswers)
    {
        var host = new HostBehindABreaker(_clock, healthyAnswers);

        var (result, _) = await ScanAsync(30, host.AnswerAsync);

        await Assert.That(result.Versions.Where(v => v.Enrichments.Count == 0).Select(v => v.VersionString)).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_ASourceThatStatesAShortWait_IsAskedAgainAfterIt()
    {
        var readyAt = Start.AddSeconds(8);

        var (result, _) = await ScanAsync(3, version => _clock.GetUtcNow() < readyAt
            ? throw new TransientHttpRequestException("busy", retryAfter: readyAt)
            : Task.FromResult(version));

        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
        await Assert.That(_clock.GetUtcNow()).IsEqualTo(readyAt);
    }

    [Test]
    public async Task ScanAsync_ASourceThatKeepsStatingAShortWait_IsSkippedAfterTheFirst()
    {
        var (result, asked) = await ScanAsync(
            30, _ => throw new TransientHttpRequestException("busy", retryAfter: _clock.GetUtcNow().AddSeconds(8)));

        await Assert.That(asked).Count().IsEqualTo(2);
        await Assert.That(_clock.GetUtcNow() - Start).IsEqualTo(TimeSpan.FromSeconds(8));
        await Assert.That(result.Parked.Single().Reason).IsEqualTo(EnrichmentEnding.RateLimited);
    }

    [Test]
    public async Task ScanAsync_ASourceThatStaysDown_CostsOneWaitAndFourRequests()
    {
        var (_, asked) = await ScanAsync(30, _ => throw new TransientHttpRequestException("bad gateway"));

        await Assert.That(asked).Count().IsEqualTo(4);
        await Assert.That(_clock.GetUtcNow() - Start).IsEqualTo(SourceRecovery.UnstatedWait);
    }

    [Test]
    public async Task ScanAsync_ALateComeBackLaterFromTheSameOutage_KeepsTheSource()
    {
        const string failsFirst = "1.2.2";
        const string answersLate = "1.2.3";
        var lateOneIsAsked = new TaskCompletionSource();
        var waitIsOver = new TaskCompletionSource();
        var asked = new ConcurrentDictionary<string, bool>();

        var (result, _) = await ScanAsync(20, async version =>
        {
            var isFirstTry = asked.TryAdd(version, true);
            if (version == failsFirst)
            {
                await lateOneIsAsked.Task;
                if (isFirstTry)
                    throw new TransientHttpRequestException("bad gateway");
                waitIsOver.SetResult();
            }

            if (version == answersLate && isFirstTry)
            {
                lateOneIsAsked.SetResult();
                await waitIsOver.Task;
                throw new TransientHttpRequestException("busy", retryAfter: _clock.GetUtcNow().AddSeconds(3));
            }

            return version;
        });

        await Assert.That(result.Parked).IsEmpty();
        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
    }

    [Test]
    public async Task ScanAsync_AListedPageThatFailsOnce_KeepsTheNotesOfEveryVersion()
    {
        const string pageUrl = "https://changelog.highcharts.com/";
        var (enricher, handler) = GitHubChangelogEnricherSetup.CreateEnricher(_clock);
        handler.AddResponse("changelog.highcharts.com", HttpStatusCode.BadGateway, "");
        var sections = string.Concat(
            Enumerable.Range(0, 3).Select(i => $"<h2>Highcharts v1.2.{i}</h2><ul><li>Fix {i}</li></ul>"));

        var (result, _) = await ScanAsync(3, async version =>
        {
            try
            {
                var notes = await enricher.EnrichVersionAsync(
                    GitHubChangelogEnricherSetup.MakeSource(url: pageUrl), version, null, CancellationToken.None);
                return notes!.Text;
            }
            catch (TransientHttpRequestException)
            {
                handler.AddResponse("changelog.highcharts.com", $"<!doctype html><title>Changelog</title>{sections}");
                throw;
            }
        });

        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
    }

    private async Task<(ScanResult Result, IReadOnlyList<string> Asked)> ScanAsync(
        int versions, Func<string, Task<string>> answer)
    {
        var enricher = new FakeVersionEnricher(answer);
        var firstDay = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var request = IntegrationScannerServiceSetup.ScanWith(
            _registrations,
            enricher,
            [.. Enumerable.Range(0, versions).Select(i => new VersionInfo($"1.2.{i}", firstDay.AddDays(i)))]);

        var result = await _registrations.CreateScanner(timeProvider: _clock).ScanAsync(request, CancellationToken.None);
        return (result, enricher.Asked);
    }

    /// <summary>
    /// A host whose circuit breaker opens after <c>healthyAnswers</c>. It refuses every call for five seconds, then lets
    /// one through, and refuses the others until that one succeeds.
    /// </summary>
    private sealed class HostBehindABreaker(TimeProvider clock, int healthyAnswers)
    {
        private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

        private readonly Lock _lock = new();
        private readonly Gathering _refusedTogether = new(OpenRequestsAfter(healthyAnswers));
        private int _calls;
        private DateTimeOffset? _refusesUntil;
        private bool _hasLetOneThrough;
        private bool _hasRecovered;

        public async Task<string> AnswerAsync(string version)
        {
            if (!LetsThrough())
            {
                await _refusedTogether.PassAsync();
                throw new TransientHttpRequestException("the circuit is open");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20));
            lock (_lock)
                _hasRecovered |= _hasLetOneThrough;
            return version;
        }

        /// <summary>A scan looks its first versions up one by one, and the rest several at once.</summary>
        private static int OpenRequestsAfter(int answers) =>
            answers < SourceBudget.MaxFailedVersionsBeforeParking ? 1 : EnrichmentRun.VersionsAtOnce;

        private bool LetsThrough()
        {
            lock (_lock)
            {
                if (_hasRecovered || _calls++ < healthyAnswers)
                    return true;

                _refusesUntil ??= clock.GetUtcNow() + Pause;
                if (_hasLetOneThrough || clock.GetUtcNow() < _refusesUntil)
                    return false;

                _hasLetOneThrough = true;
                return true;
            }
        }
    }
}
