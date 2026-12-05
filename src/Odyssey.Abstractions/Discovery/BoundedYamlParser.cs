using Odyssey.Abstractions.Telemetry;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Loads a YAML manifest under the limits in <see cref="ManifestBounds"/>. A document nested deeper than
/// <see cref="ManifestBounds.MaxDepth"/>, or with more than <see cref="MaxNodes"/> nodes, is refused with a
/// <see cref="YamlException"/> before it is built into a tree.
/// </summary>
public sealed class BoundedYamlParser(IParser inner, int maxNodes = BoundedYamlParser.MaxNodes) : IParser
{
    /// <summary>
    /// Most nodes a manifest may add to the tree. Depth limits the stack; this limits the heap, since a very wide
    /// document can be shallow. At about 100 bytes a node it holds the tree near 100 MB; the byte limit alone would
    /// allow over a gigabyte. A large real <c>pnpm-lock.yaml</c> has a few hundred thousand nodes.
    /// </summary>
    public const int MaxNodes = 1_000_000;

    private int _depth;
    private int _nodes;

    /// <inheritdoc />
    public ParsingEvent? Current => inner.Current;

    /// <summary>
    /// Nodes counted so far. Lets a test check that <see cref="MaxNodes"/> clears a real lock file by a
    /// wide margin.
    /// </summary>
    internal int NodeCount => _nodes;

    /// <summary>Loads <paramref name="content"/>, refusing it if it breaks a limit.</summary>
    public static YamlStream Load(string content)
    {
        var stream = new YamlStream();
        stream.Load(new BoundedYamlParser(new Parser(new StringReader(content))));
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
            case MappingStart or SequenceStart:
                CountNode();

                if (++_depth > ManifestBounds.MaxDepth)
                {
                    throw Refuse(
                        "too_deep",
                        $"The document nests deeper than the {ManifestBounds.MaxDepth} level limit for manifests.");
                }

                break;

            case MappingEnd or SequenceEnd:
                _depth--;
                break;

            case Scalar:
                CountNode();
                break;
        }

        return true;
    }

    private void CountNode()
    {
        if (++_nodes > maxNodes)
        {
            throw Refuse("too_many_nodes", $"The document holds more than the {maxNodes} node limit for manifests.");
        }
    }

    private static YamlException Refuse(string reason, string message)
    {
        OdysseyMetrics.DocumentRefusals.Add(
            1,
            new KeyValuePair<string, object?>("document", "manifest"),
            new KeyValuePair<string, object?>("reason", reason));
        return new YamlException(message);
    }
}
