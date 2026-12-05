using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.Npm.Discovery.Tests.NpmCredentialReaderSetup;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmCredentialReaderSuggestTests
{
    [Test]
    public async Task Suggest_FromTheUsersNpmrc_OffersTheTokenAndTheFileItCameFrom()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [AncestorNpmrc] = "//npm.company.com/:_authToken=user-token" });

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion!.Credential.Token).IsEqualTo("user-token");
        await Assert.That(suggestion.Credential.Scheme).IsEqualTo(CredentialScheme.BearerToken);
        await Assert.That(suggestion.ConfigPath).IsEqualTo(AncestorNpmrc);
        await Assert.That(suggestion.EnvironmentReference).IsEmpty();
    }

    [Test]
    public async Task Suggest_ForATokenOnlyTheRepositoryDeclares_OffersNothingEvenForAHostTheUserNamed()
    {
        var reader = CreateReader(new Dictionary<string, string>
        {
            [AncestorNpmrc] = "registry=https://npm.company.com/",
            [InRepoNpmrc] = "//npm.company.com/:_authToken=repo-token"
        });

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull().Because("Resolve accepts this pair, but a saved value may not come from the repository at all");
    }

    [Test]
    public async Task Suggest_NeverOffersTheBareGlobalToken()
    {
        var reader = CreateReader(new Dictionary<string, string>
        {
            [AncestorNpmrc] = """
                registry=https://npm.company.com/
                _authToken=global-token
                """
        });

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_FromAnEnvironmentReference_NamesTheReference()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [AncestorNpmrc] = "//npm.company.com/:_authToken=${NPM_TOKEN}" },
            env: ("NPM_TOKEN", "env-token"));

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion!.Credential.Token).IsEqualTo("env-token");
        await Assert.That(suggestion.EnvironmentReference).IsEqualTo("${NPM_TOKEN}");
    }

    [Test]
    public async Task Suggest_FromAValueMixingTextAndAReference_NamesNoReference()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [AncestorNpmrc] = "//npm.company.com/:_authToken=abc${PART}" },
            env: ("PART", "def"));

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion!.Credential.Token).IsEqualTo("abcdef");
        await Assert.That(suggestion.EnvironmentReference).IsEmpty().Because("showing 'abc${PART}' would print 'abc', which is part of the secret");
    }

    [Test]
    public async Task Suggest_WithAnUnsetEnvironmentReference_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [AncestorNpmrc] = "//npm.company.com/:_authToken=${NPM_TOKEN}" });

        var suggestion = reader.Suggest(Repo, FeedUrl, Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_WithAnUnparsableFeedUrl_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [AncestorNpmrc] = "//npm.company.com/:_authToken=user-token" });

        var suggestion = reader.Suggest(Repo, "not a url", Repo);

        await Assert.That(suggestion).IsNull();
    }

    [Test]
    public async Task Suggest_ForAPlainHttpFeed_OffersNothing()
    {
        var reader = CreateReader(
            new Dictionary<string, string> { [AncestorNpmrc] = "//npm.company.com/:_authToken=user-token" });

        var suggestion = reader.Suggest(Repo, "http://npm.company.com/", Repo);

        await Assert.That(suggestion).IsNull().Because("a saved token would then be sent over plain http");
    }
}
