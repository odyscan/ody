using System.Text;
using System.Text.Json;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class AuthCredentialTests
{
    [Test]
    public async Task None_HasNullTokenAndNoneScheme()
    {
        var credential = AuthCredential.None;

        await Assert.That(credential.Token).IsNull();
        await Assert.That(credential.Scheme).IsEqualTo(CredentialScheme.None);
    }

    [Test]
    public async Task ApplyTo_NoneScheme_DoesNotSetAuthorizationHeader()
    {
        var credential = AuthCredential.None;
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        await Assert.That(request.Headers.Authorization).IsNull();
    }

    [Test]
    public async Task ApplyTo_NullToken_DoesNotSetAuthorizationHeader()
    {
        var credential = new AuthCredential(null, CredentialScheme.BearerToken);
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        await Assert.That(request.Headers.Authorization).IsNull();
    }

    [Test]
    public async Task ApplyTo_BearerToken_SetsBearerAuthorizationHeader()
    {
        var credential = new AuthCredential("my-token", CredentialScheme.BearerToken);
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        await Assert.That(request.Headers.Authorization).IsNotNull();
        await Assert.That(request.Headers.Authorization!.Scheme).IsEqualTo("Bearer");
        await Assert.That(request.Headers.Authorization!.Parameter).IsEqualTo("my-token");
    }

    [Test]
    public async Task ApplyTo_BasicPassword_SetsBasicAuthorizationHeader()
    {
        var credential = new AuthCredential("secret", CredentialScheme.BasicPassword);
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        await Assert.That(request.Headers.Authorization).IsNotNull();
        await Assert.That(request.Headers.Authorization!.Scheme).IsEqualTo("Basic");

        var decoded = Encoding.UTF8.GetString(
            Convert.FromBase64String(request.Headers.Authorization!.Parameter!));
        await Assert.That(decoded).IsEqualTo(":secret");
    }

    [Test]
    public async Task ApplyTo_BasicPasswordWithUsername_EncodesUsernameColonPassword()
    {
        var credential = new AuthCredential("secret", CredentialScheme.BasicPassword, "ci");
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        var decoded = Encoding.UTF8.GetString(
            Convert.FromBase64String(request.Headers.Authorization!.Parameter!));
        await Assert.That(decoded).IsEqualTo("ci:secret");
    }

    [Test]
    public async Task ApplyTo_ApiKey_SetsXNuGetApiKeyHeader()
    {
        var credential = new AuthCredential("api-key-value", CredentialScheme.ApiKey);
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        await Assert.That(request.Headers.Contains("X-NuGet-ApiKey")).IsTrue();
        await Assert.That(request.Headers.GetValues("X-NuGet-ApiKey").Single()).IsEqualTo("api-key-value");
    }

    [Test]
    public async Task ToString_DoesNotContainTokenOrUsername()
    {
        var credential = new AuthCredential("super-secret-token", CredentialScheme.BearerToken, "ci");

        var text = credential.ToString();

        await Assert.That(text).DoesNotContain("super-secret-token");
        await Assert.That(text).Contains("Token = ***");
        await Assert.That(text).Contains("Username = ***")
            .Because("the \"<PAT>:x-oauth-basic@host\" form puts the secret in the username");
        await Assert.That(text).Contains("BearerToken");
        await Assert.That(text).DoesNotContain("ci");
    }

    [Test]
    public async Task ToString_EmptyUsername_ShowsItAsAbsentNotRedacted()
    {
        var credential = new AuthCredential("t", CredentialScheme.BasicPassword);

        await Assert.That(credential.ToString()).Contains("Username = ,");
    }

    [Test]
    public async Task ToString_ShowsKeyHeader_ForDiagnostics()
    {
        var credential = new AuthCredential(
            "super-secret-token", CredentialScheme.ApiKey, KeyHeader: "X-Custom-ApiKey");

        var text = credential.ToString();

        await Assert.That(text).Contains("X-Custom-ApiKey");
        await Assert.That(text).DoesNotContain("super-secret-token");
    }

    [Test]
    public async Task ToString_NullToken_ShowsNullNotRedactionMarker()
    {
        var text = AuthCredential.None.ToString();

        await Assert.That(text).Contains("Token = null");
        await Assert.That(text).DoesNotContain("***");
    }

    [Test]
    public async Task JsonSerialize_OmitsToken()
    {
        var credential = new AuthCredential("super-secret-token", CredentialScheme.ApiKey);

        var json = JsonSerializer.Serialize(credential);

        await Assert.That(json).DoesNotContain("super-secret-token");
    }

    [Test]
    public async Task ApplyTo_ApiKeyWithCustomHeaderName_UsesOverride()
    {
        var credential = new AuthCredential(
            "api-key-value", CredentialScheme.ApiKey, KeyHeader: "X-Custom-ApiKey");
        var request = new HttpRequestMessage();

        credential.ApplyTo(request);

        await Assert.That(request.Headers.Contains("X-Custom-ApiKey")).IsTrue();
        await Assert.That(request.Headers.Contains("X-NuGet-ApiKey")).IsFalse();
        await Assert.That(request.Headers.GetValues("X-Custom-ApiKey").Single()).IsEqualTo("api-key-value");
    }
}
