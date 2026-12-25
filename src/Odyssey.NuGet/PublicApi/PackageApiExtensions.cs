using Odyssey.Abstractions.Reporting;

namespace Odyssey.NuGet.PublicApi;

internal static class PackageApiExtensions
{
    internal const int MaxObsoleteLines = 100;

    extension(PackageApi before)
    {
        /// <summary>
        /// The public names that <paramref name="after"/> no longer has or marks obsolete. Only names count, so an
        /// overload that is gone while another stays is not reported.
        /// </summary>
        public PublicApiComparison ComparedTo(PackageApi after)
        {
            var types = before.Types.Values.Where(type => !type.IsInternal).OrderBy(type => type.Name, StringComparer.Ordinal).ToList();
            var gone = types.Where(type => IsGone(type.Name, after)).ToList();
            var kept = types.Where(type => after.Types.ContainsKey(type.Name)).ToList();

            return new PublicApiComparison(
                [
                    .. gone
                        .Where(type => type.DeclaringType is not { } outer || !IsGone(outer, after))
                        .Select(type => new RemovedApi(type.DisplayName, [], type.File)),
                    .. kept
                        .Select(type => new RemovedApi(type.DisplayName, LostMembers(type, before, after), type.File))
                        .Where(type => type.Members.Count > 0),
                ],
                Capped([.. kept.SelectMany(type => NewlyObsolete(type, after.Types[type.Name]))]));
        }
    }

    private static bool IsGone(string type, PackageApi after) => !after.Types.ContainsKey(type) && !after.Forwards(type);

    /// <summary>
    /// The names <paramref name="type"/> declared that its new self neither declares nor inherits. A base type outside the
    /// package that it did not have before may declare them, so then only constructors are judged.
    /// </summary>
    private static string[] LostMembers(ApiType type, PackageApi before, PackageApi after)
    {
        var now = after.Types[type.Name];
        string[] missing =
        [
            .. type.Members
                .Where(member => member.Value.IsMissed && !now.Members.ContainsKey(member.Key))
                .Select(member => member.Key)
                .Where(name => name != ApiType.Constructor || !now.IsStruct),
        ];
        if (missing.Length == 0)
            return [];

        var (inside, outside) = after.Ancestry(now);
        var mayInheritMore = !outside.IsSubsetOf(before.Ancestry(type).Outside);
        return
        [
            .. missing
                .Where(name => name == ApiType.Constructor
                    || (!mayInheritMore && !after.Budget.Counted(inside).Any(ancestor => ancestor.Members.ContainsKey(name))))
                .Select(Displayed)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Writes only the lines that are kept, since each may be long and there may be millions.</summary>
    private static string[] Capped(IReadOnlyList<Func<string>> lines)
    {
        var kept = lines.Take(MaxObsoleteLines).Select(line => line());
        return lines.Count <= MaxObsoleteLines
            ? [.. kept]
            : [.. kept, $"{lines.Count - MaxObsoleteLines} more lines on obsolete names left out."];
    }

    private static IEnumerable<Func<string>> NewlyObsolete(ApiType before, ApiType after)
    {
        if (after.ObsoleteMessage is { } message)
            return before.ObsoleteMessage is null ? [() => Stated($"{after.DisplayName} is now obsolete", message)] : [];

        return after.Members
            .Where(member => before.Members.TryGetValue(member.Key, out var old)
                && member.Value.ObsoleteOverloads > old.ObsoleteOverloads)
            .GroupBy(member => member.Value.ObsoleteMessage, StringComparer.Ordinal)
            .Select(Func<string> (members) => () => Stated(
                $"{after.DisplayName}: now obsolete: {VersionMetadataComparison.Listed([.. members.Select(Obsolete).Order(StringComparer.Ordinal)])}",
                members.Key));
    }

    private static string Obsolete(KeyValuePair<string, ApiMember> member) =>
        member.Value.ObsoleteOverloads < member.Value.Overloads ? $"{Displayed(member.Key)} (some overloads)" : Displayed(member.Key);

    private static string Stated(string fact, string message) => message.Length == 0 ? $"{fact}." : $"{fact}. {message}";

    private static string Displayed(string member) => member == ApiType.Constructor ? "constructor" : member;
}
