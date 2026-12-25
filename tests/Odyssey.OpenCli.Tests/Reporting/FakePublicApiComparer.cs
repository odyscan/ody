using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>Answers every NuGet upgrade with <see cref="Found"/>, and records what it was asked.</summary>
internal sealed class FakePublicApiComparer : IPublicApiComparer
{
    public string Ecosystem => "nuget";

    /// <summary>The answer; null means the download fails.</summary>
    public PublicApiComparison? Found { get; set; } = PublicApiComparison.None;

    public List<(string From, string To)> Asked { get; } = [];

    public Task<PublicApiComparison?> CompareAsync(
        SourceDescriptor registrySource, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        Asked.Add((fromVersion, toVersion));
        return Found is null
            ? Task.FromException<PublicApiComparison?>(new HttpRequestException("the feed is down"))
            : Task.FromResult<PublicApiComparison?>(Found);
    }
}
