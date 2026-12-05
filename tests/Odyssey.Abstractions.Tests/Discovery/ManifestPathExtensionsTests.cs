using Odyssey.Abstractions.Discovery;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class ManifestPathExtensionsTests
{
    [Test]
    public async Task DistinctOrdered_DropsRepeatsAndSortsOrdinally()
    {
        string[] paths = ["b", "a", "b"];

        await Assert.That(paths.DistinctOrdered()).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }
}
