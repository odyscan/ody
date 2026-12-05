using System.Text.Json.Nodes;
using Odyssey.OpenCli.Output;
using Odyssey.Npm.Scanner;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>Writes the <c>ody details npm</c> result as JSON; <c>package</c> is null when not found.</summary>
internal static class DetailsNpmJsonWriter
{
    public static void Write(
        TextWriter output,
        string packageId,
        string registry,
        NpmPackageDetailsResult? details,
        bool pretty)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(registry);

        JsonNode? packageNode = details is null
            ? null
            : new JsonObject
            {
                ["packageId"] = details.PackageId,
                ["scope"] = details.Scope,
                ["description"] = details.Description,
                ["version"] = details.Version,
                ["license"] = details.License,
                ["keywords"] = details.Keywords.ToJsonArray(),
                ["author"] = details.Author,
                ["homepageUrl"] = details.HomepageUrl,
                ["repositoryUrl"] = details.RepositoryUrl,
                ["repositoryType"] = details.RepositoryType,
                ["npmUrl"] = details.NpmUrl,
                ["engines"] = ToEnginesNode(details.Engines),
            };

        var root = new JsonObject
        {
            ["command"] = DetailsNpmCommandHandler.CommandLabel,
            ["packageId"] = packageId,
            ["registry"] = registry,
            ["package"] = packageNode,
            ["summary"] = new JsonObject { ["found"] = details is not null },
        };

        output.WriteLine(root.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }

    private static JsonNode? ToEnginesNode(IReadOnlyDictionary<string, string>? engines)
    {
        if (engines is null)
        {
            return null;
        }

        var node = new JsonObject();
        foreach (var pair in engines)
        {
            node[pair.Key] = pair.Value;
        }
        return node;
    }
}
