namespace Odyssey.Abstractions.Reporting;

/// <summary>A public type or import path that lost names between two versions, or is gone itself.</summary>
/// <param name="Type">The type as its users write it, such as <c>SkiaSharp.SKBitmap</c>, or the path, such as <c>next/link</c>.</param>
/// <param name="Members">The names it lost; empty when all of it is gone.</param>
/// <param name="File">The file of the old package that had the type.</param>
public sealed record RemovedApi(string Type, IReadOnlyList<string> Members, string File)
{
    /// <summary>Whether <see cref="Type"/> is what an npm <c>import</c> names, and the names are its exports.</summary>
    public bool IsImportPath { get; init; }

    public bool IsWholeType => Members.Count == 0;
}
