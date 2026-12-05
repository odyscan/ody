using NuGet.Versioning;

namespace Odyssey.NuGet.Scanner;

internal sealed class NuGetPackageDetailsClient(NuGetRegistrationClient registration) : INuGetPackageDetailsClient
{
    /// <inheritdoc/>
    public async Task<NuGetPackageDetailsResult?> GetPackageDetailsAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        var entries = await registration.GetCatalogEntriesAsync(packageId, cancellationToken);

        var listed = entries
            .Where(NuGetRegistrationClient.IsListed)
            .Select(e => (Entry: e, Version: NuGetRegistrationClient.ParseVersion(e)))
            .Where(v => v.Version is not null)
            .ToList();
        if (listed.Count == 0)
            return null;

        var (latest, version) = LatestPreferringStable(listed);

        var (repositoryUrl, repositoryType) = DeriveRepositoryInfo(latest.ProjectUrl);

        return new NuGetPackageDetailsResult(
            PackageId: latest.Id,
            Description: latest.Description,
            Version: version!.ToNormalizedString(),
            Authors: NuGetSearchClient.SplitTrimmed(latest.Authors, ','),
            IconUrl: latest.IconUrl,
            ProjectUrl: latest.ProjectUrl,
            RepositoryUrl: repositoryUrl,
            RepositoryType: repositoryType,
            LicenseExpression: string.IsNullOrWhiteSpace(latest.LicenseExpression) ? null : latest.LicenseExpression,
            Tags: NuGetSearchClient.SplitTrimmed(latest.Tags, ' '),
            TargetFrameworks: [.. (latest.DependencyGroups ?? [])
                .Select(NuGetRegistrationClient.TargetFrameworkOf)
                .Where(tfm => !string.IsNullOrEmpty(tfm) && tfm != NuGetRegistrationClient.AnyFramework)
                .Distinct()]);
    }

    private static (RegistrationCatalogEntry Entry, NuGetVersion? Version) LatestPreferringStable(
        IEnumerable<(RegistrationCatalogEntry Entry, NuGetVersion? Version)> versions) =>
        versions
            .OrderByDescending(v => !v.Version!.IsPrerelease)
            .ThenByDescending(v => v.Version)
            .First();

    private static (string? Url, string? Type) DeriveRepositoryInfo(string? projectUrl)
    {
        if (projectUrl is null)
            return (null, null);

        if (projectUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) ||
            projectUrl.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            return (projectUrl, "git");
        }

        return (null, null);
    }
}
