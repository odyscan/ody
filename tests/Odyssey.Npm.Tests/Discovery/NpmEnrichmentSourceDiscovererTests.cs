using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using System.Text.Json;

namespace Odyssey.Npm.Discovery.Tests;

public sealed partial class NpmEnrichmentSourceDiscovererTests
{
    private const string RegistryUrl = NpmEcosystem.DefaultRegistryUrl;
    private const string GitHubUrl = "https://github.com/owner/repo";

    private static string PackumentWithRepository(string repositoryUrl) => $$"""
        {
          "name": "lodash",
          "repository": {
            "type": "git",
            "url": "{{repositoryUrl}}"
          }
        }
        """;

    private static string PackumentWithHomepage(string homepage) => $$"""
        {
          "name": "lodash",
          "homepage": "{{homepage}}"
        }
        """;

    private static string PackumentWithBoth(string repositoryUrl, string homepage) => $$"""
        {
          "name": "lodash",
          "repository": {
            "type": "git",
            "url": "{{repositoryUrl}}"
          },
          "homepage": "{{homepage}}"
        }
        """;

    private static (NpmEnrichmentSourceDiscoverer Discoverer, FakeHttpMessageHandler Handler) Create() =>
        Create(new CapturingLogger<NpmEnrichmentSourceDiscoverer>());

    private static (NpmEnrichmentSourceDiscoverer Discoverer, FakeHttpMessageHandler Handler) Create(
        CapturingLogger<NpmEnrichmentSourceDiscoverer> logger)
    {
        var handler = new FakeHttpMessageHandler();
        var client = new HttpClient(handler);
        var discoverer = new NpmEnrichmentSourceDiscoverer(client, logger);
        return (discoverer, handler);
    }

    private const string PrivateRegistryUrl = "https://npm.corp.example/";

    [Test]
    public async Task DiscoverAsync_PrivateRegistry_SendsTheCredentialWithThePackumentRead()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("npm.corp.example/internal-lib", PackumentWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync(
            "internal-lib", PrivateRegistryUrl, new AuthCredential("feed-token", CredentialScheme.BearerToken),
            CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.SentRequests.Single().Headers.Authorization?.Parameter).IsEqualTo("feed-token");
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task DiscoverAsync_PrivateRegistryReadWithoutACredential_IsNotAWarning(HttpStatusCode status)
    {
        var logger = new CapturingLogger<NpmEnrichmentSourceDiscoverer>();
        var (discoverer, handler) = Create(logger);
        handler.AddResponse("npm.corp.example/internal-lib", status, string.Empty);

        var result = await discoverer.DiscoverAsync(
            "internal-lib", PrivateRegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull().Because("discover reads a private registry anonymously on purpose; scan retries it with the credential");
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task ByEcosystem_NpmEcosystem_ReturnsTrue()
    {
        var (discoverer, _) = Create();
        await Assert.That(new[] { discoverer }.ByEcosystem().ContainsKey("npm")).IsTrue();
    }

    [Test]
    public async Task ByEcosystem_NuGetEcosystem_ReturnsFalse()
    {
        var (discoverer, _) = Create();
        await Assert.That(new[] { discoverer }.ByEcosystem().ContainsKey("nuget")).IsFalse();
    }

    [Test]
    [Arguments("npm")]
    [Arguments("NPM")]
    [Arguments("Npm")]
    public async Task ByEcosystem_CaseInsensitiveNpmEcosystem_ReturnsTrue(string ecosystem)
    {
        var (discoverer, _) = Create();
        await Assert.That(new[] { discoverer }.ByEcosystem().ContainsKey(ecosystem)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithRepositoryUrl_EmitsRepositoryCandidate()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", PackumentWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl && c.Kind == UrlKind.Repository)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_RepositoryUrlWithGitSuffix_EmittedVerbatim()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", PackumentWithRepository("https://github.com/owner/repo.git"));

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates[0].Url).IsEqualTo("https://github.com/owner/repo.git");
    }

    private static string PackumentWithDirectory(string repositoryUrl, string directory) => $$"""
        {
          "name": "@changesets/cli",
          "repository": {
            "type": "git",
            "url": "{{repositoryUrl}}",
            "directory": "{{directory}}"
          }
        }
        """;

    [Test]
    public async Task DiscoverAsync_RepositoryWithADirectory_EmitsTheFolderAsATreeUrl()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("cli", PackumentWithDirectory("git+https://github.com/changesets/changesets.git", "packages/cli"));

        var result = await discoverer.DiscoverAsync("@changesets/cli", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates).IsEquivalentTo(
            [new UrlCandidate("https://github.com/changesets/changesets/tree/HEAD/packages/cli", UrlKind.Repository)]);
    }

    [Test]
    [Arguments("../other")]
    [Arguments("packages/../../other")]
    [Arguments("/packages/cli")]
    [Arguments("packages%2F..%2Fother")]
    [Arguments("")]
    public async Task DiscoverAsync_DirectoryThatLeavesTheRepository_EmitsTheRepositoryUrl(string directory)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("cli", PackumentWithDirectory("git+https://github.com/changesets/changesets.git", directory));

        var result = await discoverer.DiscoverAsync("@changesets/cli", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Url).IsEqualTo("git+https://github.com/changesets/changesets.git");
    }

