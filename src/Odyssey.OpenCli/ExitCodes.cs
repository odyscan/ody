namespace Odyssey.OpenCli;

/// <summary>Process exit codes returned by the <c>ody</c> CLI.</summary>
/// <remarks>
/// Codes 0-9 are shared by every command; 10 and above are kept for command-specific failures. All values stay
/// at or below 125, since shells reserve 126, 127 and 128+N.
/// </remarks>
internal static class ExitCodes
{
    public const int Success = 0;

    /// <summary>Any failure no other code covers, including an unexpected one.</summary>
    public const int GeneralError = 1;

    public const int InvalidUsage = 2;

    /// <summary>A file-system operation failed, such as a missing file or a denied permission.</summary>
    public const int IoError = 3;

    /// <summary>A network operation failed, such as a refused connection, a timeout or a DNS failure.</summary>
    public const int NetworkError = 4;

    /// <summary>A requested resource (e.g. a report) does not exist.</summary>
    public const int NotFound = 5;

    /// <summary>The <c>error.code</c> that a failure prints under <c>--json</c>.</summary>
    public static string ErrorCode(int exitCode) => exitCode switch
    {
        InvalidUsage => "invalid-usage",
        IoError => "io-error",
        NetworkError => "network-error",
        NotFound => "not-found",
        _ => "general-error",
    };
}
