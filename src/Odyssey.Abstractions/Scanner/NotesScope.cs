namespace Odyssey.Abstractions.Scanner;

/// <summary>What a <see cref="VersionEnrichment"/>'s text is about when several packages share a repository.</summary>
public enum NotesScope
{
    /// <summary>Not known, or the source has no such split.</summary>
    Unspecified = 0,

    /// <summary>The repository as a whole, so it may list the changes of other packages in it.</summary>
    WholeRepository = 1,

    /// <summary>This package alone: a changelog in its own folder, or its part of a shared release.</summary>
    PackageOnly = 2,
}
