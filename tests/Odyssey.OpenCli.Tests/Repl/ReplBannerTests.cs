using Odyssey.OpenCli.Repl;

namespace Odyssey.OpenCli.Tests.Repl;

public sealed class ReplBannerTests
{
    [Test]
    public async Task VersionLabel_IsNonEmpty_AndCarriesNoBuildMetadata()
    {
        var version = ReplBanner.VersionLabel;

        await Assert.That(string.IsNullOrWhiteSpace(version)).IsFalse();
        await Assert.That(version).DoesNotContain("+");
    }

    [Test]
    public async Task Render_IncludesAssemblyVersionAndWelcomeHint()
    {
        var (console, writer) = ReplTestHarness.CreateConsole();

        ReplBanner.Render(console);

        var output = writer.ToString();
        await Assert.That(output).Contains(ReplBanner.VersionLabel);
        await Assert.That(output).Contains("help");
        await Assert.That(output).Contains("exit");
        await Assert.That(output).Contains($"{ReplBanner.ProductName} {ReplBanner.VersionLabel}");
        await Assert.That(ReplBanner.ProductName).IsEqualTo("Odyssey Open CLI");
    }
}
