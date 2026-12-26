namespace Odyssey.Npm.PublicApi;

/// <summary>What a module or namespace exports.</summary>
/// <param name="Links">Each name, with where to look it up.</param>
/// <param name="Outside">The modules it passes on whose names are unknown.</param>
internal sealed record ApiExports(IReadOnlyDictionary<string, (ApiScope Scope, ApiLink Link)> Links, IReadOnlySet<string> Outside);
