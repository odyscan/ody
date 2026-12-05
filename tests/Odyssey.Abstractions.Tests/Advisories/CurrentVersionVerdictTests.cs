using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Advisories;

/// <summary>
/// Rows are written out, not generated: a found advisory means the lookup ran, so
/// <c>hasAdvisory &amp;&amp; unavailable</c> cannot happen.
/// </summary>
public sealed class CurrentVersionVerdictTests
{
    private const string None = "";
    private const string CheckNotRun = "a check that could not run carries what the row stated";
    public const RegistryStanding Offered = RegistryStanding.Offered;
    public const RegistryStanding Delisted = RegistryStanding.Delisted;
    public const RegistryStanding Removed = RegistryStanding.Removed;

    private static CurrentVersionFacts Facts(
        FrozenState frozenState,
        bool hasAdvisory = false,
        bool advisoryUnavailable = false,
        RegistryStanding? concluded = null,
        RegistryStanding? stated = null) =>
        new()
        {
            FrozenState = frozenState,
            HasAdvisory = hasAdvisory,
            AdvisoryUnavailable = advisoryUnavailable,
            ConcludedStanding = concluded,
            StatedStanding = stated,
        };

    private static string Describe(CurrentVersionFacts facts) =>
        string.Join(' ', new[]
        {
            facts.FrozenState.ToString(),
            facts.HasAdvisory ? "advisory" : null,
            facts.AdvisoryUnavailable ? "unavailable" : null,
            facts.ConcludedStanding is { } concluded ? $"concluded={concluded.Word}" : null,
            facts.StatedStanding is { } stated ? $"stated={stated.Word}" : null,
        }.OfType<string>());

    public sealed record VerdictRow(
        CurrentVersionFacts Facts,
        ReportDisposition Disposition,
        bool SurfaceAdvisories,
        bool WritesRow,
        bool IsSuppressed,
        RegistryStanding? Standing,
        string Because = "")
    {
        public override string ToString() => Describe(Facts);
    }

