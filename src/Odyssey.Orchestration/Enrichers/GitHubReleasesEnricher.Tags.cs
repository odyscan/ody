using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Enrichers;

internal sealed partial class GitHubReleasesEnricher
{
    /// <summary>A repository's tags are up to a few megabytes, so fewer are held than release pages.</summary>
    private const int MaxTagCacheEntries = 20;

    private const string TagRefPrefix = " refs/tags/";

    /// <summary>Git's protocol v2 request for the refs under <c>refs/tags/</c>, each line led by its length in hex.</summary>
    private const string ListTagsCommand = "0014command=ls-refs\n0001001aref-prefix refs/tags/\n0000";

    /// <summary>The empty line, by its length, that ends git's answer.</summary>
    private const string EndOfAnswer = "0000";

    /// <summary>A null value is a repository that is missing, private or blocked.</summary>
    private readonly ExpiringCache<(string Owner, string Repo), ReleaseList?> _tagCache =
        new("GitHub tag-list", CacheDuration, MaxTagCacheEntries, logger, timeProvider);

    /// <summary>Repositories whose tag list could not be read, so that each version does not ask again.</summary>
    private readonly ExpiringCache<(string Owner, string Repo), bool> _unreadableTagLists =
        new("GitHub unreadable-tag-list", CacheDuration, MaxCacheEntries, logger, timeProvider);

    /// <summary>
    /// The tag <paramref name="version"/> was built from, or null. A package released under other version numbers, as
    /// in AWS SDK for .NET releases, has the tag of the release that names its version: a bare tag is not its own.
    /// </summary>
    internal async Task<string?> FindTagAsync(SourceDescriptor source, string version, CancellationToken cancellationToken)
    {
        if (GitHubRepo.Parse(source.Url) is not { } repo)
            return null;

        var normalizedVersion = version.TrimVersionPrefix();
        var packageNames = PackageNames(source.PackageId);
        if (await GetKnownTagsAsync(source, repo, cancellationToken) is not { } tags)
            return null;

        if (MatchByPrefix(tags, normalizedVersion, packageNames) is { } own)
            return own.TagName;

        var releases = await GetNewestReleasesAsync(source, repo, cancellationToken);
        return releases is not null && SharesReleases(releases, packageNames)
            ? (await FindSharedReleaseAsync(repo, source.Credential, releases, normalizedVersion, packageNames, cancellationToken))?.TagName
            : MatchBare(tags, normalizedVersion)?.TagName;
    }

    /// <summary>
    /// The tag that names a <c>0.x</c> version without its zero, such as <c>r186</c> for <c>0.186.0</c>, or null. A
    /// guess, for when <see cref="FindTagAsync"/> and the registry's recorded commit give nothing.
    /// </summary>
    internal async Task<string?> FindTagWithoutZeroAsync(SourceDescriptor source, string version, CancellationToken cancellationToken)
    {
        var normalizedVersion = version.TrimVersionPrefix();
        return normalizedVersion.StartsWith("0.", StringComparison.Ordinal)
            && GitHubRepo.Parse(source.Url) is { } repo
            && await GetKnownTagsAsync(source, repo, cancellationToken) is { } tags
                ? MatchDroppedMajor(tags, normalizedVersion)?.TagName
                : null;
    }

    /// <summary>
    /// Those of <paramref name="tags"/> the repository has, since a release cannot be at any other and each lookup
    /// spends API quota. All of them when its tag list cannot be read.
    /// </summary>
    private async Task<IEnumerable<string>> ExistingAsync(
        GitHubRepo repo, IEnumerable<string> tags, CancellationToken cancellationToken)
    {
        var key = (repo.Owner.ToLowerInvariant(), repo.Name.ToLowerInvariant());
        if (_unreadableTagLists.TryGet(key, out _))
            return tags;

        try
        {
            return await GetTagsAsync(repo, cancellationToken) is { } list ? tags.Where(list.TagNames.Contains) : tags;
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogDebug(ex, "The tag list of {Repository} could not be read; looking up every tag instead", repo.FullName);
            _unreadableTagLists.Set(key, true);
            return tags;
        }
    }

    /// <summary>The repository's tags; for a private one, those of its newest releases, which the credential can read.</summary>
    private async Task<ReleaseList?> GetKnownTagsAsync(SourceDescriptor source, GitHubRepo repo, CancellationToken cancellationToken) =>
        await GetTagsAsync(repo, cancellationToken) ?? await GetNewestReleasesAsync(source, repo, cancellationToken);

