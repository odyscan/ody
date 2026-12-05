using System.Text.Json.Nodes;
using Odyssey.OpenCli.Output;
using Odyssey.NuGet.Scanner;

namespace Odyssey.OpenCli.Commands.Search;

/// <summary>Writes the <c>ody search nuget</c> result as one JSON object.</summary>
internal static class SearchNuGetJsonWriter
{
    public static void Write(
        TextWriter output,
        string query,
        string registry,
        IReadOnlyList<NuGetPackageSearchResult> results,
        bool pretty)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(registry);
        ArgumentNullException.ThrowIfNull(results);

        var items = new JsonArray();
        foreach (var result in results)
        {
            items.Add(new JsonObject
            {
                ["packageId"] = result.PackageId,
                ["description"] = result.Description,
                ["version"] = result.Version,
                ["totalDownloads"] = result.TotalDownloads,
                ["authors"] = result.Authors.ToJsonArray(),
                ["iconUrl"] = result.IconUrl,
                ["projectUrl"] = result.ProjectUrl,
                ["tags"] = result.Tags.ToJsonArray(),
            });
        }

        var root = new JsonObject
        {
            ["command"] = SearchNuGetCommandHandler.CommandLabel,
            ["query"] = query,
            ["registry"] = registry,
            ["results"] = items,
            ["summary"] = new JsonObject { ["total"] = results.Count },
        };

        output.WriteLine(root.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }
}
