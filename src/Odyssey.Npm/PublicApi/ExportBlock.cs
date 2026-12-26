namespace Odyssey.Npm.PublicApi;

/// <summary>One of the blocks that make up a namespace or module. A file is one too.</summary>
internal sealed class ExportBlock
{
    /// <summary>What it declares.</summary>
    public HashSet<string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether it has an <c>export</c> list or assignment. Without one, it exports all it declares.</summary>
    public bool ListsExports { get; set; }
}
