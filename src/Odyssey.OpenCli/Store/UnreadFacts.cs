namespace Odyssey.OpenCli.Store;

/// <summary>What a report's scan could not read, so a later scan tries it again.</summary>
[Flags]
internal enum UnreadFacts
{
    None = 0,
    NotesOrGuides = 1,
    CompareLink = 2,
    PublicApi = 4,
    NotesPages = 8,
}
