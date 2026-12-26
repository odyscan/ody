namespace Odyssey.Npm.PublicApi;

/// <summary>Reads what a file or namespace imports and exports.</summary>
internal sealed partial class DeclarationReader
{
    private void ReadExport(ApiScope scope, DocTags tags)
    {
        if (_cursor.Current.Is("type") && (_cursor.Next.Is("{") || _cursor.Next.Is("*")))
            _cursor.Take();

        if (_cursor.Take("*"))
        {
            ReadStar(scope);
        }
        else if (_cursor.Take("{"))
        {
            scope.Block.ListsExports = true;
            ReadExportList(scope);
        }
        else if (_cursor.Take("="))
        {
            scope.Block.ListsExports = true;
            scope.Assigned = new ApiLink(string.Empty, ReadPath());
            _cursor.SkipToEnd();
        }
        else if (_cursor.Take("default"))
        {
            ReadDefault(scope, tags);
        }
        else if (_cursor.Current.Is("as") && _cursor.Next.Is("namespace"))
        {
            _cursor.SkipToEnd();
        }
        else if (_cursor.Current.Is("import"))
        {
            ReadImport(scope, tags, isExported: true);
        }
        else
        {
            ReadDeclaration(scope, tags, isExported: true);
        }
    }

    private void ReadStar(ApiScope scope)
    {
        scope.Block.ListsExports = true;
        var name = _cursor.Take("as") ? _cursor.Take().Text : string.Empty;
        var source = ReadFrom();
        if (name.Length > 0)
            scope.Exports[name] = new ApiLink(source, [ApiLink.Everything]);
        else if (source.Length > 0)
            scope.Stars.Add(source);
        _cursor.SkipToEnd();
    }

    private void ReadExportList(ApiScope scope)
    {
        var names = ReadNames();
        var source = ReadFrom();
        foreach (var (name, alias) in names)
            scope.Exports[alias] = new ApiLink(source, [name]);
        _cursor.SkipToEnd();
    }

    private void ReadDefault(ApiScope scope, DocTags tags)
    {
        var token = _cursor.Current;
        if (token.Is("class") || token.Is("abstract") || token.Is("interface") || token.Is("function") || token.Is("async"))
        {
            var name = ReadDeclaration(scope, tags, isExported: false);
            scope.Block.Names.Remove(name);
            scope.Exports[ApiLink.Default] = new ApiLink(string.Empty, [name]);
            return;
        }

        scope.Block.ListsExports = true;
        scope.Exports[ApiLink.Default] = new ApiLink(string.Empty, ReadPath());
        _cursor.SkipToEnd();
    }

    private void ReadImport(ApiScope scope, DocTags tags, bool isExported)
    {
        _cursor.Take();
        if (_cursor.Current.Kind == TokenKind.Text)
        {
            Sources.Add(_cursor.Take().Text);
            _cursor.SkipToEnd();
            return;
        }

        if (_cursor.Current.Is("type") && !_cursor.Next.Is("from") && !_cursor.Next.Is(",") && !_cursor.Next.Is("="))
            _cursor.Take();

        var name = _cursor.Current.Kind == TokenKind.Name ? _cursor.Take().Text : string.Empty;
        if (_cursor.Take("="))
        {
            ReadImportAlias(scope, tags, name, isExported);
            return;
        }

        _cursor.Take(",");
        var all = _cursor.Take("*") && _cursor.Take("as") ? _cursor.Take().Text : string.Empty;
        var names = _cursor.Take("{") ? ReadNames() : [];
        var source = ReadFrom();
        if (name.Length > 0)
            scope.Imports[name] = new ApiLink(source, [ApiLink.Default]);
        if (all.Length > 0)
            scope.Imports[all] = new ApiLink(source, [ApiLink.Everything]);
        foreach (var (imported, alias) in names)
            scope.Imports[alias] = new ApiLink(source, [imported]);
        _cursor.SkipToEnd();
    }

    /// <summary><c>import a = b.c</c>, or <c>import a = require("b")</c>.</summary>
    private void ReadImportAlias(ApiScope scope, DocTags tags, string name, bool isExported)
    {
        ApiLink link;
        if (_cursor.Current.Is("require") && _cursor.Next.Is("("))
        {
            _cursor.Take();
            _cursor.Take();
            var source = _cursor.Take().Text;
            Sources.Add(source);
            link = new ApiLink(source, [ApiLink.Everything]);
            _cursor.SkipToClosing();
        }
        else
        {
            link = new ApiLink(string.Empty, ReadPath());
        }

        if (isExported)
        {
            scope.Exported.Add(name);
            scope.Declare(name, new ApiDeclaration(tags, _file) { Alias = link });
        }
        else
        {
            scope.Imports[name] = link;
        }

        _cursor.SkipToEnd();
    }

    /// <summary>The rest of <c>{ a, type b as c }</c>.</summary>
    private List<(string Name, string Alias)> ReadNames()
    {
        List<(string, string)> names = [];
        while (!_cursor.IsAtEnd && !_cursor.Take("}"))
        {
            if (_cursor.Current.Is("type") && !_cursor.Next.Is(",") && !_cursor.Next.Is("}") && !_cursor.Next.Is("as"))
                _cursor.Take();
            var name = _cursor.Take().Text;
            names.Add((name, _cursor.Take("as") ? _cursor.Take().Text : name));
            _cursor.Take(",");
        }

        return names;
    }

    private string ReadFrom()
    {
        if (!_cursor.Take("from"))
            return string.Empty;

        var source = _cursor.Take().Text;
        Sources.Add(source);
        return source;
    }

    private List<string> ReadPath()
    {
        List<string> path = [_cursor.Take().Text];
        while (_cursor.Take("."))
            path.Add(_cursor.Take().Text);
        return path;
    }
}
