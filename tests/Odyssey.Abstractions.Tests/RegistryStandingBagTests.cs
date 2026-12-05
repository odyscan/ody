using System.Text.Json.Nodes;
using Odyssey.Abstractions.Advisories;

namespace Odyssey.Abstractions.Tests;

public sealed class RegistryStandingBagTests
{
    private static JsonObject Stating(string word) =>
        new() { ["odyssey"] = new JsonObject { ["standing"] = word } };

    [Test]
    public async Task Of_ABagBuiltForAStanding_ReadsThatStandingBack()
    {
        await Assert.That(RegistryStandingBag.Of(RegistryStandingBag.Bag(RegistryStanding.Removed)))
            .IsEqualTo(RegistryStanding.Removed);
    }

    [Test]
    public async Task Bag_WritesTheStandingAsItsWord()
    {
        await Assert.That(RegistryStandingBag.Bag(RegistryStanding.Removed).ToJsonString())
            .IsEqualTo("""{"odyssey":{"standing":"removed"}}""");
    }

    [Test]
    [Arguments("offered", RegistryStanding.Offered)]
    [Arguments("delisted", RegistryStanding.Delisted)]
    [Arguments("removed", RegistryStanding.Removed)]
    public async Task Of_EachStoredWord_ReadsItsStanding(string word, RegistryStanding expected)
    {
        await Assert.That(RegistryStandingBag.Of(Stating(word))).IsEqualTo(expected);
    }

    [Test]
    [Arguments("withdrawn")]
    [Arguments("Removed")]
    [Arguments("")]
    public async Task Of_AWordOutsideTheClosedSet_ReadsAsNoStanding(string word)
    {
        var standing = RegistryStandingBag.Of(Stating(word));

        await Assert.That(standing).IsNull();
        await Assert.That(RegistryStandingGrade.IsFinding(standing)).IsFalse();
        await Assert.That(RegistryStandingGrade.Band(standing)).IsEqualTo(ReportBand.Low);
    }

    [Test]
    public async Task Of_ABagWithNoStanding_IsNull()
    {
        await Assert.That(RegistryStandingBag.Of(new JsonObject { ["nuget"] = new JsonObject() })).IsNull();
    }
}
