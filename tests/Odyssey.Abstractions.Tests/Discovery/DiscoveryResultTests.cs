using DiscoveryResult = Odyssey.Abstractions.Discovery.DiscoveryResult;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class DiscoveryResultTests
{
    [Test]
    public async Task Presets_CarryTheFlagsTheirNamesSay()
    {
        await Assert.That(DiscoveryResult.Unsupported.IsSupported).IsFalse();
        await Assert.That(DiscoveryResult.Unsupported.ParseFailed).IsFalse();
        await Assert.That(DiscoveryResult.Empty.IsSupported).IsTrue();
        await Assert.That(DiscoveryResult.Empty.ParseFailed).IsFalse();
        await Assert.That(DiscoveryResult.Unparsed.IsSupported).IsTrue();
        await Assert.That(DiscoveryResult.Unparsed.ParseFailed).IsTrue();
    }
}
