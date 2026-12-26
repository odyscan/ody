namespace Odyssey.Npm.PublicApi;

/// <summary>
/// The public API of an npm package. Files are read when something leads to them, so internal ones cost nothing.
/// </summary>
internal sealed class PackageApi
{
    /// <summary>Several times what the largest packages need. Lists that pass each other on could otherwise take hours.</summary>
    private const long MaxSteps = 15_000_000;

    /// <summary>The limit on the export lists that are kept, about 200 MB. Modules that pass on the same names each have a list.</summary>
    private const long MaxKeptExports = 2_000_000;

    /// <summary>Tokens cost more than other work, since what they declare is kept.</summary>
    private const int StepsPerToken = 8;

    /// <summary>Far above any real chain of names that stand for each other.</summary>
    private const int MaxLinks = 100;

    private const string TypesScope = "@types/";

    private readonly string _package;
    private readonly CancellationToken _cancellationToken;
    private readonly Dictionary<string, ApiScope> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ApiScope> _modules = new(StringComparer.Ordinal);
    private readonly Dictionary<ApiScope, ApiExports> _exports = [];
    private readonly Dictionary<(ApiScope Scope, string Name), ApiSymbol> _symbols = [];
    private readonly Dictionary<ApiScope, ApiSymbol> _moduleSymbols = [];
    private readonly Queue<string> _unread = new();
    private readonly IReadOnlyDictionary<string, string> _entries;
    private long _steps;
    private long _kept;
    private int _links;

    public PackageApi(string packageId, PackageFiles files, CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        Files = files;
        IsTypesOnly = packageId.StartsWith(TypesScope, StringComparison.Ordinal);
        _package = IsTypesOnly ? DescribedBy(packageId[TypesScope.Length..]) : packageId;
        _entries = files.EntryPoints();
        Load(_entries.Values);

        var paths = _entries.Where(entry => _files[entry.Value].IsModule)
            .ToDictionary(entry => ImportName(entry.Key), entry => _files[entry.Value], StringComparer.Ordinal);
        foreach (var (name, module) in _modules.Where(module => !module.Key.Contains('*') && (IsTypesOnly || IsOwn(module.Key))))
            paths.TryAdd(name, module);
        Paths = paths;
    }

    public PackageFiles Files { get; }

    /// <summary>Whether it is an <c>@types</c> package, which describes another one.</summary>
    public bool IsTypesOnly { get; }

    /// <summary>What each import path gives, by the name users import.</summary>
    public IReadOnlyDictionary<string, ApiScope> Paths { get; }

    /// <summary>The import paths <paramref name="after"/> no longer has, other than those its metadata already shows.</summary>
    public IEnumerable<string> PathsRemovedIn(PackageApi after)
    {
        string[] own = [.. Paths.Keys.Where(IsOwn).Select(name => $".{name[_package.Length..]}")];
        return Files.RemovedPaths(own, after.Files, IsTypesOnly).Select(ImportName)
            .Concat(Paths.Keys.Where(name => !IsOwn(name)))
            .Where(name => !after.Paths.ContainsKey(name));
    }

