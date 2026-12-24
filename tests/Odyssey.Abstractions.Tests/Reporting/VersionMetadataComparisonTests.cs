using Odyssey.Abstractions.Reporting;

namespace Odyssey.Abstractions.Tests.Reporting;

public sealed class VersionMetadataComparisonTests
{
    [Test]
    [Arguments(20, "19")]
    [Arguments(21, "19 and 1 more")]
    public async Task Listed_ManyItems_NamesTwentyAndCountsTheRest(int count, string expectedEnd)
    {
        var listed = VersionMetadataComparison.Listed([.. Enumerable.Range(0, count).Select(i => $"{i}")]);

        await Assert.That(listed).IsEqualTo($"{string.Join(", ", Enumerable.Range(0, 19))}, {expectedEnd}");
    }

    [Test]
    public async Task Listed_OverlongItem_IsCut()
    {
        var listed = VersionMetadataComparison.Listed([new string('a', 5000), "b"]);

        await Assert.That(listed).IsEqualTo($"{new string('a', 300)}…, b");
    }
}
