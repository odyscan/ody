namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>How a credential's secret is sent.</summary>
public enum CredentialScheme
{
    None = 0,
    BearerToken = 1,
    BasicPassword = 2,
    ApiKey = 3
}
