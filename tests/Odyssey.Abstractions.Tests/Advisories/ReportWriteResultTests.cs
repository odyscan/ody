using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class ReportWriteResultTests
{
    [Test]
    public async Task MinusDroppedWrites_DocksTheWrittenCountAndLeavesTheRest()
    {
        var result = new ReportWriteResult(3, 2, 1, 4, vulnerable: 5).MinusDroppedWrites(2);

        await Assert.That(result).IsEqualTo(new ReportWriteResult(1, 2, 1, 4, vulnerable: 5));
    }

    [Test]
    [Arguments(0, 3)]
    [Arguments(3, 0)]
    [Arguments(4, 0)]
    [Arguments(-1, 3)]
    public async Task MinusDroppedWrites_ClampsRatherThanContradictingItself(int dropped, int expectedWritten)
    {
        var result = new ReportWriteResult(3, 2, 1, 4, vulnerable: 5).MinusDroppedWrites(dropped);

        await Assert.That(result).IsEqualTo(new ReportWriteResult(expectedWritten, 2, 1, 4, vulnerable: 5))
            .Because("it is clamped, not thrown, because the caller has already saved");
    }

    [Test]
    public async Task None_HasNoVulnerableCount()
    {
        await Assert.That(ReportWriteResult.None.Vulnerable).IsEqualTo(0);
    }

    [Test]
    public async Task Override_PiercedByAnAdvisory_CountsAsVulnerable()
    {
        var result = ReportWriteResult.Override(created: true, vulnerable: true);

        await Assert.That(result.Overrides).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(1);
    }

    [Test]
    public async Task Override_PiercedByAStanding_IsNotVulnerable()
    {
        var result = ReportWriteResult.Override(created: true, vulnerable: false);

        await Assert.That(result.Overrides).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(0).Because("a removed version pierces a freeze with no advisory");
    }

    [Test]
    public async Task Written_IsNotVulnerableByDefault()
    {
        await Assert.That(new ReportWriteResult(1, 0, 0, 0).Vulnerable).IsEqualTo(0);
    }

    [Test]
    public async Task Add_CarriesEveryCounter()
    {
        var sum = new ReportWriteResult(1, 2, 3, 4, vulnerable: 5)
            + new ReportWriteResult(10, 20, 30, 40, vulnerable: 50);

        await Assert.That(sum).IsEqualTo(new ReportWriteResult(11, 22, 33, 44, vulnerable: 55))
            .Because("each counter has a distinct value, so one the sum forgets shows up");
    }

    [Test]
    public async Task Add_None_IsTheIdentity()
    {
        var result = ReportWriteResult.Override(created: true, vulnerable: true);

        await Assert.That(result + ReportWriteResult.None).IsEqualTo(result);
        await Assert.That(ReportWriteResult.None + result).IsEqualTo(result);
    }

    [Test]
    public async Task FloatingVulnerable_Created_IsWrittenAndVulnerableButNotOverride()
    {
        var result = ReportWriteResult.FloatingVulnerable(created: true);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(0);
    }

    [Test]
    public async Task FloatingVulnerable_NotCreated_CountsVulnerableWithoutRecountingWritten()
    {
        var result = ReportWriteResult.FloatingVulnerable(created: false);

        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Vulnerable).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(0);
    }
}
