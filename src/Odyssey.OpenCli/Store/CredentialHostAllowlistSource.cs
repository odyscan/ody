using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// Builds the <see cref="CredentialHostAllowlist"/> from <c>~/.ody/trusted-hosts</c>, the
/// <see cref="EnvironmentVariableName"/> variable and the <c>--allow-credential-host</c> flags. A host named
/// by any of them is trusted.
/// </summary>
internal static class CredentialHostAllowlistSource
{
    /// <summary>Comma-separated hosts, for CI where a file and a flag are both awkward.</summary>
    public const string EnvironmentVariableName = "ODYSSEY_ALLOWED_CREDENTIAL_HOSTS";

    public const string TrustedHostsFileName = "trusted-hosts";

    /// <summary>The <c>source</c> value of an entry from the trusted-hosts file.</summary>
    /// <remarks>
    /// Source values name a kind of origin, not its spelling, so renaming the variable does not change them.
    /// </remarks>
    public const string FileSource = "file";

    /// <inheritdoc cref="FileSource"/>
    public const string EnvironmentSource = "environment";

    /// <inheritdoc cref="FileSource"/>
    public const string FlagSource = "flag";

    /// <summary>
    /// The user-level config folder. Not <see cref="OdysseyWorkspace.WorkspaceFolderName"/>: that is the
    /// per-repository folder, and renaming it must not move the user's trust store.
    /// </summary>
    public const string UserConfigFolderName = ".ody";

    public static CredentialHostAllowlist Compose(
        IReadOnlyList<string>? flagValues = null,
        ILogger? logger = null,
        string? homeDirectory = null,
        Func<string, string?>? environmentLookup = null) =>
        CredentialHostAllowlist.Parse(
            EnumerateEntries(flagValues, logger, homeDirectory, environmentLookup).Select(e => e.Entry),
            logger);

    /// <summary>
    /// Every entry the next scan gets, in merge order, tagged with its source. Unparsable entries are
    /// included, so a listing can show the typo. <see cref="Compose"/> folds this same sequence.
    /// </summary>
    public static IEnumerable<(string Entry, string Source)> EnumerateEntries(
        IReadOnlyList<string>? flagValues = null,
        ILogger? logger = null,
        string? homeDirectory = null,
        Func<string, string?>? environmentLookup = null)
    {
        var lookup = environmentLookup ?? Environment.GetEnvironmentVariable;

        var fromFile = new TrustedHostsFile(logger ?? NullLogger.Instance, homeDirectory).Entries
            .Select(entry => (entry, Source: FileSource));

        var fromEnvironment = (lookup(EnvironmentVariableName) ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => (entry, Source: EnvironmentSource));

        var fromFlags = (flagValues ?? []).Select(entry => (entry, Source: FlagSource));

        return fromFile.Concat(fromEnvironment).Concat(fromFlags);
    }

    /// <summary>The trusted-hosts file's path, or empty when there is no home directory.</summary>
    public static string ResolvePath(string? homeDirectory = null)
    {
        var home = homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrEmpty(home)
            ? string.Empty
            : Path.Combine(home, UserConfigFolderName, TrustedHostsFileName);
    }

}
