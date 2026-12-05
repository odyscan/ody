using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class CredentialHostAllowlistTests
{
    private const int Https = 443;

    [Test]
    [Arguments("artifactory.corp", false)]
    [Arguments("https://artifactory.corp", false)]
    [Arguments("http://artifactory.corp", true)]
    public async Task Parse_TrustsTheHost_AndOnlyTheHttpFormPermitsCleartext(
        string entry, bool expectedPermitsCleartext)
    {
        var allowlist = CredentialHostAllowlist.Parse([entry]);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
        await Assert.That(allowlist.PermitsCleartext("artifactory.corp", Https))
            .IsEqualTo(expectedPermitsCleartext);
    }

    [Test]
    public async Task Parse_MatchesTheHostCaseInsensitively()
    {
        var allowlist = CredentialHostAllowlist.Parse(["Artifactory.Corp"]);

        await Assert.That(allowlist.Allows("artifactory.CORP", Https)).IsTrue();
    }

    [Test]
    public async Task Parse_ABareHostEntry_AuthorizesEveryPortOnThatHost()
    {
        var allowlist = CredentialHostAllowlist.Parse(["nexus.corp"]);

        await Assert.That(allowlist.Allows("nexus.corp", 8081)).IsTrue();
        await Assert.That(allowlist.Allows("nexus.corp", 9000)).IsTrue();
    }

    [Test]
    public async Task Parse_APortQualifiedEntry_AuthorizesOnlyThatPort()
    {
        var allowlist = CredentialHostAllowlist.Parse(["nexus.corp:8081"]);

        await Assert.That(allowlist.Allows("nexus.corp", 8081)).IsTrue();
        await Assert.That(allowlist.Allows("nexus.corp", 9000)).IsFalse()
            .Because("another port on the same machine is often another service");
        await Assert.That(allowlist.Allows("nexus.corp", Https)).IsFalse();
    }

    [Test]
    public async Task Parse_APortQualifiedCleartextEntry_PermitsCleartextOnlyOnThatPort()
    {
        var allowlist = CredentialHostAllowlist.Parse(["http://nexus.corp:8081"]);

        await Assert.That(allowlist.PermitsCleartext("nexus.corp", 8081)).IsTrue();
        await Assert.That(allowlist.PermitsCleartext("nexus.corp", 9000)).IsFalse();
    }

    [Test]
    public async Task Parse_AnHttpsPortQualifiedEntry_RefusesCleartextOnThatPort()
    {
        var allowlist = CredentialHostAllowlist.Parse(["nexus.corp:8081"]);

        await Assert.That(allowlist.PermitsCleartext("nexus.corp", 8081)).IsFalse();
    }

    [Test]
    public async Task Parse_AnHttpsHostListedTwice_StillRefusesCleartext()
    {
        var allowlist = CredentialHostAllowlist.Parse(["nexus.corp", "nexus.corp"]);

        await Assert.That(allowlist.PermitsCleartext("nexus.corp", Https)).IsFalse();
    }

    [Test]
    public async Task Parse_ABareCleartextEntryAlongsideAPortQualifiedOne_KeepsTheBroaderGrant()
    {
        var allowlist = CredentialHostAllowlist.Parse(["http://nexus.corp", "nexus.corp:8081"]);

        await Assert.That(allowlist.PermitsCleartext("nexus.corp", 8081)).IsTrue();
    }

    [Test]
    public async Task Parse_AUnicodeEntry_MatchesItsPunycodeHost()
    {
        var allowlist = CredentialHostAllowlist.Parse(["täst.de"]);

        await Assert.That(allowlist.Allows("xn--tst-qla.de", Https)).IsTrue()
            .Because("feed URLs give their host in punycode");
    }

    [Test]
    public async Task Parse_IgnoresATrailingDotOnTheHost()
    {
        var allowlist = CredentialHostAllowlist.Parse(["artifactory.corp."]);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Parse_WarnsAndSkipsAnEntryCarryingABackslash()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse([@"feeds.corp\path"], logger);

        await Assert.That(allowlist.Allows("feeds.corp", Https)).IsFalse()
            .Because("Uri turns '\\' into '/', so the entry would quietly approve the whole host");
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task Parse_WarnsAndSkipsAnEntryWhosePortSegmentIsEmpty()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse(["nexus.corp:"], logger);

        await Assert.That(allowlist.Allows("nexus.corp", Https)).IsFalse()
            .Because("it reads as every port, but Uri would narrow the empty port to :443");
        await Assert.That(allowlist.Allows("nexus.corp", 8081)).IsFalse();
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task Parse_WarnsAndSkipsAnEntryCarryingUserinfo()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse(["evil.example@artifactory.corp"], logger);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsFalse()
            .Because("Uri reads the host as artifactory.corp, but a person may read it the other way round");
        await Assert.That(allowlist.Allows("evil.example", Https)).IsFalse();
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task Allows_ForAHostThatMerelySharesASuffix_IsFalse()
    {
        var allowlist = CredentialHostAllowlist.Parse(["corp.example"]);

        await Assert.That(allowlist.Allows("evil.corp.example", Https)).IsFalse()
            .Because("an EndsWith match would pass every other test here");
        await Assert.That(allowlist.Allows("corp.example.evil", Https)).IsFalse();
    }

    [Test]
    public async Task Parse_IgnoresBlankAndCommentEntries()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse(
            ["", "   ", "# a comment", "artifactory.corp"], logger);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task Parse_WarnsAndSkipsAWildcardEntry()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse(["*.corp"], logger);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsFalse();
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task Parse_WarnsAndSkipsAnUnsupportedScheme()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse(["ftp://files.corp"], logger);

        await Assert.That(allowlist.Allows("files.corp", Https)).IsFalse();
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task Parse_KeepsTheValidEntriesAlongsideAnUnparsableOne()
    {
        var logger = new CapturingLogger<CredentialHostAllowlist>();

        var allowlist = CredentialHostAllowlist.Parse(["*.corp", "artifactory.corp"], logger);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Empty_TrustsNothing()
    {
        await Assert.That(CredentialHostAllowlist.Empty.Allows("artifactory.corp", Https)).IsFalse();
        await Assert.That(CredentialHostAllowlist.Empty.PermitsCleartext("artifactory.corp", Https)).IsFalse();
    }

    [Test]
    public async Task Allows_ForAHostThatWasNotListed_IsFalse()
    {
        var allowlist = CredentialHostAllowlist.Parse(["artifactory.corp"]);

        await Assert.That(allowlist.Allows("evil.example", Https)).IsFalse();
    }

    [Test]
    [Arguments("http://nexus.corp", "nexus.corp")]
    [Arguments("nexus.corp", "http://nexus.corp")]
    public async Task Parse_MergingAHostListedBothWays_KeepsCleartextWhicheverOrderTheyArriveIn(
        string first, string second)
    {
        var allowlist = CredentialHostAllowlist.Parse([first, second]);

        await Assert.That(allowlist.PermitsCleartext("nexus.corp", Https)).IsTrue()
            .Because("the merge reads the value it writes, so the two orders take different paths");
    }

    [Test]
    [Arguments("nexus.corp", "nexus.corp", false)]
    [Arguments("NEXUS.corp.", "nexus.corp", false)]
    [Arguments("http://nexus.corp", "nexus.corp", true)]
    [Arguments("https://nexus.corp", "nexus.corp", false)]
    [Arguments("nexus.corp:8081", "nexus.corp:8081", false)]
    [Arguments("http://nexus.corp:8081/", "nexus.corp:8081", true)]
    [Arguments("[::1]", "::1", false)]
    [Arguments("täst.de", "xn--tst-qla.de", false)]
    public async Task TryParseEntry_YieldsTheCanonicalKeyAndTheCleartextGrant(
        string entry, string expectedKey, bool expectedCleartext)
    {
        var parsed = CredentialHostAllowlist.TryParseEntry(entry, out var key, out var permitsCleartext);

        await Assert.That(parsed).IsTrue();
        await Assert.That(key).IsEqualTo(expectedKey);
        await Assert.That(permitsCleartext).IsEqualTo(expectedCleartext);
    }

    [Test]
    [Arguments("*.corp")]
    [Arguments("feeds.corp/path")]
    [Arguments("feeds.corp\\path")]
    [Arguments("user:pass@feeds.corp")]
    [Arguments("@feeds.corp")]
    [Arguments("\\feeds.corp")]
    [Arguments("ftp://feeds.corp")]
    [Arguments("feeds.corp:")]
    [Arguments("")]
    [Arguments("   ")]
    public async Task TryParseEntry_RefusesWhatTheGrammarDoesNotSpell(string entry)
    {
        await Assert.That(CredentialHostAllowlist.TryParseEntry(entry, out _, out _)).IsFalse();
    }

    [Test]
    public async Task TryParseEntry_ForNull_Throws()
    {
        await Assert.That(() => CredentialHostAllowlist.TryParseEntry(null!, out _, out _))
            .Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("nexus.corp", true)]
    [Arguments("  nexus.corp  ", true)]
    [Arguments("# a comment", false)]
    [Arguments("   # indented comment", false)]
    [Arguments("", false)]
    [Arguments("   ", false)]
    public async Task IsEntryLine_AnswersWhatTheParserSkips(string line, bool expected)
    {
        await Assert.That(CredentialHostAllowlist.IsEntryLine(line)).IsEqualTo(expected);
    }
}
