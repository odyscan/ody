using System.Globalization;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The one timestamp encoding for the workspace database: UTC round-trip ISO 8601 text, since SQLite has
/// no datetime type. Text order is time order.
/// </summary>
internal static class SqliteTimestamp
{
    /// <summary>
    /// Encodes <paramref name="value"/>, which must be UTC or local: guessing an unspecified kind could shift the
    /// stored instant.
    /// </summary>
    public static string Format(DateTime value)
    {
        if (value.Kind == DateTimeKind.Unspecified)
        {
            throw new ArgumentException(
                "DateTime kind must be Utc or Local. Unspecified is unclear and would be stored as UTC without notice.",
                nameof(value));
        }

        return value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
    }

    /// <summary>Decodes a value written by <see cref="Format"/>.</summary>
    public static DateTime Parse(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
