using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Abstractions.Tests.Security.NetworkTrust;

public sealed class PublicAddressRefusalExtensionsTests
{
    [Test]
    public async Task IsPublicAddressRefusal_BareRefusal_IsTrue()
    {
        Exception refusal = new PublicAddressBlockedException("metadata.internal");

        await Assert.That(refusal.IsPublicAddressRefusal()).IsTrue();
    }

    [Test]
    public async Task IsPublicAddressRefusal_WrappedRefusal_IsTrue()
    {
        Exception wrapped = new HttpRequestException(
            "connect failed", new PublicAddressBlockedException("metadata.internal"));

        await Assert.That(wrapped.IsPublicAddressRefusal()).IsTrue()
            .Because("HttpClient wraps what the connect callback throws");
    }

    [Test]
    public async Task IsPublicAddressRefusal_RefusalNestedTwoDeep_IsTrue()
    {
        Exception nested = new InvalidOperationException(
            "outer",
            new HttpRequestException("connect failed", new PublicAddressBlockedException("metadata.internal")));

        await Assert.That(nested.IsPublicAddressRefusal()).IsTrue();
    }

    [Test]
    public async Task IsPublicAddressRefusal_RefusalInALaterAggregateBranch_IsTrue()
    {
        Exception aggregate = new AggregateException(
            new TimeoutException("first branch"),
            new PublicAddressBlockedException("metadata.internal"));

        await Assert.That(aggregate.IsPublicAddressRefusal()).IsTrue()
            .Because("InnerException alone shows only an AggregateException's first branch");
    }

    [Test]
    public async Task IsPublicAddressRefusal_UnrelatedFailure_IsFalse()
    {
        Exception unrelated = new HttpRequestException("connection reset", new TimeoutException());

        await Assert.That(unrelated.IsPublicAddressRefusal()).IsFalse();
    }

    [Test]
    public async Task IsPublicAddressRefusal_HostResolutionFailure_IsFalse()
    {
        Exception resolutionFailure = new HttpRequestException(
            "connect failed", new HostResolutionFailedException("flaky.example.com"));

        await Assert.That(resolutionFailure.IsPublicAddressRefusal()).IsFalse()
            .Because("a failed lookup is transient, though it shares the base type and path");
    }
}
