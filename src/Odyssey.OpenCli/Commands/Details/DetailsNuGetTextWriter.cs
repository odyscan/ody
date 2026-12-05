using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Details;

/// <summary>Renders the <c>ody details nuget</c> result as a grid of field / value pairs.</summary>
internal static class DetailsNuGetTextWriter
{
    public static void Write(
        OutputContext context,
        string packageId,
        string registry,
        NuGetPackageDetailsResult details)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(registry);
        ArgumentNullException.ThrowIfNull(details);

        var console = context.CreateConsole();

        console.WriteLine($"NuGet details for '{packageId}' on {registry}");

        var grid = new Grid().AddColumn().AddColumn();
        grid.AddField(context, "Package", details.PackageId);
        grid.AddField(context, "Version", details.Version ?? "-");
        grid.AddField(context, "Description", details.Description ?? "-");
        grid.AddField(context, "Authors", FormatList(details.Authors));
        grid.AddField(context, "License", details.LicenseExpression ?? "-");
        grid.AddField(context, "Project URL", details.ProjectUrl ?? "-");
        grid.AddField(context, "Repository", details.RepositoryUrl ?? "-");
        grid.AddField(context, "Tags", FormatList(details.Tags));
        grid.AddField(context, "Target frameworks", FormatList(details.TargetFrameworks));

        console.Write(grid);
        context.Out.Flush();
    }

    private static string FormatList(IReadOnlyList<string> values) =>
        values.Count == 0 ? "-" : string.Join(", ", values);
}
