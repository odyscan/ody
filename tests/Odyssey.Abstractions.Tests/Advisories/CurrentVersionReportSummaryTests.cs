using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class CurrentVersionReportSummaryTests
{
    [Test]
    public async Task Build_WithAnAdvisoryOnly_StatesTheAdvisory()
    {
        var summary = CurrentVersionReportSummary.Build("8.4.0", hasAdvisory: true, standing: RegistryStanding.Offered);

        await Assert.That(summary).IsEqualTo("Security advisory affects the current version 8.4.0.");
    }

    [Test]
    public async Task Build_WithAStandingOnly_StatesTheStanding()
    {
        var summary = CurrentVersionReportSummary.Build("8.4.0", hasAdvisory: false, standing: RegistryStanding.Removed);

        await Assert.That(summary).IsEqualTo("Version 8.4.0 is no longer available from its registry.");
    }

    [Test]
    public async Task Build_WithBoth_StatesTheAdvisoryFirst()
    {
        var summary = CurrentVersionReportSummary.Build("8.4.0", hasAdvisory: true, standing: RegistryStanding.Delisted);

        await Assert.That(summary).IsEqualTo(
            "Security advisory affects the current version 8.4.0. "
            + "Version 8.4.0 has been delisted by its registry and will not be selected again.");
    }

    [Test]
    public async Task Build_WithASunsetOnly_StatesTheShutdownDate()
    {
        var summary = CurrentVersionReportSummary.Build(
            "2024-06-01", hasAdvisory: false, standing: null, sunsetAt: new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc));

        await Assert.That(summary).IsEqualTo("The provider announced this API shuts down on 2027-01-15.");
    }

    [Test]
    public async Task Build_WithEveryFinding_StatesThemInOrder()
    {
        var summary = CurrentVersionReportSummary.Build(
            "8.4.0", hasAdvisory: true, standing: RegistryStanding.Delisted,
            sunsetAt: new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc),
            deprecation: "8.4.0 is deprecated by its registry: use 9.x");

        await Assert.That(summary).IsEqualTo(
            "Security advisory affects the current version 8.4.0. "
            + "Version 8.4.0 has been delisted by its registry and will not be selected again. "
            + "The provider announced this API shuts down on 2027-01-15. "
            + "8.4.0 is deprecated by its registry: use 9.x");
    }

    [Test]
    public async Task Build_WithADeprecation_StatesItLast()
    {
        var summary = CurrentVersionReportSummary.Build(
            "8.4.0", hasAdvisory: true, standing: null, deprecation: "8.4.0 is deprecated by its registry: use 9.x");

        await Assert.That(summary).IsEqualTo(
            "Security advisory affects the current version 8.4.0. 8.4.0 is deprecated by its registry: use 9.x");
    }

    [Test]
    [Arguments(RegistryStanding.Offered)]
    [Arguments(null)]
    public async Task Build_WithNeitherFinding_Throws(RegistryStanding? standing)
    {
        await Assert.That(() => CurrentVersionReportSummary.Build("8.4.0", hasAdvisory: false, standing))
            .Throws<InvalidOperationException>();
    }
}
