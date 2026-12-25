namespace Odyssey.NuGet.PublicApi;

/// <summary>The public API of a package's assemblies for one target framework.</summary>
/// <param name="Types">The public types by metadata name.</param>
/// <param name="Forwarded">The types an assembly says now live in another one.</param>
/// <param name="Budget">What is left to spend on the package. Comparing it costs too, not only reading it.</param>
internal sealed record PackageApi(
    IReadOnlyDictionary<string, ApiType> Types, IReadOnlySet<string> Forwarded, ReadBudget Budget)
{
    /// <summary>Far above any real type. It stops a long made-up chain, which would be walked again for each of its types.</summary>
    internal const int MaxAncestors = 256;

    /// <summary>Whether another assembly has the type, or the type it is nested in.</summary>
    public bool Forwards(string type) => Forwarded.Contains(type.Split('+')[0]);

    /// <summary>
    /// The types above <paramref name="type"/>, itself included: those in this package, and the names of those outside
    /// it, whose members are unknown.
    /// </summary>
    /// <exception cref="BadImageFormatException">There are too many.</exception>
    public (IReadOnlyList<ApiType> Inside, IReadOnlySet<string> Outside) Ancestry(ApiType type)
    {
        List<ApiType> inside = [];
        HashSet<string> outside = new(StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal) { type.Name };
        Queue<ApiType> next = new([type]);
        while (next.TryDequeue(out var current))
        {
            inside.Add(current);
            if (seen.Count + current.Bases.Count > MaxAncestors)
                throw new BadImageFormatException($"{type.Name} has too many base types.");

            foreach (var name in Budget.Counted(current.Bases))
            {
                Budget.SpendText(name.Length);
                if (!seen.Add(name))
                    continue;

                if (Types.TryGetValue(name, out var known))
                    next.Enqueue(known);
                else
                    outside.Add(name);
            }
        }

        return (inside, outside);
    }
}
