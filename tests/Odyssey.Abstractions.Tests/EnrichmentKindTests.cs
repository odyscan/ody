using Odyssey.Abstractions.Scanner;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests;

/// <summary>
/// <see cref="EnrichmentKind"/>'s order is its precedence, so inserting a member reorders every stored choice.
/// </summary>
public sealed class EnrichmentKindTests
{
    [Test]
    public async Task Ranks_AreLowestFirstInDeclarationOrder()
    {
        await Assert.That(Enum.GetValues<EnrichmentKind>()).IsEquivalentTo(
            [
                EnrichmentKind.Unspecified,
                EnrichmentKind.RegistryMetadata,
                EnrichmentKind.ChangelogSection,
                EnrichmentKind.PublishedRelease,
            ],
            CollectionOrdering.Matching)
            .Because("Enum.GetValues sorts by value, which is what MaxBy compares");
    }

    [Test]
    public async Task Unspecified_IsTheDefault()
    {
        await Assert.That(default(EnrichmentKind)).IsEqualTo(EnrichmentKind.Unspecified);
        await Assert.That(new VersionEnrichment(ScanSourceType.Custom, "text").Kind).IsEqualTo(EnrichmentKind.Unspecified);
        await Assert.That(Enum.GetValues<EnrichmentKind>().Min()).IsEqualTo(EnrichmentKind.Unspecified);
    }
}
