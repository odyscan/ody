using System.Text;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Reads a file from an untrusted repository under <see cref="ManifestBounds.MaxBytes"/>; every read of repository
/// content goes through here. The handle's reported length is checked first, then the count while streaming,
/// since a length is only a claim.
/// </summary>
public static class BoundedFileRead
{
    private const int BufferChars = 16 * 1024;

    /// <summary>Reads <paramref name="path"/>, refusing it if it is over <paramref name="maxBytes"/>.</summary>
    /// <exception cref="InvalidOperationException">The file is over the limit.</exception>
    internal static string ReadAllText(string path, int maxBytes = ManifestBounds.MaxBytes)
    {
        using var stream = Open(path);
        return ReadAllText(stream, path, maxBytes);
    }

    /// <inheritdoc cref="ReadAllText(string,int)"/>
    public static async Task<string> ReadAllTextAsync(
        string path, int maxBytes = ManifestBounds.MaxBytes, CancellationToken ct = default)
    {
        await using var stream = Open(path, useAsync: true);
        return await ReadAllTextAsync(stream, path, maxBytes, ct);
    }

    /// <summary>
    /// Reads an open stream under the limit. Internal so a test can use a stream that reports no length.
    /// </summary>
    internal static string ReadAllText(Stream stream, string path, int maxBytes)
    {
        var builder = NewBuilder(RefuseIfDeclaredOversize(stream, path, maxBytes));
        using var reader = NewReader(stream);
        var buffer = new char[BufferChars];

        int read;
        while ((read = reader.ReadBlock(buffer, 0, buffer.Length)) > 0)
        {
            Append(builder, buffer, read, path, maxBytes);
        }

        return builder.ToString();
    }

    /// <inheritdoc cref="ReadAllText(Stream,string,int)"/>
    internal static async Task<string> ReadAllTextAsync(
        Stream stream, string path, int maxBytes, CancellationToken ct)
    {
        var builder = NewBuilder(RefuseIfDeclaredOversize(stream, path, maxBytes));
        using var reader = NewReader(stream);
        var buffer = new char[BufferChars];

        int read;
        while ((read = await reader.ReadBlockAsync(buffer.AsMemory(), ct)) > 0)
        {
            Append(builder, buffer, read, path, maxBytes);
        }

        return builder.ToString();
    }

    private static StreamReader NewReader(Stream stream) => new(
        stream,
        Encoding.UTF8,
        detectEncodingFromByteOrderMarks: true,
        bufferSize: BufferChars,
        leaveOpen: true);

    private static FileStream Open(string path, bool useAsync = false) => new(path, new FileStreamOptions
    {
        Mode = FileMode.Open,
        Access = FileAccess.Read,
        Share = FileShare.Read,
        Options = (useAsync ? FileOptions.Asynchronous : FileOptions.None) | FileOptions.SequentialScan,
    });

    private static long? RefuseIfDeclaredOversize(Stream stream, string path, int maxBytes)
    {
        if (!stream.CanSeek)
        {
            return null;
        }

        var declared = stream.Length;
        return declared > maxBytes
            ? throw Refuse(path, declared, maxBytes, "declared")
            : declared;
    }

    private static StringBuilder NewBuilder(long? declared)
        => declared is > 0 ? new StringBuilder((int)declared.Value) : new StringBuilder();

    private static void Append(StringBuilder builder, char[] buffer, int read, string path, int maxBytes)
    {
        if (builder.Length + read > maxBytes)
        {
            throw Refuse(path, builder.Length + read, maxBytes, "read");
        }

        builder.Append(buffer, 0, read);
    }

    private static InvalidOperationException Refuse(string path, long size, int maxBytes, string outcome)
    {
        OdysseyMetrics.DocumentRefusals.Add(
            1,
            new KeyValuePair<string, object?>("document", "manifest"),
            new KeyValuePair<string, object?>("reason", "too_large"),
            new KeyValuePair<string, object?>("outcome", outcome));

        return new InvalidOperationException(
            $"Manifest '{path}' is {size} bytes, past the {maxBytes} byte limit for manifests.");
    }
}
