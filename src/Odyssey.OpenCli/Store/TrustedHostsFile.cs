using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.OpenCli.Store;

/// <summary>Reads and edits <c>~/.ody/trusted-hosts</c>, the list of hosts the user trusts with credentials.</summary>
/// <remarks>
/// The file is hand-edited, so an edit touches only its own line and keeps comments, order and line endings.
/// Entries are compared by canonical host plus the cleartext grant, since <c>host</c> and <c>http://host</c>
/// are different permissions. An entry the grammar refuses is never written.
/// </remarks>
internal sealed class TrustedHostsFile(ILogger logger, string? homeDirectory = null)
{
    /// <summary>The resolved file path, empty when there is no home directory to resolve against.</summary>
    public string FilePath { get; } = CredentialHostAllowlistSource.ResolvePath(homeDirectory);

    /// <summary>
    /// The home directory this instance resolves against, or <see langword="null"/> for the process default.
    /// Empty means "there is no home", so it is not the same as null.
    /// </summary>
    public string? HomeDirectory { get; } = homeDirectory;

    /// <summary>The entries the file holds, in file order, without comments or blank lines.</summary>
    public IReadOnlyList<string> Entries => [.. ReadLines().Select(line => line.Trim()).Where(IsEntry)];

    /// <summary>
    /// Whether the file now lets <paramref name="entry"/>'s host receive a credential over cleartext. Read
    /// from the file, not the typed entry: adding a bare host over an <c>http://</c> line leaves cleartext on.
    /// </summary>
    public bool PermitsCleartext(string entry) =>
        CredentialHostAllowlist.TryParseEntry(entry, out var key, out _)
        && Entries.Any(line =>
            CredentialHostAllowlist.TryParseEntry(line, out var existingKey, out var cleartext)
            && existingKey == key
            && cleartext);

    /// <summary>
    /// Appends <paramref name="entry"/> unless the grammar refuses it or the same permission is already
    /// granted. A host listed bare and re-added as <c>http://host</c> is an upgrade, not a duplicate.
    /// </summary>
    public TrustedHostsOutcome Add(string entry)
    {
        var writtenEntry = entry.Trim();

        if (!CredentialHostAllowlist.TryParseEntry(writtenEntry, out var key, out var permitsCleartext))
        {
            return TrustedHostsOutcome.Invalid;
        }

        if (FilePath.Length == 0)
        {
            return TrustedHostsOutcome.NoHomeDirectory;
        }

        return Edit(text =>
        {
            if (Lines(text).Any(line => Grants(line.Trim(), key, permitsCleartext)))
            {
                return null;
            }

            var newLine = DetectNewLine(text);
            var terminated = text.Length == 0 || text[^1] is '\n' or '\r' ? text : text + newLine;
            return terminated + writtenEntry + newLine;
        }, TrustedHostsOutcome.Added, TrustedHostsOutcome.AlreadyPresent, writtenEntry);
    }

    /// <summary>Drops every line naming the same canonical host as <paramref name="entry"/>.</summary>
    public TrustedHostsOutcome Remove(string entry)
    {
        entry = entry.Trim();

        if (!CredentialHostAllowlist.TryParseEntry(entry, out var key, out _))
        {
            return TrustedHostsOutcome.Invalid;
        }

        if (FilePath.Length == 0)
        {
            return TrustedHostsOutcome.NoHomeDirectory;
        }

        return Edit(text =>
        {
            var segments = SplitKeepingLineEndings(text);
            var kept = segments.Where(segment => !IsEntryFor(segment, key)).ToList();
            return kept.Count == segments.Count ? null : string.Concat(kept);
        }, TrustedHostsOutcome.Removed, TrustedHostsOutcome.NotFound, entry);
    }

    /// <summary>
    /// Writes what <paramref name="change"/> makes of the file. A null from it means the file already says what was
    /// asked, so nothing is written.
    /// </summary>
    private TrustedHostsOutcome Edit(
        Func<string, string?> change, TrustedHostsOutcome changed, TrustedHostsOutcome unchanged, string entry)
    {
        try
        {
            var updated = change(ReadText());
            if (updated is null)
            {
                return unchanged;
            }

            WriteAtomically(updated);
            logger.LogInformation(
                "{Outcome} '{Entry}' in '{Path}'.", changed, entry.Trim(), FilePath);
            return changed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to edit '{Path}'; the trusted hosts are unchanged.", FilePath);
            return TrustedHostsOutcome.IoFailure;
        }
    }

    // ponytail: no inter-process lock, two `ody trust` edits at once can lose one; add a named mutex if unattended.
    private void WriteAtomically(string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";

        try
        {
            File.WriteAllText(temporary, contents);
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    private string ReadText() => File.Exists(FilePath) ? File.ReadAllText(FilePath) : string.Empty;

    private List<string> ReadLines()
    {
        if (FilePath.Length == 0)
        {
            return [];
        }

        try
        {
            return [.. Lines(ReadText())];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to read '{Path}'; continuing without its trusted hosts.", FilePath);
            return [];
        }
    }

    private static IEnumerable<string> Lines(string text) =>
        SplitKeepingLineEndings(text).Select(segment => segment.TrimEnd('\n', '\r'));

    private static bool IsEntry(string line) => CredentialHostAllowlist.IsEntryLine(line);

    private static bool IsEntryFor(string segment, string key)
    {
        var line = segment.TrimEnd('\n', '\r').Trim();
        return IsEntry(line) && KeyOf(line) == key;
    }

    private static bool Grants(string line, string key, bool permitsCleartext) =>
        IsEntry(line)
        && CredentialHostAllowlist.TryParseEntry(line, out var existingKey, out var existingCleartext)
        && existingKey == key
        && (existingCleartext || !permitsCleartext);

    private static string KeyOf(string entry) =>
        CredentialHostAllowlist.TryParseEntry(entry, out var key, out _) ? key : string.Empty;

    private static string DetectNewLine(string text) =>
        text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n"
        : text.Contains('\n', StringComparison.Ordinal) ? "\n"
        : Environment.NewLine;

    private static List<string> SplitKeepingLineEndings(string text)
    {
        var segments = new List<string>();
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('\n' or '\r'))
            {
                continue;
            }

            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            segments.Add(text[start..(i + 1)]);
            start = i + 1;
        }

        if (start < text.Length)
        {
            segments.Add(text[start..]);
        }

        return segments;
    }
}
