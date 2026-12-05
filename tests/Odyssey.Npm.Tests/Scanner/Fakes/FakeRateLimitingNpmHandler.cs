using System.Net;
using System.Text;

namespace Odyssey.Npm.Scanner.Tests.Fakes;

/// <summary>Fails the first requests with a given status, then answers 200 with the given body.</summary>
/// <remarks>
/// <paramref name="retryAfterSeconds"/> goes on the failures as <c>Retry-After</c> ("0" avoids real
/// delays); <paramref name="rateLimitRemainingValue"/> goes on every response as
/// <c>X-RateLimit-Remaining</c>.
/// </remarks>
internal sealed class FakeRateLimitingNpmHandler(
    HttpStatusCode failStatusCode,
    int failCount,
    string successBody,
    string? retryAfterSeconds = null,
    string? rateLimitRemainingValue = null) : HttpMessageHandler
{
    private readonly HttpStatusCode _failStatusCode = failStatusCode;
    private readonly int _failCount = failCount;
    private readonly string _successBody = successBody;
    private readonly string? _retryAfterSeconds = retryAfterSeconds;
    private readonly string? _rateLimitRemainingValue = rateLimitRemainingValue;
    private int _callCount;

    public int TotalCallCount => _callCount;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var callNum = Interlocked.Increment(ref _callCount);

        if (callNum <= _failCount)
        {
            var errorResponse = new HttpResponseMessage(_failStatusCode)
            {
                Content = new StringContent($"Simulated {(int)_failStatusCode}")
            };

            if (_retryAfterSeconds is not null)
                errorResponse.Headers.TryAddWithoutValidation("Retry-After", _retryAfterSeconds);

            if (_rateLimitRemainingValue is not null)
                errorResponse.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", _rateLimitRemainingValue);

            return Task.FromResult(errorResponse);
        }

        var successResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_successBody, Encoding.UTF8, "application/json")
        };

        if (_rateLimitRemainingValue is not null)
            successResponse.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", _rateLimitRemainingValue);

        return Task.FromResult(successResponse);
    }
}