    /// <summary>Counts work, so a package made to take hours is given up on.</summary>
    /// <exception cref="InvalidDataException">There is too much of it.</exception>
    public void Spend(long steps)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        _steps += steps;
        if (_steps > MaxSteps)
            throw new InvalidDataException("The type definitions have too much to read.");
    }

    public ApiExports Exports(ApiScope module)
    {
        if (_exports.TryGetValue(module, out var known))
            return known;

        var links = new Dictionary<string, (ApiScope, ApiLink)>(StringComparer.Ordinal);
        var outside = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<ApiScope> { module };
        var next = new Queue<ApiScope>([module]);
        while (next.TryDequeue(out var scope))
        {
            foreach (var (name, link) in OwnExports(scope).Where(export => scope == module || export.Name != ApiLink.Default))
                links.TryAdd(name, (scope, link));

            Spend(scope.Exports.Count + scope.Declarations.Count + scope.Stars.Count + 1);
            List<ApiScope?> passedOn = [.. scope.Stars.Select(star => Module(star, scope, outside))];
            if (scope.Assigned is { } assigned)
            {
                var target = Find(assigned, scope);
                passedOn.Add(target.Content);
                if (target.IsUnknown || HasOwnMembers(target))
                    outside.Add(target.Name);
            }

            foreach (var found in passedOn.OfType<ApiScope>().Where(seen.Add))
                next.Enqueue(found);
        }

        _kept += links.Count;
        if (_kept > MaxKeptExports)
            throw new InvalidDataException("The type definitions export too much.");

        return _exports[module] = new ApiExports(links, outside);
    }

    /// <summary>What <paramref name="link"/> stands for in <paramref name="scope"/>.</summary>
    public ApiSymbol Find(ApiLink link, ApiScope scope)
    {
        Spend(1);
        if (++_links > MaxLinks)
            throw new InvalidDataException("Too many names stand for each other.");

        try
        {
            ApiSymbol found;
            var rest = link.Path.Skip(1);
            if (link.Source.Length == 0)
            {
                found = FindName(link.Path[0], scope);
            }
            else if (Module(link.Source, scope, outside: null) is not { } module)
            {
                return Unknown($"{link.Source}#{string.Join('.', link.Path)}");
            }
            else
            {
                found = WholeModule(module);
                rest = link.Path[0] == ApiLink.Everything ? rest : link.Path;
            }

            foreach (var name in rest)
            {
                if (found.Content is not { } content || !Exports(content).Links.TryGetValue(name, out var inner))
                    return Unknown($"{found.Name}.{name}");

                found = Find(inner.Link, inner.Scope);
            }

            return found;
        }
        finally
        {
            _links--;
        }
    }

    /// <summary>
    /// The members of the symbol's instances, or of the value itself. Null when it is not that kind of thing. They are not
    /// kept: each type has its own copy of what it inherits.
    /// </summary>
    public ApiMembers? Members(ApiSymbol symbol, bool isInstance)
    {
        if (!Shapes(symbol, isInstance).Any())
            return null;

        var all = new TypeShape();
        var owners = new Dictionary<string, ApiSymbol>(StringComparer.Ordinal);
        var seen = new HashSet<(ApiSymbol, bool)> { (symbol, true) };
        var next = new Queue<(ApiSymbol Symbol, bool IsCertain)>([(symbol, true)]);
        while (next.TryDequeue(out var current))
        {
            Spend(current.Symbol.Declarations.Count);
            all.IsOpaque |= !Shapes(current.Symbol, isInstance).Any();
            foreach (var shape in Shapes(current.Symbol, isInstance))
            {
                Spend(shape.Members.Count + shape.Possible.Count + shape.Bases.Count + 1);
                all.Add(shape, current.IsCertain);
                foreach (var name in shape.Members.Keys)
                    owners.TryAdd(name, current.Symbol);
                foreach (var (link, isCertain) in shape.Bases)
                {
                    var found = (Symbol: Find(link, current.Symbol.Scope!), IsCertain: isCertain && current.IsCertain);
                    all.IsOpaque |= found.Symbol.IsUnknown;
                    if (!found.Symbol.IsUnknown && seen.Add(found))
                        next.Enqueue(found);
                }
            }
        }

        return new ApiMembers(all.Members, owners, all.Possible, all.IsOpaque);
    }

    /// <summary>Whether a value has members of its own, which <c>export =</c> makes exports too.</summary>
    private static bool HasOwnMembers(ApiSymbol symbol) =>
        Shapes(symbol, isInstance: false).Any(shape => shape.IsOpaque || shape.Members.Count > 0 || shape.Bases.Count > 0);

    private static IEnumerable<TypeShape> Shapes(ApiSymbol symbol, bool isInstance) =>
        symbol.Declarations.Select(declaration => isInstance ? declaration.Instance : declaration.Value).OfType<TypeShape>();

    private static IEnumerable<(string Name, ApiLink Link)> OwnExports(ApiScope scope)
    {
        var listed = scope.Exports.Select(export => (export.Key, export.Value))
            .Concat(scope.Exported.Select(name => (name, new ApiLink(string.Empty, [name]))));
        return scope.Assigned is { } assigned ? listed.Append((ApiLink.Default, assigned)) : listed;
    }

    private ApiSymbol FindName(string name, ApiScope scope)
    {
        for (var at = scope; at is not null; at = at.Parent)
        {
            if (_symbols.TryGetValue((at, name), out var known))
                return known;

            if (at.Declarations.TryGetValue(name, out var declarations))
            {
                return declarations.Find(declaration => declaration.Alias is not null) is { Alias: { } alias }
                    ? Find(alias, at)
                    : _symbols[(at, name)] = new ApiSymbol(name, at, declarations);
            }

            if (at.Imports.TryGetValue(name, out var import))
                return Find(import, at);
        }

        return Unknown(name);
    }

    private ApiSymbol Unknown(string name)
    {
        Spend(name.Length / 8);
        return new ApiSymbol(name, null, []);
    }

    private ApiSymbol WholeModule(ApiScope module) =>
        _moduleSymbols.TryGetValue(module, out var known) ? known : _moduleSymbols[module] = new ApiSymbol(module.File, module, []);

    /// <summary>The module <paramref name="source"/> names, or null when the package does not have it.</summary>
    private ApiScope? Module(string source, ApiScope from, HashSet<string>? outside)
    {
        if (FileFor(source, from.File) is { } file)
        {
            Load([file]);
            return _files[file];
        }

        if (_modules.TryGetValue(source, out var module))
            return module;

        outside?.Add(source);
        return null;
    }

    private string? FileFor(string source, string from)
    {
        Spend((source.Length + from.Length) / 8);
        if (PackagePath.IsRelative(source))
            return PackagePath.Combine(from, source) is { } path ? Files.FindTypes(path) : null;

        if (!IsOwn(source))
            return null;

        return _entries.TryGetValue($".{source[_package.Length..]}", out var entry) ? entry
            : source.Length > _package.Length && !Files.HasExports ? Files.FindTypes(source[(_package.Length + 1)..])
            : null;
    }

    /// <summary>Reads the files and all those they lead to, since any may add to a <c>declare module</c> block.</summary>
    private void Load(IEnumerable<string> files)
    {
        foreach (var file in files)
            _unread.Enqueue(file);
        while (_unread.TryDequeue(out var file))
        {
            if (!_read.Add(file))
                continue;

            var text = Files.TakeText(file);
            Spend(text.Length / 8);
            var (tokens, references) = TypeScriptLexer.Read(text);
            Spend((long)tokens.Count * StepsPerToken);
            var reader = new DeclarationReader(tokens, FileScope(file), (name, isAddition) => ModuleBlock(name, file, isAddition));
            reader.Read();
            var sources = references.Select(reference => PackagePath.Combine(file, reference) is { } path ? Files.FindTypes(path) : null)
                .Concat(reader.Sources.Select(source => FileFor(source, file)));
            foreach (var source in sources.OfType<string>())
                _unread.Enqueue(source);
        }
    }

    /// <summary>
    /// The module a block belongs to. An addition in a module file may name a file of the package. One to another package's
    /// module says little of what that one has.
    /// </summary>
    private ApiScope ModuleBlock(string name, string file, bool isAddition)
    {
        if (_modules.TryGetValue(name, out var known))
            return known;

        if (isAddition && FileFor(name, file) is { } target)
        {
            _unread.Enqueue(target);
            return FileScope(target);
        }

        var module = new ApiScope(file, new ApiScope(file, parent: null));
        if (!isAddition || IsOwn(name))
            _modules[name] = module;
        return module;
    }

    /// <summary>What a file declares, filled when the file is read.</summary>
    private ApiScope FileScope(string file) =>
        _files.TryGetValue(file, out var known) ? known : _files[file] = new ApiScope(file, parent: null);

    private bool IsOwn(string module) =>
        module.StartsWith(_package, StringComparison.Ordinal) && (module.Length == _package.Length || module[_package.Length] == '/');

    private string ImportName(string path) => $"{_package}{path[1..]}";

    /// <summary>The package an <c>@types</c> one describes, whose scope it writes as in <c>babel__core</c>.</summary>
    private static string DescribedBy(string name) =>
        name.IndexOf("__", StringComparison.Ordinal) is > 0 and var end ? $"@{name[..end]}/{name[(end + 2)..]}" : name;
}
