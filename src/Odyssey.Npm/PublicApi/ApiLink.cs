namespace Odyssey.Npm.PublicApi;

/// <summary>A name that stands for something declared elsewhere.</summary>
/// <param name="Source">The module it comes from; empty for the file or namespace it is written in.</param>
/// <param name="Path">The name and those after its dots. <see cref="Everything"/> alone is the module itself.</param>
internal sealed record ApiLink(string Source, IReadOnlyList<string> Path)
{
    public const string Everything = "*";

    public const string Default = "default";
}
