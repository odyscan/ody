using Odyssey.Abstractions.Reporting;

namespace Odyssey.Npm.PublicApi;

/// <summary>Finds the public names <paramref name="after"/> no longer has or marks deprecated.</summary>
internal sealed class PackageApiComparison(PackageApi before, PackageApi after)
{
    internal const int MaxDeprecatedLines = 100;

    private const string DefaultExport = "default export";

    private readonly List<RemovedApi> _paths = [];
    private readonly List<(string Type, ApiSymbol Symbol, SortedDictionary<string, ApiSymbol> Lost)> _types = [];
    private readonly List<(string Type, ApiSymbol? Owner, ApiSymbol? Symbol, string Name, string Message)> _deprecated = [];
    private readonly HashSet<(ApiSymbol, string)> _gone = [];
    private readonly HashSet<(ApiSymbol, ApiSymbol)> _compared = [];
    private readonly Queue<(string Type, ApiSymbol Was, ApiSymbol Now)> _next = new();
    private long _length;

    public PublicApiComparison Run()
    {
        foreach (var path in before.PathsRemovedIn(after).Order(StringComparer.Ordinal))
            _paths.Add(new RemovedApi(path, [], before.Paths[path].File) { IsImportPath = true });

        foreach (var (path, was) in before.Paths.OrderBy(path => path.Key.Length).ThenBy(path => path.Key, StringComparer.Ordinal))
        {
            if (!after.Paths.TryGetValue(path, out var now))
                continue;

            var lost = CompareExports(path, prefix: string.Empty, was, now);
            if (lost.Count > 0)
                _paths.Add(new RemovedApi(path, lost, was.File) { IsImportPath = true });
        }

        while (_length <= PublicApiComparison.MaxLength && _next.TryDequeue(out var pair))
            Compare(pair.Type, pair.Was, pair.Now);
        if (_length > PublicApiComparison.MaxLength)
            return PublicApiComparison.TooLong;

        return new PublicApiComparison([.. _paths, .. LostMembers()], DeprecatedLines());
    }

    /// <summary>The exports that are gone. Those in both are compared later, the ones users see first before the nested.</summary>
    private List<string> CompareExports(string owner, string prefix, ApiScope wasIn, ApiScope nowIn)
    {
        var was = before.Exports(wasIn);
        var now = after.Exports(nowIn);
        before.Spend(was.Links.Count + now.Outside.Count);
        var passesOnMore = !now.Outside.IsSubsetOf(was.Outside);
        List<string> lost = [];
        foreach (var (name, old) in was.Links.OrderBy(link => link.Key, StringComparer.Ordinal))
        {
            if (IsHidden(name) || before.Find(old.Link, old.Scope) is var symbol && symbol.IsInternal)
                continue;

            if (now.Links.TryGetValue(name, out var current))
                CompareLater(owner, prefix, name, symbol, after.Find(current.Link, current.Scope));
            else if (!passesOnMore && !IsOnlyUnlisted(name, old.Scope, nowIn) && (symbol.IsUnknown || _gone.Add((symbol, name))))
                lost.Add(name == ApiLink.Default ? DefaultExport : name);
        }

        return lost;
    }

    /// <summary>
    /// Whether a name that never had <c>export</c> in front is still declared. Without any <c>export</c> list TypeScript
    /// exports it too, and one that appears later, often from a new compiler, ends that.
    /// </summary>
    private static bool IsOnlyUnlisted(string name, ApiScope wasIn, ApiScope nowIn) =>
        wasIn.IsImplicit(name) && nowIn.Declarations.ContainsKey(name);

    private void CompareLater(string owner, string prefix, string name, ApiSymbol was, ApiSymbol now)
    {
        if (was.IsUnknown || now.IsUnknown || !_compared.Add((was, now)))
            return;

        var shown = name == ApiLink.Default ? was.Name : name;
        if (was.Deprecated is null && now.Deprecated is { } message)
            AddDeprecated(owner, null, null, shown, message);

        var type = prefix + shown;
        before.Spend(type.Length);
        _next.Enqueue((type, was, now));
    }

