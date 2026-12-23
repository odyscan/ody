using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.OpenCli.Commands.Trust;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// One host a scan withheld credentials from, with the integrations it polled anonymously as a result.
/// <paramref name="Identifiers"/> holds the affected integration identifiers, ordered.
/// </summary>
internal sealed record CredentialDenialReport(CredentialDenial Denial, IReadOnlyList<string> Identifiers)
{
    /// <summary>What to do about this denial, in one line, built from the reason so the two agree.</summary>
    /// <remarks>
    /// It never names the affected identifiers: they come from the scanned repository, and this line is meant
    /// to be pasted into a shell.
    /// </remarks>
    public string Remedy => RemedyWith($"ody {TrustCommand.AddLabel}");

    /// <summary><see cref="Remedy"/> with <paramref name="trustAdd"/> as the reader types the command.</summary>
    public string RemedyWith(string trustAdd) => Denial.Reason.TrustEntryFor(Denial.Host) is { Length: > 0 } entry
        ? $"{trustAdd} {entry}, then re-run the scan"
        : "no trusted host entry can send this feed a credential; use an https URL for it";
}