    public static IEnumerable<Func<VerdictRow>> VerdictRows() =>
    [
        () => new(Facts(FrozenState.None),
            ReportDisposition.Surface, SurfaceAdvisories: false, WritesRow: false, IsSuppressed: false, Standing: null),
        () => new(Facts(FrozenState.None, concluded: Offered),
            ReportDisposition.Surface, SurfaceAdvisories: false, WritesRow: false, IsSuppressed: false, Standing: Offered),
        () => new(Facts(FrozenState.None, hasAdvisory: true),
            ReportDisposition.Surface, SurfaceAdvisories: true, WritesRow: true, IsSuppressed: false, Standing: null),
        () => new(Facts(FrozenState.Partial, hasAdvisory: true),
            ReportDisposition.Surface, SurfaceAdvisories: true, WritesRow: true, IsSuppressed: false, Standing: null,
            "a partial freeze is not suppressible"),
        () => new(Facts(FrozenState.Partial),
            ReportDisposition.Surface, SurfaceAdvisories: false, WritesRow: false, IsSuppressed: false, Standing: null),
        () => new(Facts(FrozenState.Partial, concluded: Delisted),
            ReportDisposition.Surface, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: false, Standing: Delisted),
        () => new(Facts(FrozenState.Frozen),
            ReportDisposition.Suppress, SurfaceAdvisories: false, WritesRow: false, IsSuppressed: true, Standing: null),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true),
            ReportDisposition.Override, SurfaceAdvisories: true, WritesRow: true, IsSuppressed: false, Standing: null),
        () => new(Facts(FrozenState.Frozen, concluded: Delisted),
            ReportDisposition.Suppress, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: true, Standing: Delisted,
            "a delisted version still installs, so a freeze holds it back"),
        () => new(Facts(FrozenState.Frozen, concluded: Removed),
            ReportDisposition.Override, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: false, Standing: Removed),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true, concluded: Removed),
            ReportDisposition.Override, SurfaceAdvisories: true, WritesRow: true, IsSuppressed: false, Standing: Removed),
        () => new(Facts(FrozenState.None, concluded: Delisted),
            ReportDisposition.Surface, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: false, Standing: Delisted),
        () => new(Facts(FrozenState.Frozen, stated: Removed),
            ReportDisposition.Override, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: false, Standing: Removed,
            "a scan that concluded nothing grades by what the open report states, so it neither retires a removal "
            + "nor lets the freeze hide it again"),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true, stated: Removed),
            ReportDisposition.Override, SurfaceAdvisories: true, WritesRow: true, IsSuppressed: false, Standing: Removed),
        () => new(Facts(FrozenState.None, stated: Delisted),
            ReportDisposition.Surface, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: false, Standing: Delisted),
        () => new(Facts(FrozenState.Frozen, stated: Delisted),
            ReportDisposition.Suppress, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: true, Standing: Delisted),
        () => new(Facts(FrozenState.Frozen, concluded: Offered, stated: Removed),
            ReportDisposition.Suppress, SurfaceAdvisories: false, WritesRow: false, IsSuppressed: true, Standing: Offered,
            "a conclusion wins over what was stated, even on the way back down"),
        () => new(Facts(FrozenState.Frozen, concluded: Removed, stated: Delisted),
            ReportDisposition.Override, SurfaceAdvisories: false, WritesRow: true, IsSuppressed: false, Standing: Removed),
    ];

    [Test]
    [MethodDataSource(nameof(VerdictRows))]
    public async Task GradeCurrentVersion_ForEachFreezeAdvisoryAndStanding_DecidesTheRow(VerdictRow row)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(row.Facts);

        await Assert.That((verdict.Disposition, verdict.SurfaceAdvisories, verdict.WritesRow, verdict.IsSuppressed, verdict.Standing))
            .IsEqualTo((row.Disposition, row.SurfaceAdvisories, row.WritesRow, row.IsSuppressed, row.Standing))
            .Because(row.Because);
    }

    [Test]
    [Arguments(FrozenState.None, ReportDisposition.Surface, 0)]
    [Arguments(FrozenState.Partial, ReportDisposition.Surface, 0)]
    [Arguments(FrozenState.Frozen, ReportDisposition.Override, 1)]
    public async Task GradeCurrentVersion_WithASunset_WritesAVisibleRow(
        FrozenState frozenState, ReportDisposition disposition, int overrides)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = frozenState,
            HasAdvisory = false,
            AdvisoryUnavailable = false,
            HasSunset = true,
        });

        await Assert.That(verdict.HasSunset).IsTrue();
        await Assert.That(verdict.WritesRow).IsTrue();
        await Assert.That(verdict.Disposition).IsEqualTo(disposition)
            .Because("pinning a version does not stop the API being shut down, so a freeze does not hold a sunset back");
        await Assert.That(verdict.SurfaceAdvisories).IsFalse();
        await Assert.That(verdict.Result(reportCreated: true, suppressionStands: false))
            .IsEqualTo(new ReportWriteResult(1, 0, overrides, 0, 0));
    }

    [Test]
    [Arguments(FrozenState.None, ReportDisposition.Surface, 1, 0)]
    [Arguments(FrozenState.Partial, ReportDisposition.Surface, 1, 0)]
    [Arguments(FrozenState.Frozen, ReportDisposition.Suppress, 0, 1)]
    public async Task GradeCurrentVersion_WithADeprecation_WritesARowAFreezeHoldsBack(
        FrozenState frozenState, ReportDisposition disposition, int written, int suppressed)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = frozenState,
            HasAdvisory = false,
            AdvisoryUnavailable = false,
            Deprecation = "8.4.0 is deprecated by its registry.",
        });

        await Assert.That(verdict.Deprecation).IsEqualTo("8.4.0 is deprecated by its registry.");
        await Assert.That(verdict.WritesRow).IsTrue();
        await Assert.That(verdict.Disposition).IsEqualTo(disposition)
            .Because("a deprecated version still installs, so like a delisting a freeze holds it back");
        await Assert.That(verdict.SurfaceAdvisories).IsFalse();
        await Assert.That(verdict.Result(reportCreated: true, suppressionStands: true))
            .IsEqualTo(new ReportWriteResult(written, suppressed, 0, 0, 0));
    }

    public sealed record SummaryRow(
        CurrentVersionFacts Facts, bool ReportCreated, bool SuppressionStands, ReportWriteResult Expected, string Because = "")
    {
        public override string ToString() => $"{Describe(Facts)} created={ReportCreated} stands={SuppressionStands}";
    }

    public static IEnumerable<Func<SummaryRow>> SummaryRows() =>
    [
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true),
            ReportCreated: true, SuppressionStands: false, new(1, 0, 1, 0, 1)),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true),
            ReportCreated: false, SuppressionStands: false, new(0, 0, 1, 0, 1),
            "a re-scan reaffirms a standing override without recounting the report as written"),
        () => new(Facts(FrozenState.None, hasAdvisory: true),
            ReportCreated: true, SuppressionStands: false, new(1, 0, 0, 0, 1)),
        () => new(Facts(FrozenState.None, hasAdvisory: true),
            ReportCreated: false, SuppressionStands: false, new(0, 0, 0, 0, 1)),
        () => new(Facts(FrozenState.Partial, hasAdvisory: true),
            ReportCreated: true, SuppressionStands: false, new(1, 0, 0, 0, 1)),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true),
            ReportCreated: true, SuppressionStands: true, new(1, 0, 1, 0, 1),
            "a standing suppression does not matter once an advisory pierces"),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true),
            ReportCreated: false, SuppressionStands: true, new(0, 0, 1, 0, 1)),
        () => new(Facts(FrozenState.Frozen),
            ReportCreated: false, SuppressionStands: true, new(0, 1, 0, 0, 0)),
        () => new(Facts(FrozenState.Frozen),
            ReportCreated: false, SuppressionStands: false, new(0, 0, 0, 0, 0),
            "a frozen clean integration counts as suppressed only when a suppressed report stands for it"),
        () => new(Facts(FrozenState.Frozen, advisoryUnavailable: true),
            ReportCreated: false, SuppressionStands: true, new(0, 1, 0, 1, 0)),
        () => new(Facts(FrozenState.None, advisoryUnavailable: true),
            ReportCreated: false, SuppressionStands: false, new(0, 0, 0, 1, 0)),
        () => new(Facts(FrozenState.Frozen, advisoryUnavailable: true),
            ReportCreated: false, SuppressionStands: false, new(0, 0, 0, 1, 0),
            "with nothing held back, the not-checked flag is left, never a silent clean"),
        () => new(Facts(FrozenState.None),
            ReportCreated: false, SuppressionStands: false, new(0, 0, 0, 0, 0)),
        () => new(Facts(FrozenState.Frozen, advisoryUnavailable: true, concluded: Removed),
            ReportCreated: true, SuppressionStands: true, new(1, 0, 1, 1, 0),
            "a removal is the one override that can still be unchecked"),
        () => new(Facts(FrozenState.Frozen, concluded: Delisted),
            ReportCreated: true, SuppressionStands: true, new(0, 1, 0, 0, 0)),
        () => new(Facts(FrozenState.None, concluded: Delisted),
            ReportCreated: true, SuppressionStands: false, new(1, 0, 0, 0, 0)),
        () => new(Facts(FrozenState.Frozen, stated: Removed),
            ReportCreated: false, SuppressionStands: true, new(0, 0, 1, 0, 0),
            "a standing carried from the open report counts as a concluded one"),
        () => new(Facts(FrozenState.Frozen, advisoryUnavailable: true, stated: Removed),
            ReportCreated: false, SuppressionStands: true, new(0, 0, 1, 1, 0)),
    ];

    [Test]
    [MethodDataSource(nameof(SummaryRows))]
    public async Task Result_ForEachOutcome_AccountsTheIntegrationInTheScanSummary(SummaryRow row)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(row.Facts);

        await Assert.That(verdict.Result(row.ReportCreated, row.SuppressionStands)).IsEqualTo(row.Expected).Because(row.Because);
    }

    [Test]
    public async Task Result_ForEveryFactCombination_NeverCountsItAsBothWrittenAndSuppressed()
    {
        foreach (var (facts, name) in EveryFactCombination(advisoryUnavailable: false).Concat(EveryFactCombination(advisoryUnavailable: true)))
        {
            foreach (var reportCreated in new[] { true, false })
            {
                foreach (var suppressionStands in new[] { true, false })
                {
                    var result = FreezeSuppressionPolicy.GradeCurrentVersion(facts).Result(reportCreated, suppressionStands);

                    await Assert.That(result.Written + result.Suppressed).IsLessThanOrEqualTo(1)
                        .Because($"an integration is written or suppressed, never both ({name}, created={reportCreated})");
                }
            }
        }
    }

    [Test]
    public async Task Result_WhenTheLookupCouldNotComplete_NeverReportsACleanIntegrationSilently()
    {
        foreach (var (facts, name) in EveryFactCombination(advisoryUnavailable: true))
        {
            foreach (var reportCreated in new[] { true, false })
            {
                foreach (var suppressionStands in new[] { true, false })
                {
                    var result = FreezeSuppressionPolicy.GradeCurrentVersion(facts).Result(reportCreated, suppressionStands);

                    await Assert.That(result.NotChecked).IsEqualTo(1)
                        .Because($"an unavailable lookup is never absorbed ({name}, created={reportCreated})");
                }
            }
        }
    }

    private static IEnumerable<(CurrentVersionFacts Facts, string Name)> EveryFactCombination(bool advisoryUnavailable) =>
        from frozenState in Enum.GetValues<FrozenState>()
        from hasAdvisory in advisoryUnavailable ? new[] { false } : new[] { true, false }
        from standing in new RegistryStanding?[] { null, Offered, Delisted, Removed }
        from hasSunset in new[] { true, false }
        from deprecation in new[] { None, "1.0.0 is deprecated by its registry." }
        select (
            new CurrentVersionFacts
            {
                FrozenState = frozenState,
                HasAdvisory = hasAdvisory,
                AdvisoryUnavailable = advisoryUnavailable,
                ConcludedStanding = standing,
                HasSunset = hasSunset,
                Deprecation = deprecation,
            },
            $"{frozenState}, advisory={hasAdvisory}, unavailable={advisoryUnavailable}, standing={standing?.Word}, sunset={hasSunset}, deprecated={deprecation.Length > 0}");

    [Test]
    [Arguments(Removed, Removed)]
    [Arguments(Delisted, Delisted)]
    [Arguments(Offered, null, "an offered version states nothing; a row carrying it would read as a standing report")]
    [Arguments(null, null)]
    public async Task GradeCurrentVersion_ForEachConcludedStanding_StatesItOnTheRowOnlyWhenItIsAFinding(
        RegistryStanding? concluded, RegistryStanding? stated, string because = "")
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = FrozenState.None,
            HasAdvisory = true,
            AdvisoryUnavailable = false,
            ConcludedStanding = concluded,
        });

        await Assert.That(verdict.StandingFinding).IsEqualTo(stated).Because(because);
    }

    public sealed record UpdateRow(
        FrozenState FrozenState,
        bool HasAdvisory,
        bool AdvisoryUnavailable,
        ReportDisposition Disposition,
        bool SurfaceAdvisories,
        bool IsSuppressed,
        ReportWriteResult Expected)
    {
        public override string ToString() => Describe(Facts(FrozenState, HasAdvisory, AdvisoryUnavailable));
    }

    public static IEnumerable<Func<UpdateRow>> UpdateRows() =>
    [
        () => new(FrozenState.Frozen, HasAdvisory: true, AdvisoryUnavailable: false,
            ReportDisposition.Override, SurfaceAdvisories: true, IsSuppressed: false, new(1, 0, 1, 0, 1)),
        () => new(FrozenState.Frozen, HasAdvisory: false, AdvisoryUnavailable: false,
            ReportDisposition.Suppress, SurfaceAdvisories: false, IsSuppressed: true, new(0, 1, 0, 0, 0)),
        () => new(FrozenState.Frozen, HasAdvisory: false, AdvisoryUnavailable: true,
            ReportDisposition.Suppress, SurfaceAdvisories: false, IsSuppressed: true, new(0, 1, 0, 1, 0)),
        () => new(FrozenState.Partial, HasAdvisory: false, AdvisoryUnavailable: false,
            ReportDisposition.Surface, SurfaceAdvisories: false, IsSuppressed: false, new(1, 0, 0, 0, 0)),
        () => new(FrozenState.None, HasAdvisory: false, AdvisoryUnavailable: true,
            ReportDisposition.Surface, SurfaceAdvisories: false, IsSuppressed: false, new(1, 0, 0, 1, 0)),
        () => new(FrozenState.None, HasAdvisory: true, AdvisoryUnavailable: false,
            ReportDisposition.Surface, SurfaceAdvisories: true, IsSuppressed: false, new(1, 0, 0, 0, 1)),
    ];

    [Test]
    [MethodDataSource(nameof(UpdateRows))]
    public async Task GradeUpdate_ForEachFreezeAndAdvisory_DecidesAndAccountsTheUpdateReport(UpdateRow row)
    {
        var verdict = FreezeSuppressionPolicy.GradeUpdate(row.FrozenState, row.HasAdvisory, row.AdvisoryUnavailable);

        await Assert.That(verdict.Disposition).IsEqualTo(row.Disposition);
        await Assert.That(verdict.SurfaceAdvisories).IsEqualTo(row.SurfaceAdvisories);
        await Assert.That(verdict.IsSuppressed).IsEqualTo(row.IsSuppressed);
        await Assert.That(verdict.Result(reportCreated: true)).IsEqualTo(row.Expected);
    }

    [Test]
    public async Task GradeUpdate_WhenTheRowAlreadyStood_DoesNotRecountItAsWritten()
    {
        var verdict = FreezeSuppressionPolicy.GradeUpdate(FrozenState.None, hasAdvisory: false, advisoryUnavailable: false);

        await Assert.That(verdict.Result(reportCreated: false)).IsEqualTo(ReportWriteResult.None);
    }

    public sealed record AccountedRow(
        CurrentVersionFacts Facts, bool WritesRow, bool IsSuppressed, ReportWriteResult Expected, string Because = "")
    {
        public override string ToString() => Describe(Facts);
    }

    public static IEnumerable<Func<AccountedRow>> AccountedRows() =>
    [
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true, concluded: Delisted),
            WritesRow: true, IsSuppressed: true, new(0, 1, 0, 0, 0),
            "the update row already states and counts the advisory, so the standing row adds neither again"),
        () => new(Facts(FrozenState.Frozen, advisoryUnavailable: true, concluded: Delisted),
            WritesRow: true, IsSuppressed: true, new(0, 1, 0, 0, 0)),
        () => new(Facts(FrozenState.Frozen, advisoryUnavailable: true, concluded: Removed),
            WritesRow: true, IsSuppressed: false, new(1, 0, 1, 0, 0),
            "a removal still pierces, but the unrun check is the update row's to report"),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true, stated: Removed),
            WritesRow: true, IsSuppressed: false, new(1, 0, 1, 0, 0)),
        () => new(Facts(FrozenState.Frozen, hasAdvisory: true),
            WritesRow: false, IsSuppressed: true, new(0, 1, 0, 0, 0)),
    ];

    [Test]
    [MethodDataSource(nameof(AccountedRows))]
    public async Task GradeCurrentVersion_WhenAnUpdateReportAlreadyAccountedForTheAdvisory_GradesOnStandingAlone(
        AccountedRow row)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(row.Facts with { AdvisoryAlreadyAccounted = true });

        await Assert.That(verdict.SurfaceAdvisories).IsFalse();
        await Assert.That(verdict.WritesRow).IsEqualTo(row.WritesRow);
        await Assert.That(verdict.IsSuppressed).IsEqualTo(row.IsSuppressed);
        await Assert.That(verdict.AdvisoryFindingMayRetire).IsFalse();
        await Assert.That(verdict.Result(reportCreated: true, suppressionStands: true)).IsEqualTo(row.Expected).Because(row.Because);
    }

    [Test]
    [Arguments(false, true)]
    [Arguments(true, false, "a lookup that did not run is no sign an advisory was withdrawn")]
    public async Task GradeCurrentVersion_WhenTheAdvisoryCheckCompleted_MayRetireAnAdvisoryFinding(
        bool advisoryUnavailable, bool mayRetire, string because = "")
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = FrozenState.None,
            HasAdvisory = false,
            AdvisoryUnavailable = advisoryUnavailable,
            ConcludedStanding = Offered,
            StatedStanding = Removed,
        });

        await Assert.That(verdict.AdvisoryFindingMayRetire).IsEqualTo(mayRetire).Because(because);
    }

    [Test]
    [Arguments(true, true, ReportDisposition.Override, true)]
    [Arguments(false, true, ReportDisposition.Suppress, false, "a completed lookup that found nothing removes the stated advisory")]
    [Arguments(true, false, ReportDisposition.Suppress, false)]
    public async Task GradeCurrentVersion_WhenTheLookupIsUnavailable_CarriesTheStatedAdvisoryForward(
        bool advisoryUnavailable, bool hasStatedAdvisory, ReportDisposition disposition, bool surfaceAdvisories, string because = "")
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = FrozenState.Frozen,
            HasAdvisory = false,
            AdvisoryUnavailable = advisoryUnavailable,
            StatedStanding = Delisted,
            HasStatedAdvisory = hasStatedAdvisory,
        });

        await Assert.That(verdict.Disposition).IsEqualTo(disposition);
        await Assert.That(verdict.SurfaceAdvisories).IsEqualTo(surfaceAdvisories).Because(because);
    }

    private const string UpdateLeftTheAdvisories =
        "an update that could not check the advisories, and did not carry every stated one, leaves them to this row";

    private const string UpdateCarriedTheAdvisories = "the update carried the stated advisories, so this row adds nothing";

    [Test]
    [Arguments(false, FrozenState.None, true, ReportDisposition.Surface, UpdateLeftTheAdvisories)]
    [Arguments(false, FrozenState.Frozen, true, ReportDisposition.Override, UpdateLeftTheAdvisories)]
    [Arguments(true, FrozenState.None, false, ReportDisposition.Surface, UpdateCarriedTheAdvisories)]
    [Arguments(true, FrozenState.Frozen, false, ReportDisposition.Suppress, UpdateCarriedTheAdvisories)]
    public async Task GradeCurrentVersion_BesideAnUpdateWhoseLookupFailed_KeepsTheStatedAdvisoryUnlessTheUpdateCarriedIt(
        bool updateCarriedStatedAdvisories, FrozenState frozenState, bool writesRow, ReportDisposition disposition,
        string because)
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = frozenState,
            HasAdvisory = false,
            AdvisoryUnavailable = true,
            HasStatedAdvisory = true,
            AdvisoryAlreadyAccounted = true,
            UpdateCarriedStatedAdvisories = updateCarriedStatedAdvisories,
        });

        await Assert.That(verdict.WritesRow).IsEqualTo(writesRow).Because(because);
        await Assert.That(verdict.Disposition).IsEqualTo(disposition);
        await Assert.That(verdict.Result(reportCreated: true, suppressionStands: true).NotChecked).IsEqualTo(0);
    }

    [Test]
    [Arguments(FrozenState.None, true, false, false, false, StatedAdvisories.ThisRun)]
    [Arguments(FrozenState.Frozen, true, false, false, false, StatedAdvisories.ThisRun)]
    [Arguments(FrozenState.None, false, false, true, false, StatedAdvisories.None)]
    [Arguments(FrozenState.None, false, true, true, false, StatedAdvisories.Carried, CheckNotRun)]
    [Arguments(FrozenState.Frozen, false, true, true, false, StatedAdvisories.Carried, CheckNotRun)]
    [Arguments(FrozenState.None, false, true, false, false, StatedAdvisories.None)]
    [Arguments(FrozenState.None, true, false, false, true, StatedAdvisories.None, "the update report beside it states what this run found")]
    [Arguments(FrozenState.None, false, true, true, true, StatedAdvisories.Carried, CheckNotRun)]
    public async Task GradeCurrentVersion_ForEachLookupOutcome_PicksTheAdvisoriesToState(
        FrozenState frozenState,
        bool hasAdvisory,
        bool advisoryUnavailable,
        bool hasStatedAdvisory,
        bool alreadyAccounted,
        StatedAdvisories expected,
        string because = "")
    {
        var verdict = FreezeSuppressionPolicy.GradeCurrentVersion(new CurrentVersionFacts
        {
            FrozenState = frozenState,
            HasAdvisory = hasAdvisory,
            AdvisoryUnavailable = advisoryUnavailable,
            HasStatedAdvisory = hasStatedAdvisory,
            AdvisoryAlreadyAccounted = alreadyAccounted,
        });

        await Assert.That(verdict.StatedAdvisories).IsEqualTo(expected).Because(because);
    }

    [Test]
    [Arguments(FrozenState.None, true, false, false, StatedAdvisories.ThisRun)]
    [Arguments(FrozenState.Frozen, true, false, false, StatedAdvisories.ThisRun)]
    [Arguments(FrozenState.Frozen, false, false, false, StatedAdvisories.None)]
    [Arguments(FrozenState.Frozen, false, true, true, StatedAdvisories.Carried)]
    [Arguments(FrozenState.None, false, true, false, StatedAdvisories.None)]
    [Arguments(FrozenState.None, false, false, true, StatedAdvisories.None)]
    public async Task GradeUpdate_ForEachLookupOutcome_PicksTheAdvisoriesToState(
        FrozenState frozenState, bool hasAdvisory, bool advisoryUnavailable, bool hasStatedAdvisory, StatedAdvisories expected)
    {
        var verdict = FreezeSuppressionPolicy.GradeUpdate(frozenState, hasAdvisory, advisoryUnavailable, hasStatedAdvisory);

        await Assert.That(verdict.StatedAdvisories).IsEqualTo(expected);
    }
}
