namespace Odyssey.Abstractions.Reporting;

/// <summary>A public type that lost names between two versions, or is gone itself.</summary>
/// <param name="Type">The type as its users write it, such as <c>SkiaSharp.SKBitmap</c>.</param>
/// <param name="Members">The names it lost; empty when the whole type is gone.</param>
/// <param name="File">The file of the old package that had the type.</param>
public sealed record RemovedApi(string Type, IReadOnlyList<string> Members, string File)
{
    public bool IsWholeType => Members.Count == 0;
}
