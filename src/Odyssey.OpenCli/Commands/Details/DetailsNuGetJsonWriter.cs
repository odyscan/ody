using System.Text.Json.Nodes;
using Odyssey.OpenCli.Output;
using Odyssey.NuGet.Scanner;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>Writes the <c>ody details nuget</c> result as JSON; <c>package</c> is null when not found.</summary>
internal static class DetailsNuGetJsonWriter
{
    public static void Write(
        TextWriter output,
        string packageId,
        string registry,
        NuGetPackageDetailsResult? details,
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
                ["description"] = details.Description,
                ["version"] = details.Version,
                ["authors"] = details.Authors.ToJsonArray(),
                ["iconUrl"] = details.IconUrl,
                ["projectUrl"] = details.ProjectUrl,
                ["repositoryUrl"] = details.RepositoryUrl,
                ["repositoryType"] = details.RepositoryType,
                ["licenseExpression"] = details.LicenseExpression,
                ["tags"] = details.Tags.ToJsonArray(),
                ["targetFrameworks"] = details.TargetFrameworks.ToJsonArray(),
            };

        var root = new JsonObject
        {
            ["command"] = DetailsNuGetCommandHandler.CommandLabel,
            ["packageId"] = packageId,
            ["registry"] = registry,
            ["package"] = packageNode,
            ["summary"] = new JsonObject { ["found"] = details is not null },
        };

        output.WriteLine(root.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }
}
