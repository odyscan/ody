namespace Odyssey.OpenCli.Store;

/// <summary>What an edit to the trusted-hosts file did, or why it did nothing.</summary>
internal enum TrustedHostsOutcome
{
    Added,

    Removed,

    /// <summary>
    /// The file already grants this permission. A bare host does not grant <c>http://host</c>, which
    /// permits cleartext.
    /// </summary>
    AlreadyPresent,

    /// <summary>Nothing in the file matched.</summary>
    NotFound,

    /// <summary>The entry is not <c>[http://]host[:port]</c>, so it was not written.</summary>
    Invalid,

    /// <summary>There is no home directory to put the file in.</summary>
    NoHomeDirectory,

    /// <summary>The file could not be read or written; the trusted hosts are unchanged.</summary>
    IoFailure,
}
