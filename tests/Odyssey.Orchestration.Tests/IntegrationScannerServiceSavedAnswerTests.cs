using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;
using CompiledAssembly = System.Reflection.Assembly;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A repeat scan asks only about the versions whose saved answers no longer count.</summary>
public sealed class IntegrationScannerServiceSavedAnswerTests
{
    private const string WithoutNotes = "1.2.1";

    private static readonly DateTime FirstScan = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime LongAgo = FirstScan.AddYears(-1);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly InMemorySavedAnswerStore _saved = new();
    private readonly Guid _integrationId = Guid.NewGuid();
    private FakeVersionEnricher _enricher = new(Task.FromResult);

    [Test]
    public async Task ScanAsync_RepeatWithNothingNew_AsksAboutNoVersionAndFindsTheSame()
    {
        var request = Listing(NotesOf, Old("1.2.0"), Old(WithoutNotes), Old("1.2.2"));
        var (first, _) = await ScanAsync(request, FirstScan);

        var (repeat, asked) = await ScanAsync(request, FirstScan.AddDays(1));

        await Assert.That(asked).IsEmpty();
        await Assert.That(repeat.Versions.Select(Summary)).IsEquivalentTo(first.Versions.Select(Summary));
        await Assert.That(repeat.Versions.Single(v => v.VersionString == WithoutNotes).NoNotesReason)
            .IsEqualTo("changelog: returned nothing");
    }

