namespace Odyssey.Abstractions;

/// <summary>Fits a string to a size limit by keeping its head.</summary>
public static class BoundedTextExtensions
{
    extension(string value)
    {
        /// <summary>
        /// Cuts prose to <paramref name="max"/> characters. A shorter description is still a description.
        /// </summary>
        public string Truncated(int max)
        {
            if (value.Length <= max)
            {
                return value;
            }

            var cut = char.IsHighSurrogate(value[max - 1]) ? max - 1 : max;
            return value[..cut];
        }
    }
}
