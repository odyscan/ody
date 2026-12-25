using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The progress lines <c>ody scan</c> writes to stderr as it runs. Outside the shell tools read them, so their shapes
/// are a contract. Each line is flushed, so a reader sees it while the scan runs. On a terminal the passing ones
/// share one <see cref="StatusLineWriter"/> line instead.
/// </summary>
internal static class ScanProgressLines
{
    public static void FindingSources(OutputContext context, int ended, int total) =>
        Passing(context, $"finding changelog sources [{ended}/{total}]");

    public static void SourceLookupsFailed(OutputContext context, int failed)
    {
        var head = $"could not look up changelog sources for {failed} {(failed == 1 ? "package" : "packages")}";
        Write(context, $"{context.Error.Inked(head, Ink.Warning)}; the next scan tries again");
    }

    public static void SourceLookupsRateLimited(OutputContext context, string host)
    {
        var head = $"{host.WithoutControlCharacters()} rate-limited the changelog source lookups";
        Write(context, $"{context.Error.Inked(head, Ink.Warning)}; the next scan looks up the packages it held back");
    }

    public static void CheckingAdvisories(OutputContext context) => Passing(context, "checking advisories");

    public static void Integration(OutputContext context, int number, int total, InventoryEntry entry) =>
        Passing(context, IntegrationLine(number, total, entry));

    /// <summary>
    /// On a terminal, names an integration still running after another ended. Elsewhere its line is already written.
    /// </summary>
    public static void StillRunning(OutputContext context, int started, int total, InventoryEntry entry)
    {
        if (context.Error is StatusLineWriter)
        {
            Passing(context, IntegrationLine(started, total, entry));
        }
    }

    public static void IntegrationFailed(OutputContext context, InventoryEntry entry, string message)
    {
        var package = $"{entry.Ecosystem}/{entry.Identifier}".WithoutControlCharacters();
        context.Error.WriteLine($"{context.StderrInvocation(ScanCommand.Name)}: {context.Error.Inked(package, Ink.Warning)}: {message}");
    }

    private static string IntegrationLine(int number, int total, InventoryEntry entry) =>
        $"[{number}/{total}] {entry.Ecosystem.WithoutControlCharacters()} {entry.Identifier.WithoutControlCharacters()}";

    public static void CheckingTransitive(OutputContext context) => Passing(context, "checking transitive packages");

    /// <summary>Erases the terminal's status line, before the summary goes to stdout.</summary>
    public static void ClearStatus(OutputContext context) => (context.Error as StatusLineWriter)?.Clear();

    public static void Done(OutputContext context, int integrations, int reports, int failed) =>
        Write(context, $"{context.Error.Inked("done", Ink.Good)}, {integrations} integrations, {reports} reports, {failed} failed");

    private static void Passing(OutputContext context, string line)
    {
        if (context.Error is StatusLineWriter terminal)
        {
            terminal.Status(Prefixed(context, line));
        }
        else
        {
            Write(context, line);
        }
    }

    private static void Write(OutputContext context, string line)
    {
        context.Error.WriteLine(Prefixed(context, line));
        context.Error.Flush();
    }

    private static string Prefixed(OutputContext context, string line) => $"{context.StderrInvocation(ScanCommand.Name)}: {line}";
}
