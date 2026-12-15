using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// <see cref="IntegrationScannerServiceScanAsyncTests"/> covers the budget's rules end to end. These cover
/// what a whole scan cannot reach: what the budget keys on, and which warnings repeat.
/// </summary>
public sealed class SourceBudgetTests
{
    private static readonly DateTimeOffset Now = new(2026, 08, 28, 12, 00, 00, TimeSpan.Zero);

    private const string DefaultUrl = "https://github.com/test/repo";

    private static ConfiguredSource Source(string url = DefaultUrl) =>
        new(ScanSourceType.Changelog, url, null) { Credential = AuthCredential.None };

    private static (SourceBudget Budget, CapturingLogger Logger) BudgetAt(DateTimeOffset now)
    {
        var logger = new CapturingLogger();
        return (new SourceBudget(new FakeTimeProvider(now), logger), logger);
    }

    [Test]
    public async Task MayAsk_ForASourceNothingHasHappenedTo_IsTrue()
    {
        var (budget, logger) = BudgetAt(Now);

        await Assert.That(budget.MayAsk(Source())).IsTrue();
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task TryClaimRetry_WithAWaitStillAhead_ParksTheSourceAndSaysUntilWhen()
    {
        var (budget, logger) = BudgetAt(Now);
        var failure = new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30));

        await Assert.That(budget.TryClaimRetry(Source(), failure)).IsFalse();
        await Assert.That(budget.MayAsk(Source())).IsFalse();
        await Assert.That(logger.Warnings.Count(w => w.Contains("rate-limited until"))).IsEqualTo(1);
    }

    [Test]
    public async Task TryClaimRetry_RateLimitedRepositoriesOnOneHost_WarnTheSameWords()
    {
        var (budget, logger) = BudgetAt(Now);
        var failure = new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30));

        _ = budget.TryClaimRetry(Source("https://github.com/a/one"), failure);
        _ = budget.TryClaimRetry(Source("https://github.com/b/two"), failure);

        await Assert.That(logger.Warnings.Distinct().Count()).IsEqualTo(1)
            .Because("a rate limit is the host's, and the run log shows a warning it has seen once");
    }

    [Test]
    public async Task TryClaimRetry_WithNoHint_AnnouncesTheRetry()
    {
        var (budget, logger) = BudgetAt(Now);

        await Assert.That(budget.TryClaimRetry(Source(), new TransientHttpRequestException("bad gateway")))
            .IsTrue();
        await Assert.That(logger.Infos.Count(w => w.Contains("retrying once"))).IsEqualTo(1);
    }

    [Test]
    public async Task RecordFailure_OnTheFirstVersion_KeepsAskingTheSource()
    {
        var (budget, logger) = BudgetAt(Now);

        budget.RecordFailure(Source(), new InvalidOperationException("malformed payload"));

        await Assert.That(budget.MayAsk(Source())).IsTrue()
            .Because("one version's bad response must not cost the next version its notes");
        await Assert.That(logger.Infos.Count(w => w.Contains("failed; this version"))).IsEqualTo(1);
        await Assert.That(logger.Warnings.Any(w => w.Contains("failed on 2 versions"))).IsFalse();
    }

    [Test]
    public async Task RecordFailure_OnASecondVersion_ParksTheSource()
    {
        var (budget, logger) = BudgetAt(Now);

        budget.RecordFailure(Source(), new InvalidOperationException("malformed payload"));
        budget.RecordFailure(Source(), new InvalidOperationException("malformed payload"));

        await Assert.That(budget.MayAsk(Source())).IsFalse();
        await Assert.That(logger.Warnings.Count(w => w.Contains("failed on 2 versions"))).IsEqualTo(1);
    }

    [Test]
    public async Task RecordFailure_CarriesTheFailureItIsReporting()
    {
        var (budget, logger) = BudgetAt(Now);
        var failure = new InvalidOperationException("malformed payload");

        budget.RecordFailure(Source(), failure);

        await Assert.That(logger.Entries.Any(e => ReferenceEquals(e.Exception, failure))).IsTrue()
            .Because("a source must not go quiet mid-scan while the only log line promises a retry");
    }

    [Test]
    public async Task TryClaimRetry_ParkingTheSameSourceTwice_SaysUntilWhenOnce()
    {
        var (budget, logger) = BudgetAt(Now);
        var failure = new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30));

        _ = budget.TryClaimRetry(Source(), failure);
        _ = budget.TryClaimRetry(Source(), failure);

        await Assert.That(logger.Warnings.Count(w => w.Contains("rate-limited until"))).IsEqualTo(1);
    }

    [Test]
    public async Task Parking_TheSameHostAsAnotherSourceType_LeavesThatOneAskable()
    {
        var (budget, _) = BudgetAt(Now);
        var releases = new ConfiguredSource(ScanSourceType.GitHubReleases, DefaultUrl) { Credential = AuthCredential.None };
        var failure = new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30));

        _ = budget.TryClaimRetry(Source(), failure);

        await Assert.That(budget.MayAsk(Source())).IsFalse();
        await Assert.That(budget.MayAsk(releases)).IsTrue()
            .Because("the type half of the key is all that tells a repo's changelog from its releases page");
    }

    [Test]
    public async Task Parking_OneSource_LeavesTheOthersAskable()
    {
        var (budget, _) = BudgetAt(Now);
        var other = Source("https://github.com/other/repo");
        var failure = new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30));

        _ = budget.TryClaimRetry(Source(), failure);

        await Assert.That(budget.MayAsk(Source())).IsFalse();
        await Assert.That(budget.MayAsk(other)).IsTrue();
    }
}
