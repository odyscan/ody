using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>Renders the <c>ody details npm</c> result as a grid of field / value pairs.</summary>
internal static class DetailsNpmTextWriter
{
    public static void Write(
        OutputContext context,
        string packageId,
        string registry,
        NpmPackageDetailsResult details)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(registry);
        ArgumentNullException.ThrowIfNull(details);

        var console = context.CreateConsole();

        console.WriteLine($"npm details for '{packageId}' on {registry}");

        var grid = new Grid().AddColumn().AddColumn();
        grid.AddField(context, "Package", details.PackageId);
        grid.AddField(context, "Scope", details.Scope ?? "-");
        grid.AddField(context, "Version", details.Version ?? "-");
        grid.AddField(context, "Description", details.Description ?? "-");
        grid.AddField(context, "License", details.License ?? "-");
        grid.AddField(context, "Author", details.Author ?? "-");
        grid.AddField(context, "Homepage", details.HomepageUrl ?? "-");
        grid.AddField(context, "Repository", details.RepositoryUrl ?? "-");
        grid.AddField(context, "npm URL", details.NpmUrl ?? "-");
        grid.AddField(context, "Keywords", FormatList(details.Keywords));
        grid.AddField(context, "Engines", FormatEngines(details.Engines));

        console.Write(grid);
        context.Out.Flush();
    }

    private static string FormatList(IReadOnlyList<string> values) =>
        values.Count == 0 ? "-" : string.Join(", ", values);

    private static string FormatEngines(IReadOnlyDictionary<string, string>? engines)
    {
        if (engines is null || engines.Count == 0)
        {
            return "-";
        }
        return string.Join(", ", engines.Select(p => $"{p.Key} {p.Value}"));
    }
}
