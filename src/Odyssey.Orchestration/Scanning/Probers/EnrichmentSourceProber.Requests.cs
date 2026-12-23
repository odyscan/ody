using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Probers;

internal sealed partial class EnrichmentSourceProber
{
    private const int PrefixBytes = 16 * 1024;

    /// <summary>The top of the body, where a page's feed link and a changelog's opening text are.</summary>
    private static async Task<string> ReadPrefixAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var buffer = new byte[PrefixBytes];
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var totalRead = 0;
        int bytesRead;
        while (totalRead < buffer.Length &&
               (bytesRead = await stream.ReadAsync(buffer.AsMemory(totalRead), ct)) > 0)
        {
            totalRead += bytesRead;
        }

        return Encoding.UTF8.GetString(buffer, 0, totalRead);
    }

    /// <summary>
    /// A probe's answer. <c>Failure</c> is set only when a later probe could answer differently; <c>Refused</c>
    /// means screening blocked the host, so every other URL on it would be blocked too. <c>RedirectedTo</c> is the
    /// repository a page's address led to.
    /// </summary>
    private sealed record ProbeOutcome(DiscoveredEnrichmentSource? Source, Exception? Failure = null, bool Refused = false)
    {
        public RepoTarget? RedirectedTo { get; init; }

        public static readonly ProbeOutcome Nothing = new(Source: null);
        public static readonly ProbeOutcome Refusal = new(Source: null, Refused: true);

        public static ProbeOutcome Redirect(RepoTarget repository) => new(Source: null) { RedirectedTo = repository };
    }

    /// <summary>
    /// Sends one probe under its own timeout. A transport failure leaves the answer unknown; a screening refusal,
    /// or any other failure a retry would answer the same, gives the probe's own fallback.
    /// </summary>
    private async Task<ProbeOutcome> SendProbeAsync(
        string probe, string url, ProbeOutcome onRefusal, ProbeOutcome onFinalFailure,
        Func<CancellationToken, Task<ProbeOutcome>> send, CancellationToken ct)
    {
        try
        {
            using var timeout = PerProbeTimeout(ct);
            return await send(timeout.Token);
        }
        catch (Exception ex) when (ex.IsPublicAddressRefusal())
        {
            logger.LogWarning(
                ex, "{Probe} refused for '{Url}': the address is not public", probe, url.ToCredentialSafeUrl());
            return onRefusal;
        }
        catch (Exception ex) when (IsRetryable(ex))
        {
            logger.LogDebug(ex, "{Probe} failed for '{Url}'", probe, url.ToCredentialSafeUrl());
            return new ProbeOutcome(null, ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "{Probe} failed for '{Url}'", probe, url.ToCredentialSafeUrl());
            return onFinalFailure;
        }
    }

    /// <summary>Bounds one probe, so a single slow host cannot spend the total budget every other probe shares.</summary>
    private CancellationTokenSource PerProbeTimeout(CancellationToken ct)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.Value.PerProbeTimeoutMs);
        return timeout;
    }

    private HttpRequestException? RetryableStatusFailure(HttpResponseMessage response, string url)
    {
        if (!IsRetryableStatus(response.StatusCode))
            return null;

        logger.LogDebug("Probe '{Url}' answered {Status}", url.ToCredentialSafeUrl(), (int)response.StatusCode);
        return new HttpRequestException(
            $"Probe '{url.ToCredentialSafeUrl()}' answered {(int)response.StatusCode}", null, response.StatusCode);
    }

    private static bool IsRetryableStatus(HttpStatusCode status) => (int)status is 429 or >= 500;

    /// <summary>
    /// A 403 may be GitHub refusing this client rather than the repository, and a 3xx means the redirect chain
    /// stopped before naming the new one.
    /// </summary>
    private static bool MayHideRename(HttpStatusCode status) =>
        IsRetryableStatus(status) || (int)status is 403 or (>= 300 and < 400);

    /// <summary>Includes <see cref="IOException"/>, which is what a connection lost mid-body throws.</summary>
    private static bool IsRetryable(Exception ex) => ex is HttpRequestException or IOException;

    /// <summary>A failed lookup could resolve next time, so only a block is a final answer.</summary>
    private static ProbeOutcome Unscreened(AddressScreeningOutcome outcome, string url) =>
        outcome is AddressScreeningOutcome.ResolutionFailed
            ? new ProbeOutcome(null, new HostResolutionFailedException(new Uri(url).IdnHost))
            : ProbeOutcome.Nothing;
}
