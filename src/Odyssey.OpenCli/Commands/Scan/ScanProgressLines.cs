using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The progress lines <c>ody scan</c> writes to stderr as it runs. Tools read them line by line, so their shapes
/// are a contract. Each line is flushed, so a reader sees it while the scan runs. On a terminal the passing ones
/// share one <see cref="StatusLineWriter"/> line instead.
/// </summary>
internal static class ScanProgressLines
{
    private const string Prefix = $"ody {ScanCommand.Name}: ";

    public static void FindingSources(TextWriter error, int ended, int total) =>
        Passing(error, $"finding changelog sources [{ended}/{total}]");

    public static void SourceLookupsFailed(TextWriter error, int failed)
    {
        var head = $"could not look up changelog sources for {failed} {(failed == 1 ? "package" : "packages")}";
        Write(error, $"{error.Inked(head, Ink.Warning)}; the next scan tries again");
    }

    public static void SourceLookupsRateLimited(TextWriter error, string host)
    {
        var head = $"{host.WithoutControlCharacters()} rate-limited the changelog source lookups";
        Write(error, $"{error.Inked(head, Ink.Warning)}; the next scan looks up the packages it held back");
    }

    public static void CheckingAdvisories(TextWriter error) => Passing(error, "checking advisories");

    public static void Integration(TextWriter error, int number, int total, InventoryEntry entry)
    {
        var ecosystem = entry.Ecosystem.WithoutControlCharacters();
        var identifier = entry.Identifier.WithoutControlCharacters();
        Passing(error, $"[{number}/{total}] {ecosystem} {identifier}");
    }

    public static void CheckingTransitive(TextWriter error) => Passing(error, "checking transitive packages");

    /// <summary>Erases the terminal's status line, before the summary goes to stdout.</summary>
    public static void ClearStatus(TextWriter error) => (error as StatusLineWriter)?.Clear();

    public static void Done(TextWriter error, int integrations, int reports, int failed) =>
        Write(error, $"{error.Inked("done", Ink.Good)}, {integrations} integrations, {reports} reports, {failed} failed");

    private static void Passing(TextWriter error, string line)
    {
        if (error is StatusLineWriter terminal)
        {
            terminal.Status(Prefix + line);
        }
        else
        {
            Write(error, line);
        }
    }

    private static void Write(TextWriter error, string line)
    {
        error.WriteLine(Prefix + line);
        error.Flush();
    }
}
