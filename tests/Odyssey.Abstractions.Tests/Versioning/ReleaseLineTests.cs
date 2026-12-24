using Odyssey.Abstractions.Versioning;

namespace Odyssey.Abstractions.Tests.Versioning;

public sealed class ReleaseLineTests
{
    [Test]
    [Arguments("1.9.0", "2.0.0", true)]
    [Arguments("1.0.0", "1.9.0", false)]
    [Arguments("0.4.9", "0.5.0", true)]
    [Arguments("0.4.0", "0.4.9", false)]
    [Arguments("0.0.3", "0.0.4", true)]
    [Arguments("0.9.0", "1.0.0", true)]
    [Arguments("2.0.0-beta.1", "2.0.0", false)]
    [Arguments("1.0.0", "2.0.0-beta.1", true)]
    [Arguments("v1.0.0", "v2.0.0", true)]
    [Arguments("2.0.0", "1.0.0", false)]
    [Arguments("latest", "2.0.0", false)]
    [Arguments("1.0.0", "latest", false)]
    public async Task IsCrossed_TwoVersions_SaysWhetherTheSecondIsOnALaterLine(string from, string to, bool expected)
    {
        await Assert.That(ReleaseLine.IsCrossed(from, to)).IsEqualTo(expected);
    }
}
