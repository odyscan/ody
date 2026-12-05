using Odyssey.Abstractions.Discovery;

namespace Odyssey.Tests.Common;

/// <summary>A manifest pattern provider that claims exactly the names, extensions and prefixes it is given.</summary>
public sealed class FakePatternProvider(
    IReadOnlyCollection<string>? exactFileNames = null,
    IReadOnlyCollection<string>? extensions = null,
    IReadOnlyCollection<string>? fileNamePrefixes = null,
    IReadOnlyCollection<string>? allowedDotDirectories = null) : IManifestPatternProvider
{
    public IReadOnlyCollection<string> ExactFileNames => exactFileNames ?? [];
    public IReadOnlyCollection<string> Extensions => extensions ?? [];
    public IReadOnlyCollection<string> FileNamePrefixes => fileNamePrefixes ?? [];
    public IReadOnlyCollection<string> AllowedDotDirectories => allowedDotDirectories ?? [];
}