    private void Compare(string type, ApiSymbol was, ApiSymbol now)
    {
        SortedDictionary<string, ApiSymbol> lost = new(StringComparer.Ordinal);
        foreach (var name in LostContent(type, was, now))
            lost[name] = was;

        foreach (var isInstance in (bool[])[true, false])
        {
            if (before.Members(was, isInstance) is not { } old || after.Members(now, isInstance) is not { } members)
                continue;

            foreach (var name in old.LostIn(members).Where(name => !IsHidden(name) && (isInstance || !HasExport(now, name))))
                lost[name] = old.Owners[name];
            if (now.Deprecated is null)
                AddDeprecated(type, was, old, members);
        }

        _length += lost.Keys.Sum(name => (long)name.Length);
        if (lost.Count > 0)
            _types.Add((type, was, lost));
    }

    /// <summary>The names a namespace lost, other than those that are now members of the value itself.</summary>
    private IEnumerable<string> LostContent(string type, ApiSymbol was, ApiSymbol now)
    {
        if (was.Content is not { } content || now.Content is not { } current)
            return [];

        var value = after.Members(now, isInstance: false);
        return CompareExports(type, $"{type}.", content, current)
            .Where(name => value is null || (!value.IsOpaque && !value.Known.ContainsKey(name)));
    }

    private bool HasExport(ApiSymbol symbol, string name) => symbol.Content is { } content && after.Exports(content).Links.ContainsKey(name);

    private void AddDeprecated(string type, ApiSymbol symbol, ApiMembers was, ApiMembers now)
    {
        foreach (var (name, member) in now.Known)
        {
            if (member is not { IsInternal: false, Deprecated: { } message } || IsHidden(name)
                || !was.Known.TryGetValue(name, out var old) || old.Deprecated is not null)
            {
                continue;
            }

            AddDeprecated(type, was.Owners[name], symbol, name, message);
        }
    }

    private void AddDeprecated(string type, ApiSymbol? owner, ApiSymbol? symbol, string name, string message)
    {
        _length += type.Length + name.Length + message.Length;
        _deprecated.Add((type, owner, symbol, name, message));
    }

    private static bool IsHidden(string name) => name.StartsWith('_') || name.StartsWith('ɵ');

    /// <summary>The types that lost members. One lost from a base type is left to that type's own line when it has one.</summary>
    private IEnumerable<RemovedApi> LostMembers()
    {
        var listed = _types.SelectMany(type => type.Lost.Keys, (type, name) => (type.Symbol, name)).ToHashSet();
        return _types
            .Select(type => new RemovedApi(
                type.Type,
                [.. type.Lost.Where(lost => lost.Value == type.Symbol || !listed.Contains((lost.Value, lost.Key))).Select(lost => lost.Key)],
                type.Symbol.File))
            .Where(type => type.Members.Count > 0);
    }

    private string[] DeprecatedLines()
    {
        var listed = _deprecated.Select(found => (found.Symbol, found.Name)).ToHashSet();
        string[] lines =
        [
            .. _deprecated
                .Where(found => found.Owner == found.Symbol || !listed.Contains((found.Owner, found.Name)))
                .GroupBy(found => (found.Type, found.Message), found => found.Name)
                .Select(group => $"{group.Key.Type}: now deprecated: {VersionMetadataComparison.Listed([.. group.Distinct(StringComparer.Ordinal)])}."
                    + (group.Key.Message.Length == 0 ? string.Empty : $" {group.Key.Message}")),
        ];
        return lines.Length <= MaxDeprecatedLines
            ? lines
            : [.. lines.Take(MaxDeprecatedLines), $"{lines.Length - MaxDeprecatedLines} more lines on deprecated names left out."];
    }
}
