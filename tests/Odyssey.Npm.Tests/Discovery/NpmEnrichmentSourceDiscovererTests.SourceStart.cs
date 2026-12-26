using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Npm.Discovery.Tests;

public sealed partial class NpmEnrichmentSourceDiscovererTests
{
    private static string PackumentWithVersionRepositories(
        string latest, string versions, string homepage = "https://opentelemetry.io") => $$"""
        {
          "name": "@opentelemetry/api",
          "dist-tags": { "latest": "{{latest}}" },
          "repository": { "type": "git", "url": "git+https://github.com/open-telemetry/opentelemetry-js.git" },
          "homepage": "{{homepage}}",
          "versions": { {{versions}} }
        }
        """;

    [Test]
    public async Task DiscoverAsync_OlderVersionsNameAnotherRepository_StartsTheSourceAtTheVersionAfterThem()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.10.0", $$"""
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.10.0": { "repository": {{SourceRepository}} },
            "1.1.0": { "repository": {{PreviousRepository}} },
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.9.0": { "repository": {{SourceRepository}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        var start = new SourceStart("1.3.0", "git+https://github.com/open-telemetry/opentelemetry-js-api.git");
        await Assert.That(result!.Candidates).IsEquivalentTo(
        [
            new UrlCandidate("git+https://github.com/open-telemetry/opentelemetry-js.git", UrlKind.Repository) { Start = start },
            new UrlCandidate("https://opentelemetry.io", UrlKind.Homepage),
        ]);
        await Assert.That(handler.SentRequests).HasSingleItem();
    }

    [Test]
    public async Task DiscoverAsync_OlderVersionNamesNoRepository_TheWalkGoesOnPastIt()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.1": { },
            "1.2.0": { "repository": { "type": "git", "url": "https://gitlab.com/owner/repo" } },
            "1.1.0": { "repository": {{PreviousRepository}} },
            "1.0.0": { "repository": {{PreviousRepository}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.2.0", "git+https://github.com/open-telemetry/opentelemetry-js-api.git"));
    }

    [Test]
    public async Task DiscoverAsync_OlderVersionWritesItsRepositoryAsAString_ReadsItAsTheUrl()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": "git://github.com/open-telemetry/opentelemetry-js-api.git" },
            "1.1.0": { "repository": "open-telemetry/opentelemetry-js-api" }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.3.0", "git://github.com/open-telemetry/opentelemetry-js-api.git"));
    }

    [Test]
    [Arguments("42")]
    [Arguments("[]")]
    [Arguments("""{ "url": 42 }""")]
    public async Task DiscoverAsync_OlderVersionsRepositoryIsUnreadable_TheWalkGoesOnPastIt(string repository)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.1": { "repository": {{repository}} },
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.1.0": { "repository": {{PreviousRepository}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.2.1", "git+https://github.com/open-telemetry/opentelemetry-js-api.git"));
    }

    [Test]
    [Arguments("\"1.2.1\"")]
    [Arguments("[]")]
    [Arguments("null")]
    public async Task DiscoverAsync_OlderVersionIsNotAnObject_TheWalkGoesOnPastIt(string entry)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.1": {{entry}},
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.1.0": { "repository": {{PreviousRepository}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.2.1", "git+https://github.com/open-telemetry/opentelemetry-js-api.git"));
    }

    [Test]
    [Arguments("""
        "versions": { "1.3.0": { "repository": {{SOURCE}} }, "1.2.0": { "repository": {{PREVIOUS}} }, "1.1.0": { "repository": {{PREVIOUS}} } }
        """)]
    [Arguments("""
        "dist-tags": { "latest": "2.0.0" },
        "versions": { "1.3.0": { "repository": {{SOURCE}} }, "1.2.0": { "repository": {{PREVIOUS}} }, "1.1.0": { "repository": {{PREVIOUS}} } }
        """)]
    [Arguments("""
        "dist-tags": "1.3.0",
        "versions": { "1.3.0": { "repository": {{SOURCE}} }, "1.2.0": { "repository": {{PREVIOUS}} }, "1.1.0": { "repository": {{PREVIOUS}} } }
        """)]
    [Arguments("""
        "dist-tags": { "latest": 130 },
        "versions": { "1.3.0": { "repository": {{SOURCE}} }, "1.2.0": { "repository": {{PREVIOUS}} }, "1.1.0": { "repository": {{PREVIOUS}} } }
        """)]
    [Arguments("""
        "dist-tags": { "latest": "1.3.0" },
        "versions": ["1.3.0", "1.2.0"]
        """)]
    [Arguments("""
        "dist-tags": { "latest": "1.3.0" }
        """)]
    public async Task DiscoverAsync_PackumentLacksAUsableHistory_KeepsTheSourceWithNoStart(string history)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", $$"""
            {
              "name": "@opentelemetry/api",
              "repository": {{SourceRepository}},
              {{history.Replace("{{SOURCE}}", SourceRepository).Replace("{{PREVIOUS}}", PreviousRepository)}}
            }
            """);

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates).IsEquivalentTo(
            [new UrlCandidate("git+https://github.com/open-telemetry/opentelemetry-js.git", UrlKind.Repository)]);
    }

    [Test]
    public async Task DiscoverAsync_OneOlderVersionNamesAnotherRepository_IsNotAMove()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.1.0": { "repository": {{SourceRepository}} },
            "1.0.0": { "repository": {{PreviousRepository}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates.All(c => c.Start is null)).IsTrue().Because("tape 5.8.0 names tape-testling/tape: a typo between versions naming the source and an older name of it");
    }

    [Test]
    public async Task DiscoverAsync_OneOlderVersionNamesAnotherRepositoryBeforeARealMove_TheMoveSetsTheStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": "https://github.com/open-telemetry/typo" },
            "1.1.0": { "repository": {{PreviousRepository}} },
            "1.0.0": { "repository": {{PreviousRepository}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.2.0", "git+https://github.com/open-telemetry/opentelemetry-js-api.git"));
    }

    [Test]
    public async Task DiscoverAsync_OldestVersionsNameAThirdRepository_ThePreviousOneHasAStartToo()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.1.0": { "repository": {{PreviousRepository}} },
            "1.0.1": { "repository": "https://github.com/first/api" },
            "1.0.0": { "repository": "https://github.com/first/api" }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.3.0", "git+https://github.com/open-telemetry/opentelemetry-js-api.git")
            {
                PreviousStart = new SourceStart("1.1.0", "https://github.com/first/api"),
            });
    }

    [Test]
    public async Task DiscoverAsync_PreviousRepositoryNamesAFolder_TheStartNamesTheFolder()
    {
        var (discoverer, handler) = Create();
        const string inFolder = """{ "url": "git+https://github.com/old/monorepo.git", "directory": "packages/api" }""";
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": {{inFolder}} },
            "1.1.0": { "repository": {{inFolder}} }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.3.0", "https://github.com/old/monorepo/tree/HEAD/packages/api"));
    }

    [Test]
    public async Task DiscoverAsync_HomepageNamesAnotherGitHubRepository_GetsNoStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.1.0": { "repository": {{PreviousRepository}} }
            """, homepage: "https://github.com/open-telemetry/opentelemetry-docs"));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsNotNull();
        await Assert.That(result.Candidates[1].Start).IsNull().Because("only repository has a history to walk, so a homepage naming another repository keeps all its versions");
    }

    [Test]
    public async Task DiscoverAsync_HomepageStillNamesThePreviousRepository_TheMoveStillSetsTheStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": {{PreviousRepository}} },
            "1.1.0": { "repository": {{PreviousRepository}} }
            """, homepage: "https://github.com/open-telemetry/opentelemetry-js-api#readme"));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Start).IsEqualTo(
            new SourceStart("1.3.0", "git+https://github.com/open-telemetry/opentelemetry-js-api.git"));
        await Assert.That(result.Candidates[1].Start).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_NoOlderVersionNamesAnotherRepository_HasNoStart()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithVersionRepositories("1.3.0", $$"""
            "1.3.0": { "repository": {{SourceRepository}} },
            "1.2.0": { "repository": { "url": "https://github.com/Open-Telemetry/OpenTelemetry-JS", "directory": "api" } },
            "1.1.0": { }
            """));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates.All(c => c.Start is null)).IsTrue().Because("repositories compare as owner/repo: casing and a monorepo folder do not make another repository");
    }
}