    [Test]
    [Arguments("https://github.com/open-telemetry/opentelemetry-js/tree/main/api")]
    [Arguments("https://github.com/Open-Telemetry/OpenTelemetry-JS/tree/v1.x/api#readme")]
    [Arguments("https://github.com/open-telemetry/opentelemetry-js/tree/main/api/")]
    public async Task DiscoverAsync_NoDirectoryAndAHomepageInTheRepositorysFolder_EmitsTheFolderAsATreeUrl(string homepage)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithBoth("git+https://github.com/open-telemetry/opentelemetry-js.git", homepage));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0]).IsEqualTo(
            new UrlCandidate("https://github.com/open-telemetry/opentelemetry-js/tree/HEAD/api", UrlKind.Repository));
    }

    [Test]
    [Arguments("https://github.com/someone-else/opentelemetry-js/tree/main/api")]
    [Arguments("https://github.com/open-telemetry/opentelemetry-js#readme")]
    [Arguments("https://github.com/open-telemetry/opentelemetry-js/blob/main/api/README.md")]
    [Arguments("https://github.com/open-telemetry/opentelemetry-js/tree/main")]
    [Arguments("https://opentelemetry.io/tree/main/api")]
    public async Task DiscoverAsync_HomepageNamesNoFolderOfTheRepository_EmitsTheRepositoryUrl(string homepage)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("api", PackumentWithBoth("git+https://github.com/open-telemetry/opentelemetry-js.git", homepage));

        var result = await discoverer.DiscoverAsync("@opentelemetry/api", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Url).IsEqualTo("git+https://github.com/open-telemetry/opentelemetry-js.git");
    }

    [Test]
    public async Task DiscoverAsync_DirectoryAndAHomepageFolder_TheDirectoryWins()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("cli", """
            {
              "repository": { "url": "git+https://github.com/changesets/changesets.git", "directory": "packages/cli" },
              "homepage": "https://github.com/changesets/changesets/tree/main/packages/other"
            }
            """);

        var result = await discoverer.DiscoverAsync("@changesets/cli", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Url).IsEqualTo("https://github.com/changesets/changesets/tree/HEAD/packages/cli");
    }

    [Test]
    public async Task DiscoverAsync_NonGitHubRepositoryWithADirectory_EmitsTheRepositoryUrl()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("cli", PackumentWithDirectory("https://gitlab.com/owner/repo", "packages/cli"));

        var result = await discoverer.DiscoverAsync("@changesets/cli", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates[0].Url).IsEqualTo("https://gitlab.com/owner/repo");
    }

    [Test]
    public async Task DiscoverAsync_PackageWithHomepageOnly_EmitsHomepageCandidate()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", PackumentWithHomepage(GitHubUrl));

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl && c.Kind == UrlKind.Homepage)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithBothUrls_EmitsRepositoryAndHomepageCandidates()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash",
            PackumentWithBoth("https://github.com/owner/repo-from-repository", "https://lodash.com"));

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://github.com/owner/repo-from-repository" && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == "https://lodash.com" && c.Kind == UrlKind.Homepage)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithNonGitHubUrls_EmitsCandidatesVerbatim()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", PackumentWithBoth("https://gitlab.com/owner/repo", "https://lodash.com"));

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://gitlab.com/owner/repo" && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == "https://lodash.com" && c.Kind == UrlKind.Homepage)).IsTrue();
    }

    [Test]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    public async Task DiscoverAsync_RegistryFails_Throws(HttpStatusCode status)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("registry.npmjs.org/lodash", status, string.Empty);

        await Assert.That(async () => await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task DiscoverAsync_PrivateRegistryRefusesTheCredential_Throws(HttpStatusCode status)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("npm.corp.example/internal-lib", status, string.Empty);
        var credential = new AuthCredential("expired-token", CredentialScheme.BearerToken);

        await Assert.That(async () => await discoverer.DiscoverAsync("internal-lib", PrivateRegistryUrl, credential, CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    public async Task DiscoverAsync_RegistryUnreachable_Throws()
    {
        var (discoverer, handler) = Create();
        handler.ThrowFor("registry.npmjs.org/lodash", new HttpRequestException("connection refused"));

        await Assert.That(async () => await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>();
    }

    [Test]
    public async Task DiscoverAsync_UnreadablePackument_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("registry.npmjs.org/lodash", "not json");

        await Assert.That(async () => await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None))
            .Throws<JsonException>();
    }

    [Test]
    public async Task DiscoverAsync_PackageNotFound_ReturnsNull()
    {
        var (discoverer, _) = Create();

        var result = await discoverer.DiscoverAsync("nonexistent-package", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_ScopedPackageName_EncodesSlashAndKeepsLeadingAt()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("@angular%2Fcore", PackumentWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync("@angular/core", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull().Because("losing the leading '@' would still pass a Contains('%2F') check");
        await Assert.That(handler.SentRequests.Single().RequestUri!.AbsoluteUri)
            .IsEqualTo("https://registry.npmjs.org/@angular%2Fcore");
    }

    [Test]
    public async Task DiscoverAsync_TraversalPackageName_RequestStaysUnderRegistryPath()
    {
        var (discoverer, handler) = Create();

        await discoverer.DiscoverAsync("../../etc/passwd", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.SentRequests.Single().RequestUri!.AbsoluteUri)
            .IsEqualTo("https://registry.npmjs.org/..%2F..%2Fetc%2Fpasswd");
    }

    [Test]
    [Arguments("pkg?x=1", "https://registry.npmjs.org/pkg%3Fx%3D1")]
    [Arguments("pkg#frag", "https://registry.npmjs.org/pkg%23frag")]
    public async Task DiscoverAsync_PackageNameWithUrlDelimiter_KeepsItInThePathSegment(
        string packageId, string expectedUrl)
    {
        var (discoverer, handler) = Create();

        await discoverer.DiscoverAsync(packageId, RegistryUrl, AuthCredential.None, CancellationToken.None);

        var requested = handler.SentRequests.Single().RequestUri!;

        await Assert.That(requested.AbsoluteUri).IsEqualTo(expectedUrl);
        await Assert.That(requested.Query).IsEmpty();
        await Assert.That(requested.Fragment).IsEmpty();
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task DiscoverAsync_RelativeSegmentPackageName_SendsNoRequest(string packageId)
    {
        var (discoverer, handler) = Create();

        var result = await discoverer.DiscoverAsync(packageId, RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull().Because("'.' and '..' cannot be made safe by encoding, so no request is sent and there is no hint");
        await Assert.That(handler.SentRequests).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_WhenCancelled_PropagatesCancellationRatherThanReturningNull()
    {
        var (discoverer, _) = Create();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, cts.Token))
            .Throws<OperationCanceledException>();
    }

    private const string SourceRepository = """{ "type": "git", "url": "git+https://github.com/open-telemetry/opentelemetry-js.git" }""";
    private const string PreviousRepository = """{ "type": "git", "url": "git+https://github.com/open-telemetry/opentelemetry-js-api.git" }""";

    [Test]
    public async Task DiscoverAsync_RepositoryIsAString_ReadsItAsTheUrl()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", """{ "name": "lodash", "repository": "git+https://github.com/owner/repo.git" }""");

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates).IsEquivalentTo(
            [new UrlCandidate("git+https://github.com/owner/repo.git", UrlKind.Repository)]);
    }

    [Test]
    public async Task DiscoverAsync_RepositoryInGitHubShorthand_EmitsTheFullUrl()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", """{ "name": "lodash", "repository": "github:owner/repo" }""");

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates).IsEquivalentTo([new UrlCandidate(GitHubUrl, UrlKind.Repository)]);
    }

    [Test]
    [Arguments("""["https://lodash.com"]""")]
    [Arguments("""{ "url": "https://lodash.com" }""")]
    public async Task DiscoverAsync_HomepageIsNotAString_EmitsTheRepositoryAlone(string homepage)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", $$"""{ "name": "lodash", "repository": "{{GitHubUrl}}", "homepage": {{homepage}} }""");

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Candidates).IsEquivalentTo([new UrlCandidate(GitHubUrl, UrlKind.Repository)]);
    }
}
