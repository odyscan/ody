using Odyssey.Abstractions.Scanner;

namespace Odyssey.Npm.Scanner;

/// <summary>Reads the <c>gitHead</c> npm records for a version published from a git checkout.</summary>
internal sealed class NpmCommitReader(NpmRegistryClient registry) : IPublishedCommitReader
{
    /// <inheritdoc/>
    public async Task<string?> ReadCommitAsync(
        SourceDescriptor registrySource, string version, CancellationToken cancellationToken) =>
        registrySource.PackageId is { } package
        && await registry.GetVersionMetadataAsync(registrySource.Url, package, version, registrySource.Credential, cancellationToken) is { } document
            ? document.GitHead
            : null;
}
