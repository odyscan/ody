using Odyssey.Abstractions.Scanner;

namespace Odyssey.Abstractions.Tests;

public sealed class TransientHttpRequestExceptionTests
{
    [Test]
    public async Task RetryAfter_WhenTheThrowSiteSaysNothing_IsNull()
    {
        var ex = new TransientHttpRequestException("transient");

        await Assert.That(ex.RetryAfter).IsNull();
    }

    [Test]
    public async Task RetryAfter_IsCarriedFromTheThrowSite()
    {
        var until = DateTimeOffset.UtcNow.AddMinutes(42);

        var ex = new TransientHttpRequestException("rate-limited", retryAfter: until);

        await Assert.That(ex.RetryAfter).IsEqualTo(until);
    }

    [Test]
    public async Task InnerException_StillBindsPositionally()
    {
        var inner = new HttpRequestException("reset by peer");

        var ex = new TransientHttpRequestException("transient", inner);

        await Assert.That(ex.InnerException).IsEqualTo(inner);
        await Assert.That(ex.RetryAfter).IsNull();
    }
}
