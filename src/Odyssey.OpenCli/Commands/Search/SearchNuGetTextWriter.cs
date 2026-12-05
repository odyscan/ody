using System.Globalization;
using Odyssey.NuGet.Scanner;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Commands.Search;

/// <summary>Renders the <c>ody search nuget</c> result as a table.</summary>
internal static class SearchNuGetTextWriter
{
    public static void Write(
        OutputContext context,
        string query,
        string registry,
        IReadOnlyList<NuGetPackageSearchResult> results)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(registry);
        ArgumentNullException.ThrowIfNull(results);

        var console = context.CreateConsole();

        console.WriteLine($"NuGet search for '{query}' on {registry}");

        if (results.Count == 0)
        {
            console.WriteLine("No packages matched the query.");
            context.Out.Flush();
            return;
        }

        var table = context.NewTable("Package", "Version", "Downloads", "Description");

        foreach (var result in results)
        {
            table.AddEscapedRow(
                result.PackageId,
                result.Version ?? "-",
                result.TotalDownloads.ToString("N0", CultureInfo.InvariantCulture),
                result.Description.ToDescriptionCell());
        }

        console.Write(table);
        console.WriteLine($"Total: {results.Count} package(s)");
        context.Out.Flush();
    }
}
