using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The progress lines <c>ody scan</c> writes to stderr as it runs. Tools read them line by line, so their shapes
/// are a contract. Each line is flushed, so a reader sees it while the scan runs.
/// </summary>
internal static class ScanProgressLines
{
    private const string Prefix = $"ody {ScanCommand.Name}: ";

    public static void FindingSources(TextWriter error, int ended, int total) =>
        Write(error, $"finding changelog sources [{ended}/{total}]");

    public static void SourceLookupsFailed(TextWriter error, int failed) =>
        Write(error, $"could not look up changelog sources for {failed} {(failed == 1 ? "package" : "packages")}; the next scan tries again");

    public static void CheckingAdvisories(TextWriter error) => Write(error, "checking advisories");

    public static void Integration(TextWriter error, int number, int total, InventoryEntry entry)
    {
        var ecosystem = entry.Ecosystem.WithoutControlCharacters();
        var identifier = entry.Identifier.WithoutControlCharacters();
        Write(error, $"[{number}/{total}] {ecosystem} {identifier}");
    }

    public static void CheckingTransitive(TextWriter error) => Write(error, "checking transitive packages");

    public static void Done(TextWriter error, int integrations, int reports, int failed) =>
        Write(error, $"done, {integrations} integrations, {reports} reports, {failed} failed");

    private static void Write(TextWriter error, string line)
    {
        error.WriteLine(Prefix + line);
        error.Flush();
    }
}
