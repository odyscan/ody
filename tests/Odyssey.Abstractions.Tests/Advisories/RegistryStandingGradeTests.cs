using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class RegistryStandingGradeTests
{
    [Test]
    public async Task Sentence_ForRemoved_SaysTheVersionIsGone()
    {
        var sentence = RegistryStandingGrade.Sentence(RegistryStanding.Removed, "8.4.0");

        await Assert.That(sentence).IsEqualTo("Version 8.4.0 is no longer available from its registry.");
    }

    [Test]
    public async Task Sentence_ForDelisted_SaysNothingWillSelectItAgain()
    {
        var sentence = RegistryStandingGrade.Sentence(RegistryStanding.Delisted, "8.4.0");

        await Assert.That(sentence)
            .IsEqualTo("Version 8.4.0 has been delisted by its registry and will not be selected again.");
    }

    [Test]
    [Arguments(RegistryStanding.Offered)]
    [Arguments(null)]
    public async Task Sentence_ForAnythingThatIsNotAFinding_IsNull(RegistryStanding? standing)
    {
        await Assert.That(RegistryStandingGrade.Sentence(standing, "8.4.0")).IsNull();
    }

    [Test]
    [Arguments(RegistryStanding.Offered)]
    [Arguments(RegistryStanding.Delisted)]
    [Arguments(RegistryStanding.Removed)]
    [Arguments(null)]
    public async Task Sentence_IsWrittenForExactlyTheStandingsThatAreFindings(RegistryStanding? standing)
    {
        await Assert.That(RegistryStandingGrade.Sentence(standing, "8.4.0") is not null)
            .IsEqualTo(RegistryStandingGrade.IsFinding(standing))
            .Because("they are two hand-written lists of one fact, so adding a word to only one fails here");
    }

    [Test]
    [Arguments(RegistryStanding.Removed, ReportBand.Critical)]
    [Arguments(RegistryStanding.Delisted, ReportBand.Medium)]
    [Arguments(RegistryStanding.Offered, ReportBand.Low)]
    [Arguments(null, ReportBand.Low)]
    public async Task Band_EachStanding_GradesItsBand(RegistryStanding? standing, ReportBand expected) =>
        await Assert.That(RegistryStandingGrade.Band(standing)).IsEqualTo(expected)
            .Because("removed cannot be restored from the registry; delisted still installs");

    [Test]
    [Arguments(RegistryStanding.Offered, true)]
    [Arguments(null, false)]
    [Arguments(RegistryStanding.Delisted, false)]
    [Arguments(RegistryStanding.Removed, false)]
    public async Task FindingMayRetire_OnlyOnAPositiveOffered(RegistryStanding? concludedStanding, bool mayRetire) =>
        await Assert.That(RegistryStandingGrade.FindingMayRetire(concludedStanding)).IsEqualTo(mayRetire)
            .Because("only offered clears a finding; concluding nothing does not");
}
