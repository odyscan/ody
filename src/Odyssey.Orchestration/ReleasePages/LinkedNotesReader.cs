using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.ReleasePages;

/// <inheritdoc/>
internal sealed class LinkedNotesReader(ReleasePageReader pages) : ILinkedNotesReader
{
    /// <summary>Notes that are a link and nothing else need no word that says it leads to notes.</summary>
    public async Task<LinkedNotes?> ReadAsync(string notes, string version, CancellationToken cancellationToken)
    {
        if ((ReleasePageLink.Readable(notes) ?? ReleasePageLink.Of(notes)) is not { } link)
            return null;

        if ((await pages.ReadAsync(link, cancellationToken)).Page is not { } page || TextAbout(version, page) is not { } text)
            return null;

        return new LinkedNotes(
            ReleasePageLink.SaysMoreThanWhereToLook(notes) ? $"{notes}\n\n{text}" : text,
            link.AbsoluteUri.ToCredentialSafeUrl());
    }

    private static string? TextAbout(string version, ReleasePage page) =>
        page.SectionOf(version) ?? (page.IsArticleOnlyAbout(version) ? page.Text : null);
}
