using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class ReportBandMappingTests
{
    /// <summary>An edition's own severity enum, declared in another order to show the mapping goes by name.</summary>
    public enum EditionSeverity
    {
        Critical,
        High,
        Medium,
        Low
    }

    [Test]
    [Arguments(ReportBand.Low, EditionSeverity.Low)]
    [Arguments(ReportBand.Medium, EditionSeverity.Medium)]
    [Arguments(ReportBand.High, EditionSeverity.High)]
    [Arguments(ReportBand.Critical, EditionSeverity.Critical)]
    public async Task ToSeverity_AndOf_MapEachBandToTheSeverityOfItsName(ReportBand band, EditionSeverity severity)
    {
        await Assert.That(band.ToSeverity<EditionSeverity>()).IsEqualTo(severity);
        await Assert.That(ReportBand.Of(severity)).IsEqualTo(band);
    }

    public enum SeverityWithoutCritical
    {
        Low,
        Medium,
        High
    }

    [Test]
    public async Task Of_AValueOutsideTheEnum_IsLow()
    {
        await Assert.That(ReportBand.Of((EditionSeverity)7)).IsEqualTo(ReportBand.Low);
    }

    [Test]
    public async Task ToSeverity_ABandOutsideTheEnum_IsLow()
    {
        await Assert.That(((ReportBand)7).ToSeverity<EditionSeverity>()).IsEqualTo(EditionSeverity.Low);
    }

    [Test]
    public async Task ToSeverity_ABandTheSeverityEnumDoesNotName_IsLow()
    {
        await Assert.That(ReportBand.Critical.ToSeverity<SeverityWithoutCritical>()).IsEqualTo(SeverityWithoutCritical.Low);
    }
}
