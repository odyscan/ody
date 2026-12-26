namespace Odyssey.Npm.PublicApi;

/// <summary>The members of a type, its base types' included.</summary>
/// <param name="Known">Those it has.</param>
/// <param name="Owners">The type each of those comes from, itself or a base type.</param>
/// <param name="Possible">The names of those it may have.</param>
/// <param name="IsOpaque">Whether it may have others, as with a base type from another package.</param>
internal sealed record ApiMembers(
    IReadOnlyDictionary<string, ApiMember> Known,
    IReadOnlyDictionary<string, ApiSymbol> Owners,
    IReadOnlySet<string> Possible,
    bool IsOpaque)
{
    /// <summary>The members that <paramref name="after"/> lacks for sure, so none when it is opaque.</summary>
    public IEnumerable<string> LostIn(ApiMembers after) =>
        after.IsOpaque
            ? []
            : Known.Where(member => !member.Value.IsInternal && !after.Known.ContainsKey(member.Key) && !after.Possible.Contains(member.Key))
                .Select(member => member.Key);
}
