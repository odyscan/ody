namespace Odyssey.NuGet.PublicApi;

/// <summary>Every overload of one public name on a type.</summary>
/// <param name="IsMissed">Whether a caller can break when the name is gone.</param>
/// <param name="Overloads">How many there are.</param>
/// <param name="ObsoleteOverloads">How many are marked obsolete.</param>
/// <param name="ObsoleteMessage">The first message given with a mark; empty when there is none.</param>
internal sealed record ApiMember(bool IsMissed, int Overloads, int ObsoleteOverloads, string ObsoleteMessage)
{
    public ApiMember With(ApiMember overload) => new(
        IsMissed || overload.IsMissed,
        Overloads + overload.Overloads,
        ObsoleteOverloads + overload.ObsoleteOverloads,
        ObsoleteMessage.Length > 0 ? ObsoleteMessage : overload.ObsoleteMessage);
}
