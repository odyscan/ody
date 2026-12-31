using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class MsBuildPropertiesTests
{
    [Test]
    public async Task Evaluate_LongValueIsReferencedManyTimes_IsUnknownWithoutBuildingTheText()
    {
        DeclaredProperty[] file =
        [
            new("A", new string('a', 100_000)),
            new("B", string.Concat(Enumerable.Repeat("$(A)", 60))),
        ];

        var before = GC.GetAllocatedBytesForCurrentThread();
        var values = MsBuildProperties.Evaluate([file]);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(values["B"]).IsNull();
        await Assert.That(allocated).IsLessThan(1_000_000)
            .Because("the full text is 12 MB, and a scanned repository chooses its size");
    }
}
