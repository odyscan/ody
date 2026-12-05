using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Security;

/// <summary>
/// Caps the bytes a response body may yield, throwing <see cref="ResponseTooLargeException"/> past it. A request may
/// lower <paramref name="maxResponseBytes"/> with <see cref="BoundedResponseRequestExtensions.WithMaxResponseBytes"/>,
/// never raise it. It sits inside <see cref="CredentialRedirectHandler"/>, so each hop is limited, and above the
/// primary handler, so it counts decompressed bytes and stops a compression bomb.
/// </summary>
public sealed class BoundedResponseHandler(
    ILogger<BoundedResponseHandler> logger, int maxResponseBytes) : DelegatingHandler
{
    /// <summary>
    /// The per-request cap, used only when lower than the client's. Internal, so callers go through
    /// <see cref="BoundedResponseRequestExtensions"/>.
    /// </summary>
    internal static readonly HttpRequestOptionsKey<int> MaxResponseBytesOption = new("Odyssey.MaxResponseBytes");

    /// <summary>
    /// Largest <c>Content-Length</c> passed on. Buffering pre-sizes from it, so a lying host could force a
    /// huge allocation for a tiny body. Below this, trusting it saves reallocations.
    /// </summary>
    private const int MaxRepublishedContentLength = 1024 * 1024;

    private static readonly HashSet<string> DroppedContentHeaders =
        new(StringComparer.OrdinalIgnoreCase) { "Content-Length", "Content-Range" };

    /// <summary>The cap this handler was registered with, so a test can check which cap a client took.</summary>
    public int MaxResponseBytes { get; } = maxResponseBytes > 0
        ? maxResponseBytes
        : throw new ArgumentOutOfRangeException(
            nameof(maxResponseBytes), maxResponseBytes, "The response size limit must be more than zero bytes.");

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        var maxBytes = ResolveMaxBytes(request);
        var requestUri = request.RequestUri;
        var declaredLength = response.Content.Headers.ContentLength;

        var isHead = request.Method == HttpMethod.Head;
        if (!isHead && declaredLength > maxBytes)
        {
            response.Dispose();
            throw Refuse(logger, requestUri, maxBytes, declaredLength.Value, "declared");
        }

        if (isHead || declaredLength == 0)
            return response;

        try
        {
            var inner = response.Content;
            var bounded = new BoundedContent(
                inner,
                new BoundedReadStream(
                    await inner.ReadAsStreamAsync(cancellationToken), maxBytes, requestUri, logger));

            foreach (var header in inner.Headers)
            {
                if (!DroppedContentHeaders.Contains(header.Key))
                    bounded.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            if (declaredLength is > 0 and var length &&
                length <= Math.Min(maxBytes, MaxRepublishedContentLength))
            {
                bounded.Headers.ContentLength = length;
            }

            response.Content = bounded;
        }
        catch
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    private static ResponseTooLargeException Refuse(
        ILogger logger, Uri? uri, int maxBytes, long observedBytes, string outcome)
    {
        var requestUri = (uri?.ToString() ?? string.Empty).ToCredentialSafeUrl();

        logger.LogWarning(
            "Refusing response from {Url}: at least {ObservedBytes} bytes, over the {MaxBytes} byte limit ({Outcome}).",
            requestUri, observedBytes, maxBytes, outcome);
        OdysseyMetrics.ResponseSizeRefusals.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
        Activity.Current?.SetTag("response.size.refused", true);

        return new ResponseTooLargeException(requestUri, maxBytes, observedBytes);
    }

    private int ResolveMaxBytes(HttpRequestMessage request) =>
        request.MaxResponseBytes() is { } requested ? Math.Min(requested, MaxResponseBytes) : MaxResponseBytes;

    private sealed class BoundedContent(HttpContent inner, Stream bounded) : StreamContent(bounded)
    {
        private bool _streamHandedOut;

        protected override Task<Stream> CreateContentReadStreamAsync()
        {
            _streamHandedOut = true;
            return base.CreateContentReadStreamAsync();
        }

        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
        {
            _streamHandedOut = true;
            return base.CreateContentReadStreamAsync(cancellationToken);
        }

        protected override Task SerializeToStreamAsync(
            Stream stream, TransportContext? context, CancellationToken cancellationToken) =>
            _streamHandedOut
                ? throw new InvalidOperationException(
                    "This response body was already read as a stream and cannot be read again. " +
                    "Read it as a buffer or as a stream, not both.")
                : base.SerializeToStreamAsync(stream, context, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();

            base.Dispose(disposing);
        }
    }

    private sealed class BoundedReadStream(
        Stream inner, int maxBytes, Uri? requestUri, ILogger logger) : Stream
    {
        private long _bytesRead;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var read = inner.Read(buffer[..Allowed(buffer.Length)]);
            return Count(read);
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer[..Allowed(buffer.Length)], cancellationToken);
            return Count(read);
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            await base.DisposeAsync();
        }

        private int Allowed(int length) => (int)Math.Min(length, maxBytes - _bytesRead + 1);

        private int Count(int read)
        {
            _bytesRead += read;
            if (_bytesRead > maxBytes)
                throw Refuse(logger, requestUri, maxBytes, _bytesRead, "read");

            return read;
        }
    }
}
