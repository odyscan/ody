using System.Net;
using System.Net.Http.Headers;
using Odyssey.Abstractions.Security;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security;

public sealed partial class BoundedResponseHandlerTests
{
    private static async Task<ResponseTooLargeException?> CaptureAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (ResponseTooLargeException ex)
        {
            return ex;
        }
    }

    private static HttpMessageInvoker CreateInvoker(
        HttpMessageHandler inner, int maxResponseBytes, CapturingLogger<BoundedResponseHandler>? logger = null)
    {
        var handler = new BoundedResponseHandler(logger ?? new CapturingLogger<BoundedResponseHandler>(), maxResponseBytes)
        {
            InnerHandler = inner,
        };
        return new HttpMessageInvoker(handler);
    }

    private static HttpRequestMessage Get(string url = "https://registry.example/package") =>
        new(HttpMethod.Get, url);

    /// <summary>Answers the first request with a redirect and the next with a fixed-size body.</summary>
    private sealed class RedirectThenBodyHandler(int bodyBytes) : HttpMessageHandler
    {
        public int SendCount => _sendCount;

        private int _sendCount;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_sendCount++ == 0)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
                {
                    Headers = { Location = new Uri("https://registry.example/moved") },
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new string('a', bodyBytes)),
            });
        }
    }

    private sealed class FixedContentHandler(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    /// <summary>A body that records whether it was disposed, and can fail when its stream is opened.</summary>
    private sealed class RecordingContent(long? declaredLength, bool failOnRead = false) : HttpContent
    {
        public bool Disposed { get; private set; }

        protected override Task<Stream> CreateContentReadStreamAsync() =>
            failOnRead ? throw new IOException("The connection was reset.") : Task.FromResult<Stream>(new MemoryStream());

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.CompletedTask;

        protected override bool TryComputeLength(out long length)
        {
            length = declaredLength ?? 0;
            return declaredLength is not null;
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Answers with a body that never ends unless <c>totalBytes</c> says otherwise, handing out at most
    /// <c>maxChunkBytes</c> per read. <see cref="BytesProduced"/> shows how much was read.
    /// </summary>
    private sealed class EndlessHandler(
        long? totalBytes = null, long? declaredContentLength = null, int maxChunkBytes = int.MaxValue)
        : HttpMessageHandler
    {
        public long BytesProduced => _stream.BytesProduced;

        private readonly GeneratedStream _stream = new(totalBytes, maxChunkBytes);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new StreamContent(_stream);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            if (declaredContentLength is not null)
                content.Headers.ContentLength = declaredContentLength;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        private sealed class GeneratedStream(long? totalBytes, int maxChunkBytes) : Stream
        {
            public long BytesProduced { get; private set; }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => BytesProduced;
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count) =>
                Read(buffer.AsSpan(offset, count));

            public override int Read(Span<byte> buffer)
            {
                var length = Math.Min(buffer.Length, maxChunkBytes);
                var remaining = totalBytes is null ? length : (int)Math.Min(length, totalBytes.Value - BytesProduced);
                if (remaining <= 0)
                    return 0;

                buffer[..remaining].Fill((byte)'a');
                BytesProduced += remaining;
                return remaining;
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(Read(buffer.Span));

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                Task.FromResult(Read(buffer.AsSpan(offset, count)));

            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
