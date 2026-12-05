using System.Net.Sockets;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Builds the connect callback that enforces <see cref="IPublicAddressGuard"/> on every connection, and dials the
/// exact address that was checked, so a host that resolves differently a moment later, or a redirect, cannot get past.
/// </summary>
internal static class PublicAddressConnectCallback
{
    /// <summary>Creates a connect callback that refuses any host screened out at <paramref name="level"/>.</summary>
    public static Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> For(
        IPublicAddressGuard guard,
        ScreeningLevel level)
    {
        ArgumentNullException.ThrowIfNull(guard);

        return async (context, cancellationToken) =>
        {
            var host = context.DnsEndPoint.Host;
            var verdict = await guard.ScreenAsync(host, level, cancellationToken);

            if (verdict.Outcome is AddressScreeningOutcome.Blocked)
                throw new PublicAddressBlockedException(host);

            if (verdict.Outcome is AddressScreeningOutcome.ResolutionFailed)
                throw new HostResolutionFailedException(host);

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync([.. verdict.Addresses], context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
    }
}
