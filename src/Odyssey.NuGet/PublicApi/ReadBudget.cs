namespace Odyssey.NuGet.PublicApi;

/// <summary>
/// Limits the work one package may ask for. Many metadata rows may share one long name or claim the same members, so a
/// small hostile file could otherwise take hours or gigabytes to read.
/// </summary>
internal sealed class ReadBudget
{
    /// <summary>Far above any real name, message or path.</summary>
    public const int MaxTextBytes = 2048;

    /// <summary>Several times what the largest packages, such as Microsoft.Graph, need.</summary>
    private const long MaxTotal = 200_000_000;

    private const int RowCost = 16;

    /// <summary>A search only compares numbers, so many rows cost as much as one byte of text.</summary>
    private const int SearchedRowsPerUnit = 64;

    private long _spent;

    /// <exception cref="BadImageFormatException">The text is too long, or the package asks for too much.</exception>
    public void SpendText(int bytes)
    {
        if (bytes > MaxTextBytes)
            throw new BadImageFormatException("A name in the assembly is too long to read.");

        Spend(bytes);
    }

    /// <summary>Counts one search through a table that metadata does not keep sorted.</summary>
    /// <exception cref="BadImageFormatException">The package asks for too much.</exception>
    public void SpendSearch(int rows) => Spend(rows / SearchedRowsPerUnit);

    /// <summary>The items, each counted as it is read, even one that is then left out.</summary>
    /// <exception cref="BadImageFormatException">The package asks for too much.</exception>
    public IEnumerable<T> Counted<T>(IEnumerable<T> rows)
    {
        foreach (var row in rows)
        {
            Spend(RowCost);
            yield return row;
        }
    }

    private void Spend(int cost)
    {
        _spent += cost;
        if (_spent > MaxTotal)
            throw new BadImageFormatException("The assemblies have too much to read.");
    }
}