    private async Task<ReleaseList?> GetNewestReleasesAsync(SourceDescriptor source, GitHubRepo repo, CancellationToken cancellationToken) =>
        source.Type == ScanSourceType.GitHubReleases
            ? await GetReleasePageAsync(repo.Owner, repo.Name, source.Credential, 1, cancellationToken)
            : null;

    /// <summary>
    /// The tag that names the version without its first number. With no date to check it by, it counts only when no tag
    /// of the repository has as many numbers as the version, and never after a prefix that may name another package.
    /// </summary>
    private static GitHubRelease? MatchDroppedMajor(ReleaseList tags, string version)
    {
        var numberCount = version.AsSpan().NumberCount();
        if (numberCount < 2 || Array.Exists(tags.Published, tag => WithoutTextPrefix(tag.TagName).NumberCount() >= numberCount))
            return null;

        var withoutMajor = version[(version.IndexOf('.') + 1)..];
        return ExactThenPadded(padded => Array.Find(tags.Published, tag =>
            tag.TagName.AsSpan().IndexOfAny(TagSeparators) < 0 && DropsMajor(tag.TagName, withoutMajor, numberCount, padded)));
    }

    /// <summary>Whether a release names the package at a version that is not the release's own.</summary>
    private static bool SharesReleases(ReleaseList releases, string[] packageNames) =>
        Array.Exists(releases.Parts, part =>
            packageNames.Contains(part.Entry.Name, StringComparer.OrdinalIgnoreCase)
            && !IsTagOf(part.Release.TagName, part.Entry.Version));

    /// <summary>
    /// The release that names the version, on any page up to <see cref="MaxPages"/>, since the version's publish date is
    /// not known. A page that fails throws: the release may be on it.
    /// </summary>
    private async Task<GitHubRelease?> FindSharedReleaseAsync(
        GitHubRepo repo, AuthCredential credential, ReleaseList firstPage, string version, string[] packageNames,
        CancellationToken cancellationToken)
    {
        ReleaseList? page = firstPage;
        for (var next = 2; page is not null; next++)
        {
            if (MatchPart(page.Parts, version, packageNames) is { } shared)
                return shared;

            page = page.HasMore && next <= MaxPages
                ? await GetReleasePageAsync(repo.Owner, repo.Name, credential, next, cancellationToken)
                : null;
        }

        return null;
    }

    /// <summary>
    /// Every tag of the repository, as releases without notes, or null when it cannot be read anonymously. Asked over git's
    /// own protocol: one request, no API quota. Sent without a credential, since a refused one would hide a public repository.
    /// </summary>
    private async Task<ReleaseList?> GetTagsAsync(GitHubRepo repo, CancellationToken cancellationToken) =>
        await _tagCache.GetOrAddAsync(
            (repo.Owner.ToLowerInvariant(), repo.Name.ToLowerInvariant()),
            async token => (await FetchTagsAsync(repo, token), true),
            cancellationToken);

    private async Task<ReleaseList?> FetchTagsAsync(GitHubRepo repo, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{repo.Url}.git/git-upload-pack");
        request.Headers.Add("Git-Protocol", "version=2");
        request.Content = new StringContent(
            ListTagsCommand, Encoding.ASCII, new MediaTypeHeaderValue("application/x-git-upload-pack-request"));

        using var response = await httpClientFactory.CreateClient(HttpClientName)
            .SendOrThrowOnWireFailureAsync(request, $"GitHub tag list for {repo.FullName}", cancellationToken);
        response.ThrowIfTransient(AuthCredential.None, logger, $"the tag list of {repo.FullName}", timeProvider);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized
            or HttpStatusCode.Forbidden or HttpStatusCode.UnavailableForLegalReasons)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var refs = await response.Content.ReadAsStringAsync(cancellationToken);
        if (refs[(refs.LastIndexOf('\n') + 1)..] != EndOfAnswer)
            throw new InvalidDataException($"The tag list of {repo.FullName} was cut short.");

        return ToReleaseList([.. TagsIn(refs).Select(tag => new GitHubRelease { TagName = tag })], page: 0);
    }

    /// <summary>The tags in git's answer, one <c>{length}{commit} refs/tags/{tag}</c> line each.</summary>
    private static IEnumerable<string> TagsIn(string refs) =>
        refs.Split('\n')
            .Select(line => (Line: line, Start: line.IndexOf(TagRefPrefix, StringComparison.Ordinal)))
            .Where(found => found.Start >= 0)
            .Select(found => found.Line[(found.Start + TagRefPrefix.Length)..]);
}
