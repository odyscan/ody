namespace Odyssey.Npm.PublicApi;

/// <summary>A name inside a type, for all its overloads.</summary>
/// <param name="IsInternal">Whether it is marked <c>@internal</c>.</param>
/// <param name="Deprecated">The message when every overload is deprecated, else null.</param>
internal sealed record ApiMember(bool IsInternal, string? Deprecated)
{
    public ApiMember With(ApiMember overload) => new(
        IsInternal && overload.IsInternal,
        Deprecated is null || overload.Deprecated is null ? null : Deprecated);
}
