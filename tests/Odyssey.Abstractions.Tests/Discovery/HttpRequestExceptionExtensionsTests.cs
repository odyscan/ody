using System.Net;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class HttpRequestExceptionExtensionsTests
{
    [Test]
    [Arguments(HttpStatusCode.Unauthorized, true)]
    [Arguments(HttpStatusCode.Forbidden, true)]
    [Arguments(HttpStatusCode.NotFound, false)]
    [Arguments(null, false)]
    public async Task IsAuthRefusal_IsTrueOnlyFor401And403(HttpStatusCode? status, bool expected)
    {
        var exception = new HttpRequestException("refused", inner: null, status);

        await Assert.That(exception.IsAuthRefusal).IsEqualTo(expected);
    }
}
