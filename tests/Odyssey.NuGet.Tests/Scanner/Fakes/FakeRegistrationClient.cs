namespace Odyssey.NuGet.Scanner.Tests.Fakes;

internal sealed class FakeRegistrationClient(IReadOnlyList<NuGetVersionMetadata> data)
    : INuGetRegistrationClient
{
    public string? LastPackageId { get; private set; }

    public Task<IReadOnlyList<NuGetVersionMetadata>> GetAllVersionsAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        LastPackageId = packageId;
        return Task.FromResult(data);
    }

    public Task<NuGetVersionMetadata?> GetVersionAsync(
        string packageId,
        string version,
        CancellationToken cancellationToken)
    {
        LastPackageId = packageId;
        return Task.FromResult(data.FirstOrDefault(v =>
            string.Equals(v.Version, version, StringComparison.OrdinalIgnoreCase)));
    }
}
