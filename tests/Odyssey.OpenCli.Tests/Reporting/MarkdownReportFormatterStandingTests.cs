using Odyssey.Abstractions;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.MarkdownReportFormatterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

public sealed class MarkdownReportFormatterStandingTests
{
    [Test]
    public async Task ToMarkdown_WithARemovedStanding_RendersASectionAheadOfTheSummary()
    {
        var markdown = StandingDocument(RegistryStanding.Removed);

        await Assert.That(markdown).Contains("## ⚠ Registry standing — version removed")
            .Because("a removal pierces a freeze like an advisory does, so it gets the same weight");
        await Assert.That(markdown).Contains("Version 1.3.0 is no longer available from its registry.");
        await Assert.That(markdown.IndexOf("Registry standing", StringComparison.Ordinal))
            .IsLessThan(markdown.IndexOf("The summary.", StringComparison.Ordinal));
    }

    [Test]
    public async Task ToMarkdown_WithADelistedStanding_RendersTheSectionWithoutTheCriticalMarker()
    {
        var markdown = StandingDocument(RegistryStanding.Delisted);

        await Assert.That(markdown).Contains("## Registry standing — version delisted");
        await Assert.That(markdown)
            .Contains("Version 1.3.0 has been delisted by its registry and will not be selected again.");
        await Assert.That(markdown).DoesNotContain("⚠ Registry standing");
    }

    [Test]
    [Arguments(null)]
    [Arguments(RegistryStanding.Offered)]
    public async Task ToMarkdown_WithNothingToSayAboutTheRegistry_RendersNoSection(RegistryStanding? standing)
    {
        await Assert.That(StandingDocument(standing)).DoesNotContain("Registry standing");
    }

    /// <summary>A current-version report on npm/left-pad 1.3.0 whose only variable is its registry standing.</summary>
    private static string StandingDocument(RegistryStanding? standing)
    {
        var content = new ChangeReportContent(DateTime.MinValue, Report("The summary.", Severity.Critical), [], [], [])
        {
            Standing = standing,
        };

        return Row("npm", "left-pad", "1.3.0", "1.3.0", content).ToMarkdown();
    }
}
