using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class CredentialTrustPolicyTests
{
    private static CredentialTrustPolicy PolicyWith(params string[] allowlistEntries) =>
        new(CredentialHostAllowlist.Parse(allowlistEntries));

    [Test]
    public async Task Evaluate_HttpsFeedNamedByAnOutOfRepoConfig_IsAllowed()
    {
        var reason = PolicyWith().Evaluate(new Uri("https://artifactory.corp/api/npm/"), declaredOutOfRepo: true);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.None);
    }

    [Test]
    public async Task Evaluate_HttpsFeedKnownOnlyToTheRepo_IsDeniedAsUntrustedHost()
    {
        var reason = PolicyWith().Evaluate(new Uri("https://evil.example/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.UntrustedHost)
            .Because("config inside the repository may route, but never introduce a credentialed host");
    }

    [Test]
    public async Task Evaluate_HttpsFeedKnownOnlyToTheRepoButAllowlisted_IsAllowed()
    {
        var reason = PolicyWith("evil.example").Evaluate(new Uri("https://evil.example/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.None);
    }

    [Test]
    public async Task Evaluate_CleartextFeedTrustedOnlyByProvenance_IsDeniedAsInsecureScheme()
    {
        var reason = PolicyWith().Evaluate(new Uri("http://artifactory.corp/"), declaredOutOfRepo: true);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.InsecureScheme)
            .Because("only an \"http://\" allowlist entry grants plain http");
    }

    [Test]
    public async Task Evaluate_CleartextFeedOnASchemeQualifiedAllowlistEntry_IsAllowed()
    {
        var reason = PolicyWith("http://nexus.corp:8081").Evaluate(
            new Uri("http://nexus.corp:8081/repository/npm/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.None);
    }

    [Test]
    public async Task Evaluate_CleartextFeedOnABareAllowlistEntry_IsDeniedAsInsecureScheme()
    {
        var reason = PolicyWith("nexus.corp").Evaluate(new Uri("http://nexus.corp/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.InsecureScheme);
    }

    [Test]
    public async Task Evaluate_LoopbackOverCleartextWithATrustRoute_IsAllowed()
    {
        var reason = PolicyWith().Evaluate(new Uri("http://localhost:4873/"), declaredOutOfRepo: true);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.None);
    }

    [Test]
    public async Task Evaluate_LoopbackAllowlistedByTheOperator_IsAllowedOverCleartext()
    {
        var reason = PolicyWith("localhost").Evaluate(
            new Uri("http://localhost:4873/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.None);
    }

    [Test]
    public async Task Evaluate_LoopbackKnownOnlyToTheRepo_IsDeniedAsUntrustedHost()
    {
        var reason = PolicyWith().Evaluate(new Uri("http://localhost:4873/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.UntrustedHost)
            .Because("otherwise a committed .npmrc could send a secret to any local listener, such as a CI sidecar");
    }

    [Test]
    public async Task Evaluate_APortQualifiedAllowlistEntry_DoesNotAuthorizeAnotherPortOnThatHost()
    {
        var reason = PolicyWith("nexus.corp:8081").Evaluate(
            new Uri("https://nexus.corp:8000/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.UntrustedHost);
    }

    [Test]
    public async Task Evaluate_AFeedWhoseHostIsPunycode_MatchesTheUnicodeAllowlistEntry()
    {
        var reason = PolicyWith("täst.de").Evaluate(new Uri("https://xn--tst-qla.de/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.None);
    }

    [Test]
    public async Task Evaluate_UntrustedHostOverCleartext_ReportsTheUntrustedHost()
    {
        var reason = PolicyWith().Evaluate(new Uri("http://evil.example/"), declaredOutOfRepo: false);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.UntrustedHost);
    }

    [Test]
    public async Task Evaluate_ASchemeThatIsNeitherHttpNorHttps_IsDeniedWithoutOfferingTheHttpRemedy()
    {
        var reason = PolicyWith("files.corp").Evaluate(new Uri("file:///mnt/feed/"), declaredOutOfRepo: true);

        await Assert.That(reason).IsEqualTo(CredentialTrustDenial.UnsupportedScheme);
        await Assert.That(reason.Description).DoesNotContain("http://host");
    }

    [Test]
    public async Task Evaluate_IsPure_AndCountsNothingByItself()
    {
        var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialResolveDenials);
        using (outcomes)
        {
            PolicyWith().Evaluate(new Uri("https://evil.example/"), declaredOutOfRepo: false);
        }

        await Assert.That(outcomes).IsEmpty();
    }

    /// <summary>A plain-http feed is given a trust route, so it is denied only for its scheme.</summary>
    [Test]
    [Arguments("https://evil.example/", CredentialTrustDenialReasons.UntrustedHost)]
    [Arguments("http://artifactory.corp/", CredentialTrustDenialReasons.InsecureScheme)]
    [Arguments("ftp://artifactory.corp/", CredentialTrustDenialReasons.UnsupportedScheme)]
    public async Task Authorize_Denial_CountsTheOutcomeOnTheDenialCounter(string feedUrl, string expectedOutcome)
    {
        var declaredOutOfRepo = feedUrl.StartsWith("http://", StringComparison.Ordinal);
        var outcomes = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialResolveDenials);
        using (outcomes)
        {
            PolicyWith().Authorize(new Uri(feedUrl), declaredOutOfRepo, "/repo/.npmrc", logger: null);
        }

        await Assert.That(outcomes).Contains(expectedOutcome);
    }

    [Test]
    public async Task Authorize_Denial_WarnsNamingTheHostTheDeclaringFileAndTheReason()
    {
        var logger = new CapturingLogger<CredentialTrustPolicy>();

        var denial = PolicyWith().Authorize(
            new Uri("https://evil.example/"), declaredOutOfRepo: false, "/repo/.npmrc", logger);

        await Assert.That(denial).IsNotNull();
        await Assert.That(logger.Warnings.Single())
            .Contains("evil.example").And.Contains("/repo/.npmrc")
            .And.Contains(CredentialTrustDenial.UntrustedHost.Description);
    }

    [Test]
    public async Task Authorize_Denial_NamesThePunycodeHostTheAllowlistWouldMatch()
    {
        var logger = new CapturingLogger<CredentialTrustPolicy>();

        PolicyWith().Authorize(
            new Uri("https://täst.de/"), declaredOutOfRepo: false, "/repo/.npmrc", logger);

        await Assert.That(logger.Warnings.Single()).Contains("xn--tst-qla.de")
            .Because("the user pastes this host into --allow-credential-host, which matches punycode");
    }

    [Test]
    public async Task Authorize_AnAllowedFeed_ReturnsNoDenialAndSaysNothing()
    {
        var logger = new CapturingLogger<CredentialTrustPolicy>();

        var denial = PolicyWith().Authorize(
            new Uri("https://artifactory.corp/"), declaredOutOfRepo: true, "/home/.npmrc", logger);

        await Assert.That(denial).IsNull();
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task Authorize_Denial_ReturnsTheFactsTheScanReportNeeds()
    {
        var denial = PolicyWith().Authorize(
            new Uri("https://evil.example/"), declaredOutOfRepo: false, "/repo/.npmrc", logger: null);

        await Assert.That(denial).IsNotNull();
        await Assert.That(denial!.Host).IsEqualTo("evil.example");
        await Assert.That(denial.DeclaringConfigPath).IsEqualTo("/repo/.npmrc");
        await Assert.That(denial.Reason).IsEqualTo(CredentialTrustDenial.UntrustedHost);
    }

    [Test]
    public async Task Authorize_Denial_CarriesThePunycodeHostTheRemedyMustName()
    {
        var denial = PolicyWith().Authorize(
            new Uri("https://täst.de/"), declaredOutOfRepo: false, "/repo/.npmrc", logger: null);

        await Assert.That(denial!.Host).IsEqualTo("xn--tst-qla.de");
    }

    [Test]
    [Arguments(CredentialTrustDenial.UntrustedHost, CredentialTrustDenialReasons.UntrustedHost)]
    [Arguments(CredentialTrustDenial.InsecureScheme, CredentialTrustDenialReasons.InsecureScheme)]
    [Arguments(CredentialTrustDenial.UnsupportedScheme, CredentialTrustDenialReasons.UnsupportedScheme)]
    public async Task MetricOutcome_IsTheStableTagValueForEachDenial(
        CredentialTrustDenial denial, string expectedTag)
    {
        await Assert.That(denial.MetricOutcome).IsEqualTo(expectedTag).Because("dashboards query these strings");
    }

    [Test]
    [Arguments(CredentialTrustDenial.UntrustedHost, "nexus.corp")]
    [Arguments(CredentialTrustDenial.InsecureScheme, "http://nexus.corp")]
    public async Task TrustEntryFor_NamesTheEntryThatActuallyLiftsEachDenial(
        CredentialTrustDenial reason, string expectedEntry)
    {
        await Assert.That(reason.TrustEntryFor("nexus.corp")).IsEqualTo(expectedEntry);
    }

    [Test]
    public async Task TrustEntryFor_AnUnsupportedScheme_HasNoEntry()
    {
        await Assert.That(CredentialTrustDenial.UnsupportedScheme.TrustEntryFor("files.corp")).IsEmpty();
    }

    [Test]
    public async Task TrustEntryFor_AnIPv6Host_IsBracketedSoTheGrammarAcceptsIt()
    {
        var entry = CredentialTrustDenial.UntrustedHost.TrustEntryFor("::1");

        await Assert.That(entry).IsEqualTo("[::1]")
            .Because("IdnHost drops the brackets, but an entry needs them");
        await Assert.That(CredentialHostAllowlist.TryParseEntry(entry, out _, out _)).IsTrue();
    }

    [Test]
    public async Task TryParseFeedUrl_ForARelativeUrl_WarnsAndReturnsFalse()
    {
        var logger = new CapturingLogger<CredentialTrustPolicy>();

        var parsed = CredentialTrustPolicy.TryParseFeedUrl("not a url", logger, out _);

        await Assert.That(parsed).IsFalse();
        await Assert.That(logger.Warnings).IsNotEmpty();
    }
}
