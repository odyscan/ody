namespace Odyssey.Abstractions.Discovery;

/// <summary>A property a project file sets, as written. <c>RawValue</c> is null when it can't be told.</summary>
public sealed record DeclaredProperty(string Name, string? RawValue);
