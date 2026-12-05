using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests.Advisories;

public sealed class AdvisoryLookupTests
{
    private static SecurityAdvisory Advisory => new("CVE-1", "HIGH", null, "", "", "");

    [Test]
    public async Task Ctor_UnavailableLookupCarryingAdvisories_CountsAsChecked()
    {
        var lookup = new AdvisoryLookup(false, [Advisory]);

        await Assert.That(lookup.Checked).IsTrue()
            .Because("a found advisory proves the lookup ran, and a provider bug must not fail the scan");
        await Assert.That(lookup.Advisories).Count().IsEqualTo(1);
    }

    [Test]
    public async Task With_CannotReintroduceTheImpossiblePair()
    {
        await Assert.That(typeof(AdvisoryLookup).GetProperty(nameof(AdvisoryLookup.Checked))!.SetMethod)
            .IsNull();
    }

    [Test]
    public async Task Default_HasEmptyAdvisories()
    {
        await Assert.That(default(AdvisoryLookup).Advisories).IsNotNull().Because("a struct's default skips every initializer");
        await Assert.That(default(AdvisoryLookup).Checked).IsFalse();
    }

    [Test]
    public async Task Ctor_EveryMeaningfulCombination_IsAccepted()
    {
        await Assert.That(AdvisoryLookup.Unavailable.Checked).IsFalse();
        await Assert.That(AdvisoryLookup.Clean.Checked).IsTrue();
        await Assert.That(AdvisoryLookup.Found([Advisory]).Advisories).Count().IsEqualTo(1);
    }
}
