using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Npm.Scanner;

internal sealed class NpmScannerOptions
{
    public int MaxRedirects { get; set; } = CredentialRedirectHandler.DefaultMaxRedirects;

    /// <summary>Most version documents fetched at once.</summary>
    public int MaxConcurrentRequests { get; set; } = 5;

    /// <summary>
    /// Backoff base for retried responses: the delay is <c>RetryDelayBaseMs × 2^attempt</c> unless the
    /// registry sends <c>Retry-After</c>.
    /// </summary>
    public int RetryDelayBaseMs { get; set; } = 2000;

    /// <summary>
    /// How long one attempt may wait for the registry before it counts as a transient failure and is
    /// retried.
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>The timeout of one package file's download, long enough for the largest one on a slow connection.</summary>
    public int PackageDownloadTimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// Retries for a retryable status, a failed connection or a timed-out attempt. Once they run out, the request throws
    /// <see cref="HttpRequestException"/>, or the timeout's <see cref="TaskCanceledException"/>.
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 3;
}
