namespace Odyssey.Abstractions.Security;

/// <summary>Reads and writes the per-request response cap.</summary>
public static class BoundedResponseRequestExtensions
{
    extension(HttpRequestMessage request)
    {
        /// <summary>
        /// Lowers the response cap for this request only. The handler takes the lower of this and the
        /// client's cap, so a request can never raise it.
        /// </summary>
        /// <returns>The same request, so it can be set inline.</returns>
        public HttpRequestMessage WithMaxResponseBytes(int maxBytes)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

            request.Options.Set(BoundedResponseHandler.MaxResponseBytesOption, maxBytes);
            return request;
        }

        /// <summary>
        /// The cap set by <see cref="WithMaxResponseBytes"/>, or <c>null</c> when the client's cap applies.
        /// </summary>
        public int? MaxResponseBytes() =>
            request.Options.TryGetValue(BoundedResponseHandler.MaxResponseBytesOption, out var maxBytes)
                ? maxBytes
                : null;
    }
}
