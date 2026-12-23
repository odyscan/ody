using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class PackageNotesTests
{
    private static readonly VersionEnrichment SharedRelease = Notes(EnrichmentKind.PublishedRelease, NotesScope.WholeRepository);
    private static readonly VersionEnrichment RegistryNotes = Notes(EnrichmentKind.RegistryMetadata, NotesScope.Unspecified);

    [Test]
    [Arguments("8.1.0")]
    [Arguments("8.0.1")]
    [Arguments("0.0.0")]
    public async Task Of_SomeAreAboutThePackageAlone_LeavesOutTheWholeRepositorys(string version)
    {
        var own = Notes(EnrichmentKind.ChangelogSection, NotesScope.PackageOnly);

        await Assert.That(Of(version, SharedRelease, own, RegistryNotes)).IsEquivalentTo([own, RegistryNotes])
            .Because("the report reads breaking changes from every note it gets, so ranking the package's first is not enough");
    }

    [Test]
    [Arguments("8.0.0")]
    [Arguments("v8.0")]
    [Arguments("8.0.0-beta.1")]
    public async Task Of_FirstReleaseOfAMajor_KeepsBoth(string version)
    {
        var own = Notes(EnrichmentKind.ChangelogSection, NotesScope.PackageOnly);

        await Assert.That(Of(version, SharedRelease, own)).IsEquivalentTo([SharedRelease, own])
            .Because("@typescript-eslint/parser's own 8.0.0 section lists as a feature what the release lists as breaking");
    }

    [Test]
    public async Task Of_NoneAreAboutThePackageAlone_KeepsThemAll() =>
        await Assert.That(Of("8.1.0", SharedRelease, RegistryNotes)).IsEquivalentTo([SharedRelease, RegistryNotes]);

    private static List<VersionEnrichment> Of(string version, params VersionEnrichment[] notes) =>
        PackageNotes.Of([.. notes], version);

    private static VersionEnrichment Notes(EnrichmentKind kind, NotesScope scope) =>
        new(ScanSourceType.Changelog, $"{kind} {scope}", Kind: kind) { Scope = scope };
}
