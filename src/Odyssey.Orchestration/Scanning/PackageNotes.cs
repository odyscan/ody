using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Picks a version's notes that are about its package, when several packages share a repository.</summary>
internal static class PackageNotes
{
    /// <summary>
    /// <paramref name="notes"/>, in their order. Notes about the whole repository are left out when others are about
    /// the package alone, or the report would list other packages' changes. The first release of a major keeps both:
    /// a package's own changelog may leave out that a change is breaking.
    /// </summary>
    public static List<VersionEnrichment> Of(List<VersionEnrichment> notes, string version) =>
        !version.StartsMajor() && notes.Exists(n => n.Scope == NotesScope.PackageOnly)
            ? notes.FindAll(n => n.Scope != NotesScope.WholeRepository)
            : notes;
}
