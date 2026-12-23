namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class VersionSpellingExtensionsTests
{
    [Test]
    [Arguments("v8.0.0", "8.0.0")]
    [Arguments("V8.0.0", "8.0.0")]
    [Arguments("8.0.0", "8.0.0")]
    [Arguments("vv8.0.0", "v8.0.0")]
    [Arguments("", "")]
    public async Task TrimVersionPrefix_RemovesSingleLeadingV(string version, string expected)
    {
        await Assert.That(version.TrimVersionPrefix()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("4.6.0", "4.6.0", true)]
    [Arguments("V4.6.0-Beta", "v4.6.0-beta", true)]
    [Arguments("4.6", "4.6.0", false)]
    public async Task Spells_Exact_MatchesOnlyTheSameText(string spelled, string version, bool expected)
    {
        await Assert.That(spelled.Spells(version, padded: false)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("4.6", "4.6.0", true)]
    [Arguments("13", "13.0.0", true)]
    [Arguments("4.0.0.0", "4.0.0", true)]
    [Arguments("0", "0.0.0", true)]
    [Arguments("2.0-BETA.1", "2.0.0-beta.1", true)]
    [Arguments("4.6.1", "4.6", false)]
    [Arguments("10", "1.0.0", false)]
    [Arguments("1.10", "1.1.0", false)]
    [Arguments("2.0", "2.0.0-beta.1", false)]
    [Arguments("2.0.0+build.1", "2.0", false)]
    public async Task Spells_Padded_IgnoresOnlyTrailingZeroParts(string spelled, string version, bool expected)
    {
        await Assert.That(spelled.Spells(version, padded: true)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("4.6.0", "4.6 4.6.0.0")]
    [Arguments("13.0.0", "13 13.0 13.0.0.0")]
    [Arguments("0.0.0", "0 0.0 0.0.0.0")]
    [Arguments("4.0.0.0", "4 4.0 4.0.0")]
    [Arguments("1.0", "1 1.0.0 1.0.0.0")]
    [Arguments("2.0.0-beta.1", "2-beta.1 2.0-beta.1 2.0.0.0-beta.1")]
    [Arguments("1.3.1", "")]
    [Arguments("13", "")]
    public async Task Paddings_VersionEndingInZero_IsEveryOtherOneToFourPartSpelling(string version, string expected)
    {
        await Assert.That(string.Join(' ', version.Paddings())).IsEqualTo(expected);
    }

    [Test]
    [Arguments("1", true)]
    [Arguments("v8.0", true)]
    [Arguments("1.0.0-rc.1", true)]
    [Arguments("10.0.0", true)]
    [Arguments("0.1.0", false)]
    [Arguments("0.0.0", false)]
    [Arguments("1.0.1", false)]
    public async Task StartsMajor_OnlyWhenEveryLaterNumberIsZero(string version, bool expected)
    {
        await Assert.That(version.StartsMajor()).IsEqualTo(expected);
    }
}
