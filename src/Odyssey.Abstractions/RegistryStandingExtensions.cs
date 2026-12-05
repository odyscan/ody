namespace Odyssey.Abstractions;

/// <summary>The word a <see cref="RegistryStanding"/> is stored and sent as.</summary>
public static class RegistryStandingExtensions
{
    private const string OfferedWord = "offered";
    private const string DelistedWord = "delisted";
    private const string RemovedWord = "removed";

    extension(RegistryStanding standing)
    {
        public string Word => standing switch
        {
            RegistryStanding.Offered => OfferedWord,
            RegistryStanding.Delisted => DelistedWord,
            RegistryStanding.Removed => RemovedWord,
            _ => throw new ArgumentOutOfRangeException(nameof(standing), standing, null),
        };
    }

    extension(RegistryStanding)
    {
        /// <summary>
        /// The standing <paramref name="word"/> names, or null for an empty word or one outside the closed set:
        /// a stored value nobody wrote is no standing.
        /// </summary>
        public static RegistryStanding? FromWord(string? word) => word switch
        {
            OfferedWord => RegistryStanding.Offered,
            DelistedWord => RegistryStanding.Delisted,
            RemovedWord => RegistryStanding.Removed,
            _ => null,
        };
    }
}
