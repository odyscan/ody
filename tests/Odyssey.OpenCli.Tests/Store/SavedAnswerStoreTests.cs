using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.OpenCli.Tests.Reporting;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SavedAnswerStoreTests : IDisposable
{
    private const string Sources = "sources";

    private static readonly DateTime SavedAt = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime LongBefore = SavedAt.AddYears(-1);

    private static readonly SavedAnswer WithNotes = new(
        "2.0.0",
        "listing",
        [
            new VersionEnrichment(ScanSourceType.GitHubReleases, "Fixed it", "https://github.com/a/b/releases/2.0.0", EnrichmentKind.PublishedRelease)
            {
                Scope = NotesScope.PackageOnly,
            },
        ],
        string.Empty);

    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task GetAsync_SavedAnswers_ComeBackWhole()
    {
        var (store, package) = await SeedAsync();
        var withoutNotes = new SavedAnswer("1.1.0", "listing", [], "changelog: returned nothing");

        await store.SaveAsync(package, Sources, SavedAt, LongBefore, [WithNotes, withoutNotes], CancellationToken.None);

        var found = await store.GetAsync(package, Sources, SavedAt.AddDays(-7), CancellationToken.None);
        await Assert.That(found.Keys).IsEquivalentTo(["2.0.0", "1.1.0"]);
        await Assert.That(found["2.0.0"].Notes.Single()).IsEqualTo(WithNotes.Notes.Single());
        await Assert.That(found["1.1.0"].NoNotesReason).IsEqualTo(withoutNotes.NoNotesReason);
    }

    [Test]
    [Arguments("other sources", -7)]
    [Arguments(Sources, 0)]
    public async Task GetAsync_OtherSourcesOrTooOld_FindsNone(string askedOf, int sinceDays)
    {
        var (store, package) = await SeedAsync();
        await store.SaveAsync(package, Sources, SavedAt, LongBefore, [WithNotes], CancellationToken.None);

        await Assert.That(await store.GetAsync(package, askedOf, SavedAt.AddDays(sinceDays), CancellationToken.None)).IsEmpty();
    }

    [Test]
    public async Task SaveAsync_SameVersionAgain_ReplacesTheAnswer()
    {
        var (store, package) = await SeedAsync();
        await store.SaveAsync(package, "earlier sources", SavedAt, LongBefore, [WithNotes with { Notes = [] }], CancellationToken.None);

        await store.SaveAsync(package, Sources, SavedAt.AddDays(1), LongBefore, [WithNotes], CancellationToken.None);

        var found = await store.GetAsync(package, Sources, SavedAt, CancellationToken.None);
        await Assert.That(found["2.0.0"].Notes).Count().IsEqualTo(1);
    }

    [Test]
    public async Task SaveAsync_AnswersNoScanWillUse_DeletesThemForThatPackageOnly()
    {
        var (store, package) = await SeedAsync();
        var other = (await _fixture.SeedAsync("nuget", "Other.Package", "1.0.0", "app.csproj")).Id;
        await store.SaveAsync(other, Sources, SavedAt, LongBefore, [WithNotes], CancellationToken.None);
        await store.SaveAsync(package, "earlier sources", SavedAt.AddDays(5), LongBefore, [WithNotes with { Version = "1.0.1" }], CancellationToken.None);
        await store.SaveAsync(package, Sources, SavedAt, LongBefore, [WithNotes with { Version = "1.0.2" }], CancellationToken.None);
        await store.SaveAsync(package, Sources, SavedAt.AddDays(2), LongBefore, [WithNotes with { Version = "1.0.3" }], CancellationToken.None);

        await store.SaveAsync(package, Sources, SavedAt.AddDays(7), SavedAt, [WithNotes], CancellationToken.None);

        await Assert.That((await store.GetAsync(package, Sources, LongBefore, CancellationToken.None)).Keys)
            .IsEquivalentTo(["1.0.3", "2.0.0"]);
        await Assert.That(await store.GetAsync(package, "earlier sources", LongBefore, CancellationToken.None)).IsEmpty();
        await Assert.That((await store.GetAsync(other, Sources, LongBefore, CancellationToken.None)).Keys).IsEquivalentTo(["2.0.0"]);
    }

    private async Task<(SavedAnswerStore Store, Guid Package)> SeedAsync()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var package = await _fixture.SeedAsync("nuget", "Test.Package", "1.0.0", "app.csproj");
        return (new SavedAnswerStore(_fixture.Connection), package.Id);
    }
}
