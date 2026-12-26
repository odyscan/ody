using System.Collections.Frozen;

namespace Odyssey.Npm.PublicApi;

/// <summary>Reads the members a type spells out. What it can't follow makes the shape opaque, never empty.</summary>
internal sealed class TypeReader(TokenCursor cursor)
{
    /// <summary>Far deeper than real types nest, so a made-up file can't run out of stack.</summary>
    internal const int MaxDepth = 100;

    private static readonly FrozenSet<string> Modifiers = new[]
    {
        "public", "protected", "private", "static", "readonly", "abstract", "declare", "override", "accessor", "async", "get", "set",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Words that start a type without named members, or one this reader does not work out.</summary>
    private static readonly FrozenSet<string> OpaqueWords = new[]
    {
        "keyof", "typeof", "readonly", "unique", "infer", "new", "abstract", "asserts", "any", "unknown", "never", "void", "string",
        "number", "boolean", "bigint", "symbol", "object", "null", "undefined", "this", "true", "false",
    }.ToFrozenSet(StringComparer.Ordinal);

    private int _depth;

    /// <summary>Reads a type into <paramref name="shape"/>, up to what ends it or can't be followed.</summary>
    /// <param name="shape">Gets the members.</param>
    /// <param name="parameters">The type parameters in scope, whose members only a caller knows.</param>
    public void ReadType(TypeShape shape, IReadOnlySet<string> parameters)
    {
        if (++_depth > MaxDepth)
            throw new InvalidDataException("A type is nested too deeply.");

        List<TypeShape> parts = [];
        var isUnion = false;
        _ = cursor.Take("|") || cursor.Take("&");
        do
        {
            var part = new TypeShape();
            ReadPart(part, parameters);
            parts.Add(part);
            isUnion |= cursor.Current.Is("|");
        }
        while (cursor.Take("&") || cursor.Take("|"));

        if (cursor.IsAtTypeEnd)
        {
            foreach (var part in parts)
                shape.Add(part, isCertain: !isUnion);
        }
        else
        {
            shape.IsOpaque = true;
        }

        _depth--;
    }

    /// <summary>Reads one name in an <c>extends</c> list, with its type arguments.</summary>
    public void ReadBase(TypeShape shape, IReadOnlySet<string> parameters)
    {
        ReadPart(shape, parameters);
        if (!cursor.Current.Is("("))
            return;

        shape.IsOpaque = true;
        cursor.SkipBrackets();
    }

    private void ReadPart(TypeShape shape, IReadOnlySet<string> parameters)
    {
        var token = cursor.Current;
        if (cursor.Take("{"))
        {
            ReadMembers(shape, statics: null);
        }
        else if (token.Is("("))
        {
            ReadParenthesized(shape, parameters);
        }
        else if (token.Kind == TokenKind.Name && !OpaqueWords.Contains(token.Text))
        {
            ReadReference(shape, parameters);
        }
        else
        {
            shape.IsOpaque = true;
            if (!cursor.IsAtTypeEnd)
                cursor.Take();
        }
    }

    private void ReadParenthesized(TypeShape shape, IReadOnlySet<string> parameters)
    {
        var start = cursor.Position;
        cursor.SkipBrackets();
        var end = cursor.Position;
        if (cursor.Current.Is("=>"))
        {
            shape.IsOpaque = true;
            return;
        }

        cursor.Position = start + 1;
        ReadType(shape, parameters);
        cursor.Position = end;
    }

    private void ReadReference(TypeShape shape, IReadOnlySet<string> parameters)
    {
        var source = cursor.Current.Is("import") && cursor.Next.Is("(") ? ReadImportedModule() : string.Empty;
        List<string> path = [];
        if (source.Length == 0)
            path.Add(cursor.Take().Text);
        while (cursor.Take("."))
            path.Add(cursor.Take().Text);

        var hasArguments = cursor.Current.Is("<");
        if (path.Count == 0 || (path.Count == 1 && source.Length == 0 && parameters.Contains(path[0])))
        {
            shape.IsOpaque = true;
        }
        else if (hasArguments && source.Length == 0 && path is [var name] && KeepsMembers(name) is { } isCertain)
        {
            cursor.Take();
            var argument = new TypeShape();
            ReadType(argument, parameters);
            shape.Add(argument, isCertain);
            cursor.SkipToClosing();
            return;
        }
        else
        {
            shape.Bases.Add((new ApiLink(source, path), IsCertain: true));
        }

        if (hasArguments)
            cursor.SkipBrackets();
    }

    /// <summary>For TypeScript's own types that keep the members of their argument: all of them, or maybe only some.</summary>
    private static bool? KeepsMembers(string name) => name switch
    {
        "Partial" or "Required" or "Readonly" => true,
        "Omit" or "Pick" => false,
        _ => null,
    };

    private string ReadImportedModule()
    {
        cursor.Take();
        cursor.Take();
        var source = cursor.Take().Text;
        cursor.SkipToClosing();
        return source;
    }

    /// <summary>
    /// Reads up to the closing brace. A class's static members go to <paramref name="statics"/>, or with the others when null.
    /// </summary>
    public void ReadMembers(TypeShape shape, TypeShape? statics)
    {
        while (!cursor.IsAtEnd && !cursor.Take("}"))
        {
            var start = cursor.Position;
            ReadMember(shape, statics ?? shape);
            if (cursor.Position == start)
                cursor.TakeWhole();
            cursor.SkipToEnd();
        }
    }

    private void ReadMember(TypeShape shape, TypeShape statics)
    {
        var tags = DocTags.Of(cursor.Current.Doc);
        var owner = shape;
        var isPrivate = false;
        _ = cursor.Take("-") || cursor.Take("+");
        while (cursor.Current.Kind == TokenKind.Name && Modifiers.Contains(cursor.Current.Text) && !EndsName(cursor.Next))
        {
            var modifier = cursor.Take().Text;
            isPrivate |= modifier == "private";
            owner = modifier == "static" ? statics : owner;
        }

        var name = cursor.Current;
        if (name.Is("["))
        {
            ReadBracketedMember(owner, tags);
            return;
        }

        var isConstructor = name.Is("constructor") || name.Is("prototype") || (name.Is("new") && cursor.Next.Is("("));
        if (name.Kind is not (TokenKind.Name or TokenKind.Text or TokenKind.Number) || isPrivate || isConstructor || name.Text.StartsWith('#'))
            return;

        cursor.Take();
        if (name.Text.Length > 0)
            owner.Add(name.Text, new ApiMember(tags.IsInternal, tags.Deprecated));
    }

    /// <summary>
    /// <c>['name']</c> is a plain name. <c>[key: string]</c> takes any, and <c>[K in Keys]</c> names this reader can't
    /// list. One like <c>[Symbol.iterator]</c> is left out.
    /// </summary>
    private void ReadBracketedMember(TypeShape owner, DocTags tags)
    {
        cursor.Take();
        if (cursor.Current.Kind is TokenKind.Text or TokenKind.Number && cursor.Next.Is("]"))
            owner.Add(cursor.Current.Text, new ApiMember(tags.IsInternal, tags.Deprecated));
        owner.IsOpaque |= cursor.Next.Is(":") || cursor.Next.Is("in");
        cursor.SkipToClosing();
    }

    private static bool EndsName(Token token) =>
        token.IsFirstOnLine || token.Kind == TokenKind.End || (token.Kind == TokenKind.Sign && token.Text is "(" or ":" or "?" or "!" or ";" or "," or "<" or "=" or "}");
}
