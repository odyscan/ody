namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// An environment-context file and its value, such as <c>.nvmrc</c> → <c>"20"</c>. The full path is kept
/// so an ecosystem can rank files in one directory (npm prefers <c>.nvmrc</c> over <c>.node-version</c>).
/// </summary>
public sealed record EnvironmentContextFile(string FilePath, string Value);
