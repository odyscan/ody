using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class CvssSeverityTests
{
    [Test]
    [Arguments(0.0, "None")]
    [Arguments(0.1, "Low")]
    [Arguments(3.9, "Low")]
    [Arguments(4.0, "Medium")]
    [Arguments(6.9, "Medium")]
    [Arguments(7.0, "High")]
    [Arguments(8.9, "High")]
    [Arguments(9.0, "Critical")]
    [Arguments(10.0, "Critical")]
    public async Task Band_MapsScoreToQualitativeRating(double score, string expected)
    {
        await Assert.That(CvssSeverity.Band(score)).IsEqualTo(expected);
    }

    [Test]
    public async Task Band_NegativeOrOutOfRange_ClampsToNoneAndCritical()
    {
        await Assert.That(CvssSeverity.Band(-1.0)).IsEqualTo("None");
        await Assert.That(CvssSeverity.Band(99.0)).IsEqualTo("Critical");
    }

    [Test]
    public async Task Band_NaN_IsNoneNotCritical()
    {
        await Assert.That(CvssSeverity.Band(double.NaN)).IsEqualTo("None")
            .Because("NaN fails every '<', so a naive catch-all would band it Critical");
    }

    [Test]
    [Arguments("MODERATE", "Medium")]
    [Arguments("Moderate", "Medium")]
    [Arguments("medium", "Medium")]
    [Arguments("HIGH", "High")]
    [Arguments("critical", "Critical")]
    [Arguments("LOW", "Low")]
    [Arguments("none", "None")]
    public async Task NormalizeBand_TextualBand_MapsToCanonicalName(string severity, string expected)
    {
        await Assert.That(CvssSeverity.NormalizeBand(severity)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("9.8", "Critical")]
    [Arguments("7.5", "High")]
    [Arguments("0.0", "None")]
    public async Task NormalizeBand_NumericScore_Bands(string severity, string expected)
    {
        await Assert.That(CvssSeverity.NormalizeBand(severity)).IsEqualTo(expected);
    }

    [Test]
    public async Task NormalizeBand_CvssVector_ReturnsVerbatim()
    {
        const string vector = "CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H";
        await Assert.That(CvssSeverity.NormalizeBand(vector)).IsEqualTo(vector)
            .Because("there is no CVSS calculator here, and a vector still beats \"unknown\"");
    }

    [Test]
    public async Task NormalizeBand_Empty_IsEmpty()
    {
        await Assert.That(CvssSeverity.NormalizeBand(string.Empty)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments(0.0)]
    [Arguments(0.1)]
    [Arguments(7.5)]
    [Arguments(10.0)]
    public async Task IsScorable_InsideTheCvssRange_IsTrue(double score)
    {
        await Assert.That(CvssSeverity.IsScorable(score)).IsTrue()
            .Because("a check that rejected every score would pass the out-of-range test alone");
    }

    [Test]
    [Arguments(10.1)]
    [Arguments(99.9)]
    [Arguments(-0.1)]
    public async Task IsScorable_OutsideTheCvssRange_IsFalse(double score)
    {
        await Assert.That(CvssSeverity.IsScorable(score)).IsFalse()
            .Because("outside 0-10 means a broken source, not a stronger finding");
    }

    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    public async Task IsScorable_NonFinite_IsFalse(double score)
    {
        await Assert.That(CvssSeverity.IsScorable(score)).IsFalse();
    }

    [Test]
    [Arguments("9.8", 9.8)]
    [Arguments("0.0", 0.0)]
    [Arguments("10.0", 10.0)]
    public async Task ReadScore_InsideTheCvssRange_ReportsTheScore(string severity, double expected)
    {
        var (score, outOfRange) = CvssSeverity.ReadScore(severity);

        await Assert.That(score).IsEqualTo(expected);
        await Assert.That(outOfRange).IsNull();
    }

    [Test]
    [Arguments("99.9", 99.9)]
    [Arguments("-0.1", -0.1)]
    public async Task ReadScore_OutsideTheCvssRange_ReportsTheRejectedNumber(string severity, double rejected)
    {
        var (score, outOfRange) = CvssSeverity.ReadScore(severity);

        await Assert.That(score).IsNull();
        await Assert.That(outOfRange).IsEqualTo(rejected).Because("it is carried back so the warning can name it");
    }

    [Test]
    [Arguments("HIGH")]
    [Arguments("CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H")]
    [Arguments("NaN")]
    [Arguments("")]
    [Arguments(null)]
    public async Task ReadScore_NotANumber_ReportsNeither(string? severity)
    {
        var (score, outOfRange) = CvssSeverity.ReadScore(severity);

        await Assert.That(score).IsNull();
        await Assert.That(outOfRange).IsNull();
    }

    [Test]
    [Arguments("1,0")]
    [Arguments("1 000")]
    public async Task ReadScore_GroupSeparators_AreNotAScore(string severity)
    {
        var (score, outOfRange) = CvssSeverity.ReadScore(severity);

        await Assert.That(score).IsNull()
            .Because("\"1,0\" means 1.0; read with a group separator it is a plausible 10, shown as Critical");
        await Assert.That(outOfRange).IsNull();
    }
}
