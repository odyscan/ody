using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class AuthCredentialScopeExtensionsTests
{
    private const string Token = "super-secret-token";
    private static readonly AuthCredential ApiKeyCredential = new(Token, CredentialScheme.ApiKey);
    private static readonly Uri Origin = new("https://feed.internal/v3/index.json");

    [Test]
    public async Task ScopedTo_SameOriginTarget_KeepsCredentialWithoutLoggingOrDenial()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();

        var result = ApiKeyCredential.ScopedTo(new Uri("https://feed.internal/registrations/pkg.json"), Origin, logger);

        await Assert.That(result).IsEqualTo(ApiKeyCredential);
        await Assert.That(logger.Entries).IsEmpty()
            .Because("every withhold logs, so no log means no denial; the shared counter would flake under parallel tests");
    }

    [Test]
    public async Task ScopedTo_OffOriginTarget_WithholdsCredentialLogsDebugAndCountsOffOrigin()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();
        var reasons = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialAttachDenials);
        using (reasons)
        {
            var result = ApiKeyCredential.ScopedTo(new Uri("https://evil.example/catalog.json"), Origin, logger);

            await Assert.That(result).IsEqualTo(AuthCredential.None);
        }

        await Assert.That(reasons).Contains("off_origin");
        await Assert.That(logger.Debugs).IsNotEmpty();
        await Assert.That(logger.Debugs.All(m => !m.Contains(Token))).IsTrue();
    }

    [Test]
    public async Task ScopedTo_NullOrigin_FailsClosedLogsWarningAndCountsNoOrigin()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();
        var reasons = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialAttachDenials);
        using (reasons)
        {
            var result = ApiKeyCredential.ScopedTo(new Uri("https://feed.internal/registrations/pkg.json"), null, logger);

            await Assert.That(result).IsEqualTo(AuthCredential.None);
        }

        await Assert.That(reasons).Contains("no_origin");
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task ScopedTo_NullOrigin_NamesTheTargetHostInTheWarning()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();

        ApiKeyCredential.ScopedTo(new Uri("https://feed.internal/registrations/pkg.json"), null, logger);

        await Assert.That(logger.Warnings.Single()).Contains("feed.internal");
    }

    /// <summary>The warning names the target's host, which a missing or relative target does not have.</summary>
    [Test]
    [Arguments(null)]
    [Arguments("/registrations/pkg.json")]
    public async Task ScopedTo_NullOriginAndNoAbsoluteTarget_WithholdsTheCredentialWithoutThrowing(string? target)
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();
        var targetUri = target is null ? null : new Uri(target, UriKind.Relative);

        var result = ApiKeyCredential.ScopedTo(targetUri, null, logger);

        await Assert.That(result).IsEqualTo(AuthCredential.None);
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task ScopedTo_NonAbsoluteOrigin_FailsClosedAndCountsNoOrigin()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();
        var reasons = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialAttachDenials);
        using (reasons)
        {
            var result = ApiKeyCredential.ScopedTo(
                new Uri("https://feed.internal/pkg.json"), new Uri("/v3/index.json", UriKind.Relative), logger);

            await Assert.That(result).IsEqualTo(AuthCredential.None);
        }

        await Assert.That(reasons).Contains("no_origin");
    }

    [Test]
    public async Task ScopedTo_NonAbsoluteTarget_FailsClosedLogsWarningAndCountsInvalidTarget()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();
        var reasons = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialAttachDenials);
        using (reasons)
        {
            var result = ApiKeyCredential.ScopedTo(new Uri("not-a-url", UriKind.Relative), Origin, logger);

            await Assert.That(result).IsEqualTo(AuthCredential.None);
        }

        await Assert.That(reasons).Contains("invalid_target");
        await Assert.That(logger.Warnings).IsNotEmpty();
    }

    [Test]
    public async Task ScopedTo_AnonymousCredential_PassesThroughWithoutLoggingOrDenial()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();

        var result = AuthCredential.None.ScopedTo(new Uri("https://evil.example/x"), Origin, logger);

        await Assert.That(result).IsEqualTo(AuthCredential.None);
        await Assert.That(logger.Entries).IsEmpty().Because("every withhold logs, so no log means no denial");
    }

    [Test]
    public async Task ScopedTo_CleartextPublicTarget_WithholdsCredentialAndCountsCleartext()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();
        var reasons = MeterOutcomeCapture.ForOutcomeTag(OdysseyMetrics.CredentialAttachDenials);
        using (reasons)
        {
            var result = ApiKeyCredential.ScopedTo(
                new Uri("http://feed.example.com/v3/index.json"),
                new Uri("http://feed.example.com/v3/index.json"),
                logger);

            await Assert.That(result).IsEqualTo(AuthCredential.None)
                .Because("the target is on the same origin, so the off-origin check does not catch it");
        }

        await Assert.That(reasons).Contains("cleartext");
        await Assert.That(logger.Warnings).IsNotEmpty();
        await Assert.That(logger.Warnings.All(m => !m.Contains(Token))).IsTrue();
    }

    [Test]
    [Arguments("http://10.20.0.5:8081/v3/index.json")]
    [Arguments("http://localhost:4873/-/all")]
    [Arguments("http://127.0.0.1:4873/-/all")]
    [Arguments("http://[::1]:4873/-/all")]
    public async Task ScopedTo_CleartextInternalTarget_KeepsTheCredential(string target)
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();

        var result = ApiKeyCredential.ScopedTo(new Uri(target), new Uri(target), logger);

        await Assert.That(result).IsEqualTo(ApiKeyCredential)
            .Because("plain http on the user's own network, such as an on-prem Nexus, keeps its token");
        await Assert.That(logger.Entries).IsEmpty();
    }

    [Test]
    public async Task ScopedTo_CleartextNamedHost_WithholdsTheCredential()
    {
        var logger = new CapturingLogger<AuthCredentialScopeExtensionsTests>();

        var result = ApiKeyCredential.ScopedTo(
            new Uri("http://nexus.corp/repository/nuget/index.json"),
            new Uri("http://nexus.corp/repository/nuget/index.json"),
            logger);

        await Assert.That(result).IsEqualTo(AuthCredential.None)
            .Because("a DNS name counts as public, even one that resolves internally");
    }

    [Test]
    public async Task ScopedTo_NullLogger_Throws()
    {
        await Assert.That(() => ApiKeyCredential.ScopedTo(new Uri("https://feed.internal/x"), Origin, null!))
            .Throws<ArgumentNullException>();
    }
}
