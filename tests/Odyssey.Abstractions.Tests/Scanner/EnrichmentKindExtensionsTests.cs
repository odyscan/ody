using Odyssey.Abstractions.Scanner;

namespace Odyssey.Abstractions.Tests.Scanner;

public sealed class EnrichmentKindExtensionsTests
{
    [Test]
    [Arguments(EnrichmentKind.Unspecified, true)]
    [Arguments(EnrichmentKind.RegistryMetadata, true)]
    [Arguments(EnrichmentKind.ChangelogSection, false)]
    [Arguments(EnrichmentKind.PublishedRelease, false)]
    public async Task IsWeak_OnlyBelowAChangelogSection(EnrichmentKind kind, bool expected)
    {
        await Assert.That(kind.IsWeak).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task Outranks_EmptyStoredNotes_IsTrueWhateverTheirKind(string? storedNotes)
    {
        await Assert.That(EnrichmentKind.RegistryMetadata.Outranks(storedNotes, EnrichmentKind.PublishedRelease))
            .IsTrue();
    }

    [Test]
    [Arguments(EnrichmentKind.RegistryMetadata, true)]
    [Arguments(EnrichmentKind.ChangelogSection, false)]
    [Arguments(EnrichmentKind.PublishedRelease, false)]
    public async Task Outranks_StoredNotes_OnlyWhenTheirKindIsLower(EnrichmentKind storedKind, bool expected)
    {
        await Assert.That(EnrichmentKind.ChangelogSection.Outranks("stored notes", storedKind)).IsEqualTo(expected);
        await Assert.That(EnrichmentKind.ChangelogSection.Outranks(storedKind)).IsEqualTo(expected);
    }

    [Test]
    public async Task Outranks_NoStoredKind_IsTrue()
    {
        await Assert.That(EnrichmentKind.Unspecified.Outranks(null)).IsTrue()
            .Because("any notes beat none");
    }
}
