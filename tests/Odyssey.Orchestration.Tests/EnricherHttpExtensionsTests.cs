using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.Tests;

/// <summary>
/// <see cref="EnricherHttpExtensions.RetryAfterHint"/> tells a blip worth retrying in this scan from a quota
/// that outlasts it. Each case <c>IsTransientFailure</c> tells apart must keep its retry time.
/// </summary>
public sealed class EnricherHttpExtensionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 08, 26, 12, 00, 00, TimeSpan.Zero);

    private static FakeTimeProvider Clock() => new(Now);

    private static HttpResponseMessage Response(HttpStatusCode status, params (string Name, string Value)[] headers)
    {
        var response = new HttpResponseMessage(status);
        foreach (var (name, value) in headers)
            response.Headers.TryAddWithoutValidation(name, value);
        return response;
    }

    [Test]
    public async Task ThrowIfTransient_ForASecondaryLimit_ThrowsCarryingTheStatedWait()
    {
        using var response = Response(HttpStatusCode.Forbidden, ("Retry-After", "60"));

        var thrown = await Assert
            .That(() => response.ThrowIfTransient(
                AuthCredential.None, NullLogger.Instance, "owner/repo", Clock()))
            .Throws<TransientHttpRequestException>();

        await Assert.That(thrown!.RetryAfter).IsEqualTo(Now.AddSeconds(60))
            .Because("without the hint, the next attempt lands inside the wait GitHub asked for");
        await Assert.That(thrown.Message).Contains("owner/repo");
    }

    [Test]
    public async Task ThrowIfTransient_ForAGenuineForbidden_DoesNotThrow()
    {
        using var response = Response(HttpStatusCode.Forbidden);

        response.ThrowIfTransient(AuthCredential.None, NullLogger.Instance, "owner/repo", Clock());

        await Assert.That(response.IsTransientFailure()).IsFalse()
            .Because("a 403 with no rate-limit signal is a denial, and retrying it would never end");
    }

    [Test]
    public async Task RetryAfterHint_ForAPlain5xx_IsNull()
    {
        using var response = Response(HttpStatusCode.BadGateway);

        await Assert.That(response.RetryAfterHint(Clock())).IsNull()
            .Because("no stated wait is the caller's cue to try again now");
    }

    [Test]
    public async Task RetryAfterHint_ForASecondaryLimit_IsTheStatedWaitFromNow()
    {
        using var response = Response(HttpStatusCode.Forbidden, ("Retry-After", "60"));

        await Assert.That(response.RetryAfterHint(Clock())).IsEqualTo(Now.AddSeconds(60));
    }

    [Test]
    public async Task RetryAfterHint_ForAnExhaustedQuota_IsTheResetInstant()
    {
        var reset = Now.AddMinutes(30);
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("X-RateLimit-Remaining", "0"),
            ("X-RateLimit-Reset", reset.ToUnixTimeSeconds().ToString()));

        await Assert.That(response.RetryAfterHint(Clock())).IsEqualTo(reset);
    }

    [Test]
    public async Task RetryAfterHint_WhenQuotaRemains_IgnoresTheResetHeader()
    {
        using var response = Response(
            HttpStatusCode.BadGateway,
            ("X-RateLimit-Remaining", "4999"),
            ("X-RateLimit-Reset", Now.AddMinutes(30).ToUnixTimeSeconds().ToString()));

        await Assert.That(response.RetryAfterHint(Clock())).IsNull()
            .Because("GitHub sends X-RateLimit-Reset on every response, so reading it would park a healthy source over one bad gateway");
    }

    [Test]
    public async Task RetryAfterHint_PrefersTheStatedWaitOverTheQuotaReset()
    {
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("Retry-After", "30"),
            ("X-RateLimit-Remaining", "0"),
            ("X-RateLimit-Reset", Now.AddMinutes(45).ToUnixTimeSeconds().ToString()));

        await Assert.That(response.RetryAfterHint(Clock())).IsEqualTo(Now.AddSeconds(30))
            .Because("a secondary limit sends both headers, and Retry-After says directly when to come back");
    }

    [Test]
    public async Task RetryAfterHint_ForAnUnparseableReset_IsNull()
    {
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("X-RateLimit-Remaining", "0"),
            ("X-RateLimit-Reset", "soon"));

        await Assert.That(response.RetryAfterHint(Clock())).IsNull();
    }

    [Test]
    [Arguments("99999999999999")]
    [Arguments("-99999999999999")]
    public async Task RetryAfterHint_ForAResetOutsideTheRepresentableRange_IsNull(string reset)
    {
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("X-RateLimit-Remaining", "0"),
            ("X-RateLimit-Reset", reset));

        await Assert.That(response.RetryAfterHint(Clock())).IsNull()
            .Because("long.TryParse accepts these, then FromUnixTimeSeconds throws while the failure is being reported");
    }

    [Test]
    public async Task RetryAfterHint_ForAnAbsurdlyDistantStatedWait_IsCappedAtAnHour()
    {
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("Retry-After", new DateTimeOffset(9999, 01, 01, 0, 0, 0, TimeSpan.Zero).ToString("R")));

        await Assert.That(response.RetryAfterHint(Clock())).IsEqualTo(Now.AddHours(1))
            .Because("the server picks this value, and uncapped one header would silence the source for the whole scan");
    }

    [Test]
    public async Task RetryAfterHint_ForAnAbsurdlyDistantQuotaReset_IsCappedAtAnHour()
    {
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("X-RateLimit-Remaining", "0"),
            ("X-RateLimit-Reset", Now.AddDays(400).ToUnixTimeSeconds().ToString()));

        await Assert.That(response.RetryAfterHint(Clock())).IsEqualTo(Now.AddHours(1));
    }

    [Test]
    public async Task RetryAfterHint_ForAWaitInsideTheCeiling_IsLeftAlone()
    {
        using var response = Response(
            HttpStatusCode.Forbidden,
            ("X-RateLimit-Remaining", "0"),
            ("X-RateLimit-Reset", Now.AddMinutes(45).ToUnixTimeSeconds().ToString()));

        await Assert.That(response.RetryAfterHint(Clock())).IsEqualTo(Now.AddMinutes(45));
    }
}
