using Odyssey.Abstractions.Telemetry;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Loads a YAML manifest under the limits in <see cref="ManifestBounds"/>. A document nested deeper than
/// <see cref="ManifestBounds.MaxDepth"/>, or with more than <see cref="MaxNodes"/> nodes, is refused with a
/// <see cref="YamlException"/> before it is built into a tree. So is a mapping key that is a list, a mapping or an
/// alias: building the tree hashes each key, which such a key can make take minutes or overflow the stack.
/// </summary>
public sealed class BoundedYamlParser(IParser inner, int maxNodes = BoundedYamlParser.MaxNodes) : IParser
{
    /// <summary>
    /// Most nodes a manifest may add to the tree. Depth limits the stack; this limits the heap, since a very wide
    /// document can be shallow. At about 100 bytes a node it holds the tree near 100 MB; the byte limit alone would
    /// allow over a gigabyte. A large real <c>pnpm-lock.yaml</c> has a few hundred thousand nodes.
    /// </summary>
    public const int MaxNodes = 1_000_000;

    private readonly Stack<Next> _open = new();
    private int _nodes;

    /// <inheritdoc />
    public ParsingEvent? Current => inner.Current;

    /// <summary>
    /// Nodes counted so far. Lets a test check that <see cref="MaxNodes"/> clears a real lock file by a
    /// wide margin.
    /// </summary>
    internal int NodeCount => _nodes;

    /// <summary>
    /// Loads a manifest, and counts it in <see cref="OdysseyMetrics.DocumentRefusals"/> if it breaks a limit. For any
    /// other document use the parser itself, which refuses without counting.
    /// </summary>
    public static YamlStream Load(string content)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new BoundedYamlParser(new Parser(new StringReader(content))));
        }
        catch (LimitException ex)
        {
            OdysseyMetrics.DocumentRefusals.Add(
                1,
                new KeyValuePair<string, object?>("document", "manifest"),
                new KeyValuePair<string, object?>("reason", ex.Reason));
            throw;
        }

        return stream;
    }

    /// <inheritdoc />
    public bool MoveNext()
    {
        if (!inner.MoveNext())
        {
            return false;
        }

        switch (inner.Current)
        {
            case MappingStart:
                Open(Next.Key);
                break;

            case SequenceStart:
                Open(Next.Item);
                break;

            case MappingEnd or SequenceEnd:
                _open.Pop();
                break;

            case Scalar:
                CountNode();
                Place(isPlainText: true);
                break;

            case AnchorAlias:
                Place(isPlainText: false);
                break;
        }

        return true;
    }

    private void Open(Next first)
    {
        CountNode();
        Place(isPlainText: false);
        _open.Push(first);

        if (_open.Count > ManifestBounds.MaxDepth)
        {
            throw new LimitException(
                "too_deep",
                $"The document nests deeper than the {ManifestBounds.MaxDepth} level limit for manifests.");
        }
    }

    /// <summary>Moves the enclosing list or mapping past one node, refusing a key that is not plain text.</summary>
    private void Place(bool isPlainText)
    {
        if (!_open.TryPop(out var place))
        {
            return;
        }

        if (place == Next.Key && !isPlainText)
        {
            throw new LimitException(
                "unsupported_key",
                $"The document has a mapping key that is not plain text, at line {inner.Current?.Start.Line}.");
        }

        _open.Push(place switch
        {
            Next.Key => Next.Value,
            Next.Value => Next.Key,
            _ => place,
        });
    }

    private void CountNode()
    {
        if (++_nodes > maxNodes)
        {
            throw new LimitException(
                "too_many_nodes",
                $"The document holds more than the {maxNodes} node limit for manifests.");
        }
    }

    /// <summary>What the next node of an open list or mapping is.</summary>
    private enum Next
    {
        Item,
        Key,
        Value,
    }

    private sealed class LimitException(string reason, string message) : YamlException(message)
    {
        public string Reason { get; } = reason;
    }
}
