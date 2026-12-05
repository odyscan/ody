using System.Text;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Discovery;

/// <summary>Covers the streaming check, which only a stream with no length reaches, such as a pipe.</summary>
public sealed class BoundedFileReadTests
{
    [Test]
    public async Task ReadAllText_NonSeekableStreamPastTheBound_IsRefused()
    {
        using var stream = NonSeekable(new string('x', 4096));

        await Assert.That(() => BoundedFileRead.ReadAllText(stream, "package.json", maxBytes: 64))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ReadAllTextAsync_NonSeekableStreamPastTheBound_IsRefused()
    {
        using var stream = NonSeekable(new string('x', 4096));

        await Assert.That(async () =>
                await BoundedFileRead.ReadAllTextAsync(stream, "package.json", maxBytes: 64, CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ReadAllTextAsync_NonSeekableStreamAtTheBound_IsRead()
    {
        using var stream = NonSeekable(new string('x', 64));

        var content = await BoundedFileRead.ReadAllTextAsync(stream, "package.json", maxBytes: 64, CancellationToken.None);

        await Assert.That(content).IsEqualTo(new string('x', 64))
            .Because("a stream at the cap is read, so a refusal past it comes from the cap, not from the missing length");
    }

    [Test]
    public async Task ReadAllText_SeekableStreamPastTheBound_IsRefusedBeforeAnythingIsRead()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 4096)));

        await Assert.That(() => BoundedFileRead.ReadAllText(stream, "package.json", maxBytes: 64))
            .Throws<InvalidOperationException>();

        await Assert.That(stream.Position).IsEqualTo(0);
    }

    [Test]
    public async Task ReadAllText_AFileUnderTheBound_IsReadToTheEnd()
    {
        var path = Path.Combine(Path.GetTempPath(), "odyssey-bounded-read-" + Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(path, "{\"name\": \"app\"}");

        try
        {
            await Assert.That(BoundedFileRead.ReadAllText(path)).IsEqualTo("{\"name\": \"app\"}");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task ReadAllText_SeekableStreamExactlyAtTheBound_IsRead()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 64)));

        await Assert.That(BoundedFileRead.ReadAllText(stream, "package.json", maxBytes: 64))
            .IsEqualTo(new string('x', 64));
    }

    [Test]
    public async Task ReadAllText_Utf16WithAByteOrderMark_DecodesAsFileReadAllTextDoes()
    {
        const string text = "{\"name\": \"caf\u00e9\"}";
        using var stream = new MemoryStream([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)]);

        await Assert.That(BoundedFileRead.ReadAllText(stream, "package.json", maxBytes: 1024)).IsEqualTo(text);
    }

    [Test]
    public async Task ReadAllText_PastTheBound_CountsTheRefusal()
    {
        using var refusals = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.DocumentRefusals);
        using var stream = NonSeekable(new string('x', 4096));

        await Assert.That(() => BoundedFileRead.ReadAllText(stream, "package.json", maxBytes: 64))
            .Throws<InvalidOperationException>();
        await Assert.That(refusals.Select(m => m.JoinTags("document", "reason")))
            .IsEquivalentTo(["manifest:too_large"]);
    }

    private static Stream NonSeekable(string content)
        => new NonSeekableStream(Encoding.UTF8.GetBytes(content));

    /// <summary>Reports no length, like a pipe, so the read skips the length check and meets the streaming cap.</summary>
    private sealed class NonSeekableStream(byte[] content) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = Math.Min(count, content.Length - _position);
            content.AsSpan(_position, read).CopyTo(buffer.AsSpan(offset, read));
            _position += read;
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
