using System.Collections.Frozen;

namespace Odyssey.Npm.PublicApi;

/// <summary>Reads the declarations, imports and exports of one type definition file.</summary>
/// <param name="tokens">The file's tokens.</param>
/// <param name="target">Gets what the file declares.</param>
/// <param name="modules">Gives the scope of a <c>declare module</c> block, by its name and whether it only adds to a module.</param>
internal sealed partial class DeclarationReader(IReadOnlyList<Token> tokens, ApiScope target, Func<string, bool, ApiScope> modules)
{
    private static readonly FrozenSet<string> NoParameters = FrozenSet<string>.Empty;

    private readonly string _file = target.File;
    private readonly TokenCursor _cursor = new(tokens);
    private int _depth;
    private bool _isModule;

    private TypeReader Types => field ??= new TypeReader(_cursor);

    /// <summary>Every module the file names, whether it imports it or exports from it.</summary>
    public HashSet<string> Sources { get; } = new(StringComparer.Ordinal);

    public void Read()
    {
        _isModule = HasImportOrExport();
        target.IsModule = _isModule;
        var outer = target.StartBlock();
        while (!_cursor.IsAtEnd)
        {
            ReadStatements(target);
            _cursor.Take("}");
        }

        target.EndBlock(outer);
    }

    private bool HasImportOrExport()
    {
        var start = _cursor.Position;
        var found = false;
        while (!_cursor.IsAtEnd && !found)
        {
            found = _cursor.Current.Is("export") || (_cursor.Current.Is("import") && !_cursor.Next.Is("("));
            if (_cursor.Current.Is("{"))
                _cursor.SkipBrackets();
            else
                _cursor.Take();
        }

        _cursor.Position = start;
        return found;
    }

    private void ReadStatements(ApiScope scope)
    {
        if (++_depth > TypeReader.MaxDepth)
            throw new InvalidDataException("A namespace is nested too deeply.");

        while (!_cursor.IsAtEnd && !_cursor.Current.Is("}"))
        {
            var tags = DocTags.Of(_cursor.Current.Doc);
            if (_cursor.Current.Is("import") && !_cursor.Next.Is("("))
                ReadImport(scope, tags, isExported: false);
            else if (_cursor.Take("export"))
                ReadExport(scope, tags);
            else
                ReadDeclaration(scope, tags, isExported: false);
        }

        _depth--;
    }

    /// <summary>Reads a declaration into <paramref name="scope"/> and returns the first name it declares.</summary>
    private string ReadDeclaration(ApiScope scope, DocTags tags, bool isExported)
    {
        while (_cursor.Current.Is("declare") || _cursor.Current.Is("abstract") || _cursor.Current.Is("async"))
            _cursor.Take();
        if (_cursor.Current.Is("const") && _cursor.Next.Is("enum"))
            _cursor.Take();

        var keyword = _cursor.Take();
        if (keyword.Is("module") && _cursor.Current.Kind == TokenKind.Text)
        {
            ReadModule();
            return string.Empty;
        }

        if (keyword.Is("global") && _cursor.Current.Is("{"))
        {
            _cursor.SkipBrackets();
            return string.Empty;
        }

        if (keyword.Is("const") || keyword.Is("let") || keyword.Is("var"))
        {
            ReadVariables(scope, tags, isExported);
            return string.Empty;
        }

        if (!IsDeclaration(keyword))
        {
            if (!keyword.Is(";"))
                _cursor.SkipToEnd();
            return string.Empty;
        }

        var name = _cursor.Current.Kind == TokenKind.Name && !_cursor.Current.Is("extends") ? _cursor.Take().Text : ApiLink.Default;
        ReadBody(scope, tags, keyword.Text, name, isExported);
        return name;
    }

    private bool IsDeclaration(Token keyword) =>
        keyword.Is("function") || (_cursor.Current.Kind is TokenKind.Name or TokenKind.Sign && !_cursor.Current.IsFirstOnLine
            && (keyword.Is("class") || keyword.Is("interface") || keyword.Is("enum") || keyword.Is("type") || keyword.Is("namespace") || keyword.Is("module")));

    private void ReadBody(ApiScope scope, DocTags tags, string keyword, string name, bool isExported)
    {
        var declaration = new ApiDeclaration(tags, _file);
        switch (keyword)
        {
            case "class" or "interface":
                scope.Declare(name, ReadClass(declaration, isClass: keyword == "class"));
                break;
            case "enum":
                scope.Declare(name, declaration with { Value = ReadEnum() });
                break;
            case "type":
                scope.Declare(name, declaration with { Instance = ReadAlias() });
                break;
            case "function":
                scope.Declare(name, declaration with { Value = new TypeShape() });
                _cursor.SkipToEnd();
                break;
            default:
                name = ReadNamespace(scope, declaration, name, isExported);
                break;
        }

        if (isExported)
            scope.Exported.Add(name);
    }

