using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace Odyssey.Npm.PublicApi.Tests;

/// <summary>Builds npm package files in memory.</summary>
internal static class TestTarball
{
    public static byte[] Of(params (string Path, string Text)[] files) => WithMetadata(string.Empty, files);

    /// <summary>Each file has <paramref name="comment"/> in its metadata.</summary>
    public static byte[] WithMetadata(string comment, params (string Path, string Text)[] files)
    {
        var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionMode.Compress, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            foreach (var (path, text) in files)
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"package/{path}", [KeyValuePair.Create("comment", comment)]) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
        }

        return packed.ToArray();
    }

    /// <summary>A package with one type definition file, its main one.</summary>
    public static byte[] Types(string text) => Of(("package.json", """{"types":"index.d.ts"}"""), ("index.d.ts", text));
}
