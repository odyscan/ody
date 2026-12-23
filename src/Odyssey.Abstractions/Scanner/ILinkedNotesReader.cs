namespace Odyssey.Abstractions.Scanner;

/// <summary>Reads a version's notes from the web page that a package's release notes link to.</summary>
public interface ILinkedNotesReader
{
    /// <summary>
    /// What the page linked by <paramref name="notes"/> says about <paramref name="version"/>, below what the notes say
    /// themselves. Null when there is no such page, it has nothing for the version, or it could not be read.
    /// </summary>
    Task<LinkedNotes?> ReadAsync(string notes, string version, CancellationToken cancellationToken);
}
