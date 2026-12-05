using System.Collections.Frozen;
using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// The hosts the user approved to receive a registry credential, read by <see cref="CredentialTrustPolicy"/>. An
/// entry is <c>[http://]host[:port]</c>, with no wildcards; writing <c>http://</c> is the only way to allow plain
/// http. <c>host</c> approves every port, <c>host:8081</c> only that one, since another port is often another service.
/// </summary>
public sealed class CredentialHostAllowlist
{
    private readonly FrozenDictionary<string, bool> _allowsHttpByEntry;

    private CredentialHostAllowlist(FrozenDictionary<string, bool> entries) => _allowsHttpByEntry = entries;

    /// <summary>Trusts nothing.</summary>
    public static CredentialHostAllowlist Empty { get; } =
        new(FrozenDictionary<string, bool>.Empty);

    /// <summary>
    /// Parses <paramref name="entries"/>, skipping blanks and <c>#</c> comments. A bad entry is warned about
    /// and skipped, so one typo does not drop the whole list.
    /// </summary>
    public static CredentialHostAllowlist Parse(IEnumerable<string> entries, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var parsed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in entries)
        {
            var entry = raw?.Trim() ?? string.Empty;
            if (!IsEntryLine(entry))
                continue;

            if (!TryParseEntry(entry, out var key, out var permitsCleartext))
            {
                logger?.LogWarning(
                    "Ignoring credential host allowlist entry '{Entry}': it cannot be parsed. Write it as "
                    + "[http://]host[:port], with no path, user info or wildcards.",
                    entry);
                continue;
            }

            parsed[key] = permitsCleartext || (parsed.TryGetValue(key, out var existing) && existing);
        }

        return parsed.Count == 0
            ? Empty
            : new CredentialHostAllowlist(parsed.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Whether <paramref name="line"/> is an entry rather than a blank line or <c>#</c> comment. Public, so a
    /// tool that edits the file agrees with the parser.
    /// </summary>
    public static bool IsEntryLine(string line)
    {
        var trimmed = line?.Trim() ?? string.Empty;
        return trimmed.Length > 0 && trimmed[0] != '#';
    }

    /// <summary>
    /// Whether <paramref name="host"/> on <paramref name="port"/> was approved. Pass <see cref="Uri.IdnHost"/>
    /// and <see cref="Uri.Port"/>, so Unicode hosts and default ports match.
    /// </summary>
    internal bool Allows(string host, int port) => TryMatch(host, port, out _);

    /// <summary>Whether a matching entry was written <c>http://</c>.</summary>
    internal bool PermitsCleartext(string host, int port) => TryMatch(host, port, out var cleartext) && cleartext;

    private bool TryMatch(string host, int port, out bool permitsCleartext)
    {
        var normalized = NormalizeHost(host);

        var onPort = _allowsHttpByEntry.TryGetValue($"{normalized}:{port}", out var portCleartext);
        var onEveryPort = _allowsHttpByEntry.TryGetValue(normalized, out var hostCleartext);

        permitsCleartext = (onPort && portCleartext) || (onEveryPort && hostCleartext);
        return onPort || onEveryPort;
    }

    private static string NormalizeHost(string host) => host.TrimEnd('.').ToLowerInvariant();

    /// <summary>
    /// Parses one entry into its <paramref name="key"/> (the punycode host, or <c>host:port</c> when a port was
    /// typed) and whether it was written <c>http://</c>. Public, so a tool that edits the file uses the same rules.
    /// </summary>
    public static bool TryParseEntry(string entry, out string key, out bool permitsCleartext)
    {
        ArgumentNullException.ThrowIfNull(entry);
        key = string.Empty;
        permitsCleartext = false;

        var remainder = entry;

        var separator = remainder.IndexOf(Uri.SchemeDelimiter, StringComparison.Ordinal);
        if (separator >= 0)
        {
            var scheme = remainder[..separator];
            if (scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
                permitsCleartext = true;
            else if (!scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return false;

            remainder = remainder[(separator + Uri.SchemeDelimiter.Length)..];
        }

        remainder = remainder.TrimEnd('/');
        if (!IsPlainHostAndPort(remainder))
            return false;

        if (!Uri.TryCreate($"{Uri.UriSchemeHttps}://{remainder}", UriKind.Absolute, out var parsed)
            || parsed.IdnHost.Length == 0)
        {
            return false;
        }

        var portWasTyped = remainder.LastIndexOf(':') > remainder.LastIndexOf(']');
        var host = NormalizeHost(parsed.IdnHost);
        key = portWasTyped ? $"{host}:{parsed.Port}" : host;

        return true;
    }

    private static bool IsPlainHostAndPort(string text) =>
        text.Length > 0 && text[^1] != ':' && text.AsSpan().IndexOfAny(@"/@?#*\") < 0;
}