    private ApiDeclaration ReadClass(ApiDeclaration declaration, bool isClass)
    {
        var parameters = ReadParameters();
        var instance = new TypeShape();
        var statics = new TypeShape();
        while (!_cursor.IsAtEnd && !_cursor.Current.Is("{") && !_cursor.Current.Is(";"))
        {
            if (_cursor.Take("implements"))
                SkipToBody();
            else if (_cursor.Take("extends") || _cursor.Take(","))
                Types.ReadBase(instance, parameters);
            else
                _cursor.Take();
        }

        statics.Add(new TypeShape { IsOpaque = instance.IsOpaque }, isCertain: true);
        statics.Bases.AddRange(instance.Bases);
        if (_cursor.Take("{"))
            Types.ReadMembers(instance, isClass ? statics : null);
        return declaration with { Instance = instance, Value = isClass ? statics : null };
    }

    private void SkipToBody()
    {
        while (!_cursor.IsAtEnd && !_cursor.Current.Is("{"))
            _cursor.TakeWhole();
    }

    private TypeShape ReadAlias()
    {
        var parameters = ReadParameters();
        var shape = new TypeShape();
        if (_cursor.Take("="))
            Types.ReadType(shape, parameters);
        else
            shape.IsOpaque = true;
        _cursor.SkipToEnd();
        return shape;
    }

    private TypeShape ReadEnum()
    {
        var shape = new TypeShape();
        _cursor.Take("{");
        while (!_cursor.IsAtEnd && !_cursor.Take("}"))
        {
            var tags = DocTags.Of(_cursor.Current.Doc);
            shape.Add(_cursor.Take().Text, new ApiMember(tags.IsInternal, tags.Deprecated));
            while (!_cursor.IsAtEnd && !_cursor.Current.Is("}") && !_cursor.Take(","))
                _cursor.Take();
        }

        return shape;
    }

    private void ReadVariables(ApiScope scope, DocTags tags, bool isExported)
    {
        bool hasMore;
        do
        {
            var name = _cursor.Take();
            var shape = new TypeShape();
            if (_cursor.Take(":") && _cursor.Current.Is("{"))
                Types.ReadType(shape, NoParameters);
            else
                shape.IsOpaque = true;

            if (name.Kind == TokenKind.Name)
            {
                scope.Declare(name.Text, new ApiDeclaration(tags, _file) { Value = shape });
                if (isExported)
                    scope.Exported.Add(name.Text);
            }

            hasMore = _cursor.SkipToEnd();
        }
        while (hasMore);
    }

    /// <summary>Reads <c>namespace a.b {}</c> and returns its first name.</summary>
    private string ReadNamespace(ApiScope scope, ApiDeclaration declaration, string name, bool isExported)
    {
        var inner = scope.Namespace(name, _file);
        scope.Declare(name, declaration with { Content = inner });
        if (isExported)
            scope.Exported.Add(name);

        if (_cursor.Take("."))
        {
            if (++_depth > TypeReader.MaxDepth)
                throw new InvalidDataException("A namespace is nested too deeply.");

            ReadNamespace(inner, declaration, _cursor.Take().Text, isExported: true);
            _depth--;
        }
        else if (_cursor.Take("{"))
        {
            var outer = inner.StartBlock();
            ReadStatements(inner);
            inner.EndBlock(outer);
            _cursor.Take("}");
        }

        return name;
    }

    private void ReadModule()
    {
        var name = _cursor.Take().Text;
        if (!_cursor.Take("{"))
        {
            _cursor.SkipToEnd();
            return;
        }

        var module = modules(name, _isModule);
        var outer = module.StartBlock();
        ReadStatements(module);
        module.EndBlock(outer);
        _cursor.Take("}");
    }

    /// <summary>The names of <c>&lt;A, B extends C = D&gt;</c>.</summary>
    private IReadOnlySet<string> ReadParameters()
    {
        if (!_cursor.Current.Is("<"))
            return NoParameters;

        var start = _cursor.Position;
        _cursor.SkipBrackets();
        var end = _cursor.Position;
        _cursor.Position = start + 1;
        var names = new HashSet<string>(StringComparer.Ordinal);
        while (_cursor.Position < end - 1)
        {
            while (_cursor.Current.Is("const") || _cursor.Current.Is("in") || _cursor.Current.Is("out"))
                _cursor.Take();
            names.Add(_cursor.Take().Text);
            while (_cursor.Position < end - 1 && !_cursor.Take(","))
                _cursor.TakeWhole();
        }

        _cursor.Position = end;
        return names;
    }
}
