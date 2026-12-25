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

    /// <summary>Awaited during each comparison, so a test can hold one while others wait.</summary>
    public Func<Task> OnCompare { get; set; } = () => Task.CompletedTask;

    public async Task<PublicApiComparison?> CompareAsync(
        SourceDescriptor registrySource, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        lock (Asked)
        {
            Asked.Add((fromVersion, toVersion));
        }

        await OnCompare();
        return Found ?? throw new HttpRequestException("the feed is down");
    }
}
