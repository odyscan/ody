using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Orchestration.ReleasePages;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Enrichers.Tests;

internal static class GitHubChangelogEnricherSetup
{
    internal const string RepoUrl = "https://github.com/owner/repo";

    internal static SourceDescriptor MakeSource(
        ScanSourceType type = ScanSourceType.Changelog,
        string url = RepoUrl,
        AuthCredential? credential = null,
        string? packageId = null) =>
        new(type, url, credential ?? AuthCredential.None, packageId);

    internal static GitHubChangelogEnricher CreateEnricherWith(
        HttpMessageHandler handler,
        ILogger<GitHubChangelogEnricher>? logger = null,
        TimeProvider? timeProvider = null) =>
        CreateEnricherWith(new SingleClientHttpClientFactory(new HttpClient(handler)), logger, timeProvider ?? TimeProvider.System);

    private static GitHubChangelogEnricher CreateEnricherWith(
        IHttpClientFactory clients, ILogger<GitHubChangelogEnricher>? logger, TimeProvider timeProvider) =>
        new(clients,
            new ReleasePageReader(clients, NullLogger<ReleasePageReader>.Instance, timeProvider),
            logger ?? NullLogger<GitHubChangelogEnricher>.Instance,
            timeProvider);

    internal static (GitHubChangelogEnricher Enricher, FakeHttpMessageHandler Handler) CreateEnricher(
        TimeProvider? timeProvider = null)
    {
        var handler = new FakeHttpMessageHandler();
        return (CreateEnricherWith(handler, timeProvider: timeProvider), handler);
    }

    internal static (GitHubChangelogEnricher Enricher, FakeHttpMessageHandler Handler, CapturingLogger<GitHubChangelogEnricher> Logger)
        CreateEnricherWithLogger()
    {
        var handler = new FakeHttpMessageHandler();
        var logger = new CapturingLogger<GitHubChangelogEnricher>();
        return (CreateEnricherWith(handler, logger), handler, logger);
    }

    /// <summary>A fetched file with no version header in either dialect.</summary>
    internal const string HeaderlessChangelog =
        """
        # Changelog

        Release notes have moved to the GitHub releases page.
        """;

    /// <summary>
    /// FluentValidation's <c>Changelog.txt</c> shape: bare version lines, no Markdown heading anywhere.
    /// </summary>
    internal const string BareVersionChangelog =
        """
        12.0.0 - 5 May 2025
        Removes deprecated DI extensions
        Drops support for netstandard2.0

        11.11.0 - 16 Nov 2024
        Add additional overload of WithState
        """;

    internal const string ReadableChangelog =
        """
        # Changelog

        ## [1.0.0] - 2024-01-01
        - Initial release
        """;

    internal static string BuildChangelog(string version, string content) =>
        $"# Changelog\n\n## [{version}] - 2024-01-01\n{content}\n\n## [0.9.0] - 2023-01-01\n- Older change\n";
}
