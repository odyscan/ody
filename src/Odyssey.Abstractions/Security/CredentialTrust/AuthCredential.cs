using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// An authentication token and the scheme it is sent with. <c>Token</c> is kept out of JSON, so a round trip drops
/// it; a credential is resolved fresh for each scan. <c>Username</c> is the basic-auth username, which PAT feeds
/// ignore but Artifactory and Nexus check. <c>KeyHeader</c>, when set, replaces
/// <see cref="DefaultApiKeyHeaderName"/> for an <see cref="CredentialScheme.ApiKey"/> token.
/// </summary>
public sealed record AuthCredential(
    [property: JsonIgnore] string? Token,
    CredentialScheme Scheme,
    string Username = "",
    string? KeyHeader = null)
{
    /// <summary>
    /// The API-key header NuGet feeds such as MyGet and BaGet expect. The runtime does not strip it on a
    /// cross-origin redirect, so credentialed clients use <see cref="CredentialRedirectHandler"/>.
    /// </summary>
    internal const string DefaultApiKeyHeaderName = "X-NuGet-ApiKey";

    /// <summary>No credential, for anonymous sources.</summary>
    public static AuthCredential None { get; } = new(null, CredentialScheme.None);

    /// <summary>Whether there is nothing to send: no token, or no scheme to send it with.</summary>
    [JsonIgnore]
    public bool IsAnonymous => Token is null || Scheme == CredentialScheme.None;

#pragma warning disable IDE0051 // The generated ToString calls it, which the analyzer cannot see.
    private bool PrintMembers(StringBuilder builder)
#pragma warning restore IDE0051
    {
        builder.Append("Token = ").Append(Token is null ? "null" : "***");
        builder.Append(", Scheme = ").Append(Scheme);
        builder.Append(", Username = ").Append(Username.Length == 0 ? string.Empty : "***");
        builder.Append(", KeyHeader = ").Append(KeyHeader);
        return true;
    }

    /// <summary>
    /// Adds the auth header for <see cref="Scheme"/> to <paramref name="request"/>. Does nothing when
    /// <see cref="IsAnonymous"/>.
    /// </summary>
    public void ApplyTo(HttpRequestMessage request)
    {
        if (IsAnonymous)
            return;

        switch (Scheme)
        {
            case CredentialScheme.BasicPassword:
                var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(Username + ":" + Token));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
                break;

            case CredentialScheme.BearerToken:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
                break;

            case CredentialScheme.ApiKey:
                request.Headers.Add(KeyHeader ?? DefaultApiKeyHeaderName, Token);
                break;
        }
    }
}
