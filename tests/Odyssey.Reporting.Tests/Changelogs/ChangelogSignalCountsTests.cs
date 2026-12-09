using Odyssey.Reporting.Changelogs;

namespace Odyssey.Reporting.Tests.Changelogs;

public sealed class ChangelogSignalCountsTests
{
    /// <summary>Every field differs, so a counter the sum leaves out shows as a zero.</summary>
    [Test]
    public async Task Add_SumsEveryCounter()
    {
        var left = new ChangelogSignalCounts(1, 2, 3, 4, 5, 6, 7, 8, 9);
        var right = new ChangelogSignalCounts(10, 20, 30, 40, 50, 60, 70, 80, 90);

        await Assert.That(left + right).IsEqualTo(new ChangelogSignalCounts(11, 22, 33, 44, 55, 66, 77, 88, 99));
    }
}
