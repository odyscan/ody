using System.Text.Json.Nodes;
using Odyssey.OpenCli.Output;
using Odyssey.Npm.Scanner;

namespace Odyssey.OpenCli.Commands.Search;

/// <summary>Writes the <c>ody search npm</c> result as one JSON object.</summary>
internal static class SearchNpmJsonWriter
{
    public static void Write(
        TextWriter output,
        string query,
        string registry,
        IReadOnlyList<NpmPackageSearchResult> results,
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
                ["scope"] = result.Scope,
                ["description"] = result.Description,
                ["version"] = result.Version,
                ["keywords"] = result.Keywords.ToJsonArray(),
                ["author"] = result.Author,
                ["npmUrl"] = result.NpmUrl,
                ["homepageUrl"] = result.HomepageUrl,
                ["repositoryUrl"] = result.RepositoryUrl,
            });
        }

        var root = new JsonObject
        {
            ["command"] = SearchNpmCommandHandler.CommandLabel,
            ["query"] = query,
            ["registry"] = registry,
            ["results"] = items,
            ["summary"] = new JsonObject { ["total"] = results.Count },
        };

        output.WriteLine(root.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }
}