    [Test]
    public async Task ScanAsync_NewVersionSinceTheLastScan_AsksAboutThatOneOnly()
    {
        await ScanAsync(Listing(NotesOf, Old("1.2.0")), FirstScan);

        var (repeat, asked) = await ScanAsync(Listing(NotesOf, Old("1.2.0"), Old("1.3.0")), FirstScan.AddDays(1));

        await Assert.That(asked).IsEquivalentTo(["1.3.0"]);
        await Assert.That(repeat.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.2.0", "1.3.0"]);
    }

    [Test]
    [Arguments(6, true)]
    [Arguments(7, false)]
    public async Task ScanAsync_VersionReleasedDaysBeforeTheFirstScan_AsksAgainWithinAWeekOfItsRelease(
        int daysOld, bool asksAgain)
    {
        var request = Listing(NotesOf, new VersionInfo("1.2.0", FirstScan.AddDays(-daysOld)));
        await ScanAsync(request, FirstScan);

        var (_, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(asked.Count > 0).IsEqualTo(asksAgain)
            .Because("maintainers often add notes some days after a release");
    }

    [Test]
    [Arguments(6, false)]
    [Arguments(7, true)]
    public async Task ScanAsync_RepeatDaysLater_AsksAgainOnceTheAnswerIsAWeekOld(int daysLater, bool asksAgain)
    {
        var request = Listing(NotesOf, Old("1.2.0"));
        await ScanAsync(request, FirstScan);

        var (_, asked) = await ScanAsync(request, FirstScan.AddDays(daysLater));

        await Assert.That(asked.Count > 0).IsEqualTo(asksAgain);
    }

    [Test]
    public async Task ScanAsync_SourceFailedLastTime_AsksAgainAboutThatVersion()
    {
        var isDown = true;
        var request = Listing(
            version => version == "1.2.1" && isDown ? throw new InvalidDataException("no changelog") : version,
            Old("1.2.0"), Old("1.2.1"));
        await ScanAsync(request, FirstScan);
        isDown = false;

        var (repeat, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(asked).IsEquivalentTo(["1.2.1"]);
        await Assert.That(repeat.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
    }

    [Test]
    public async Task ScanAsync_SourceAnsweredWithAGap_UsesTheAnswerButAsksAgain()
    {
        var request = Listing(
            version =>
            {
                ReadGaps.Report();
                return NotesOf(version);
            },
            Old("1.2.0"));
        var (first, _) = await ScanAsync(request, FirstScan);

        var (_, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(first.Versions.Single().HasUnansweredSource).IsFalse();
        await Assert.That(first.Versions.Single().HasReadGap).IsTrue();
        await Assert.That(asked).IsEquivalentTo(["1.2.0"]);
    }

    [Test]
    public async Task ScanAsync_NotesPageCouldNotBeRead_IsNamedByTheScanAndItsRepeat()
    {
        const string page = "https://example.test/changelog";
        var request = Listing(
            version =>
            {
                ReadGaps.ReportUnreadNotesPage(page);
                ReadGaps.ReportUnreadNotesPage("https://other.test/changelog");
                return NotesOf(version);
            },
            Old(WithoutNotes) with { Homepage = "https://example.test" });

        var (first, _) = await ScanAsync(request, FirstScan);
        var (repeat, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(asked).IsEmpty();
        foreach (var version in new[] { first.Versions.Single(), repeat.Versions.Single() })
        {
            await Assert.That(version.UnreadNotesPage).IsEqualTo(page);
            await Assert.That(version.Homepage).IsEqualTo("https://example.test");
        }
    }

    [Test]
    [Arguments("1.2.0", false)]
    [Arguments(WithoutNotes, true)]
    public async Task ScanAsync_VersionWithoutAReleaseDate_AsksAgainOnlyWhenItHasNoNotes(string version, bool asksAgain)
    {
        var request = Listing(NotesOf, new VersionInfo(version, null));
        await ScanAsync(request, FirstScan);

        var (_, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(asked.Count > 0).IsEqualTo(asksAgain).Because("it may be new, with its notes still to come");
    }

    [Test]
    public async Task ScanAsync_RegistryNowSaysSomethingElse_AsksAgain()
    {
        await ScanAsync(Listing(NotesOf, Old("1.2.0"), Old("1.2.2")), FirstScan);

        var (_, asked) = await ScanAsync(
            Listing(
                NotesOf,
                new VersionInfo("1.2.0", LongAgo, """{"isDeprecated":true}"""),
                new VersionInfo("1.2.2", LongAgo.AddDays(1))),
            FirstScan.AddHours(1));

        await Assert.That(asked).IsEquivalentTo(["1.2.0", "1.2.2"])
            .Because("a NuGet deprecation can stand in for notes, and releases are matched by date");
    }

    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task ScanAsync_StoreFails_ScansAsIfNothingWereSaved(bool failsToRead, bool failsToSave)
    {
        _saved.FailsToRead = failsToRead;
        _saved.FailsToSave = failsToSave;
        var request = Listing(NotesOf, Old("1.2.0"));
        await ScanAsync(request, FirstScan);

        var (repeat, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(asked).IsEquivalentTo(["1.2.0"]);
        await Assert.That(repeat.Versions.Single().Enrichments.Single().Text).IsEqualTo("Notes of 1.2.0");
    }

    [Test]
    public async Task ScanAsync_HostWithoutAStore_AsksAboutEachVersionEveryTime()
    {
        var request = Listing(NotesOf, Old("1.2.0"));

        for (var scan = 0; scan < 2; scan++)
            await _registrations.CreateScanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(_enricher.Asked).IsEquivalentTo(["1.2.0", "1.2.0"]);
    }

    [Test]
    public async Task ScanAsync_StoredVersionStillWithoutNotes_IsNotAskedAboutAgain()
    {
        var request = Listing(NotesOf, Old(WithoutNotes)) with
        {
            VersionsAwaitingNotes = new Dictionary<string, DateTime?> { [WithoutNotes] = LongAgo },
        };
        await ScanAsync(request, FirstScan);

        var (_, asked) = await ScanAsync(request, FirstScan.AddHours(1));

        await Assert.That(asked).IsEmpty();
    }

    [Test]
    [MethodDataSource(nameof(ChangedSources))]
    public async Task ScanAsync_SourceChanged_AsksAgain(Func<ConfiguredSource, ConfiguredSource> change)
    {
        var request = Listing(NotesOf, Old("1.2.0"));
        await ScanAsync(request, FirstScan);

        var (_, asked) = await ScanAsync(
            request with { Sources = [.. request.Sources.Select(s => s.Type == ScanSourceType.Changelog ? change(s) : s)] },
            FirstScan.AddHours(1));

        await Assert.That(asked).IsEquivalentTo(["1.2.0"]);
    }

    public static IEnumerable<Func<Func<ConfiguredSource, ConfiguredSource>>> ChangedSources() =>
    [
        () => source => source with { Url = "https://github.com/test/moved" },
        () => source => source with { FirstVersion = "1.0.0" },
        () => source => source with { EndVersion = "2.0.0" },
        () => source => source with { PackageId = "Other.Package" },
        () => source => source with { Credential = new AuthCredential("token", CredentialScheme.BearerToken) },
    ];

    [Test]
    public async Task ScanAsync_SavesUnderTheRunningOdyBuild()
    {
        var request = Listing(NotesOf, Old("1.2.0"));

        await ScanAsync(request, FirstScan);

        await Assert.That(_saved.LastAskedOf).IsEqualTo(SavedAnswers.AskedOf(SavedAnswers.OdyBuild, request.Sources));
    }

    [Test]
    [MethodDataSource(nameof(ScanningProjects))]
    public async Task OdyBuild_NamesTheCompiledCodeOfEveryScanningProject(string project)
    {
        var compiled = CompiledAssembly.Load(project).ManifestModule.ModuleVersionId.ToString("N");

        await Assert.That(SavedAnswers.OdyBuild).Contains(compiled)
            .Because("an answer found by other code may be wrong, and a Debug build has no commit id to tell them apart");
    }

    [Test]
    public async Task AskedOf_AnotherOdyBuild_Differs()
    {
        var sources = Listing(NotesOf).Sources;

        await Assert.That(SavedAnswers.AskedOf("0.3.0", sources)).IsNotEqualTo(SavedAnswers.AskedOf("0.2.0", sources))
            .Because("a newer ody may read more from the same source");
    }

    /// <summary>Orchestration and the projects its compiled code uses.</summary>
    public static IEnumerable<string> ScanningProjects()
    {
        var orchestration = typeof(SavedAnswers).Assembly;
        return orchestration.GetReferencedAssemblies().Append(orchestration.GetName())
            .Select(assembly => assembly.Name!)
            .Where(name => name.StartsWith("Odyssey.", StringComparison.Ordinal));
    }

    private static string NotesOf(string version) => version == WithoutNotes ? string.Empty : $"Notes of {version}";

    private static VersionInfo Old(string version) => new(version, LongAgo);

    private static (string, string, string, bool) Summary(VersionDelta delta) =>
        (delta.VersionString, string.Join('|', delta.Enrichments), delta.NoNotesReason, delta.HasUnansweredSource);

    private ScanRequest Listing(Func<string, string> notesOf, params VersionInfo[] versions)
    {
        _enricher = new FakeVersionEnricher(version => Task.FromResult(notesOf(version)));
        return IntegrationScannerServiceSetup.ScanWith(_registrations, _enricher, versions) with { IntegrationId = _integrationId };
    }

    /// <summary>Scans at <paramref name="now"/>, and returns the versions the source was asked about.</summary>
    private async Task<(ScanResult Result, IReadOnlyList<string> Asked)> ScanAsync(ScanRequest request, DateTime now)
    {
        var askedBefore = _enricher.Asked.Count;
        var result = await _registrations
            .CreateScanner(timeProvider: new FakeTimeProvider(new DateTimeOffset(now)), savedAnswers: _saved)
            .ScanAsync(request, CancellationToken.None);
        return (result, [.. _enricher.Asked.Skip(askedBefore)]);
    }
}
