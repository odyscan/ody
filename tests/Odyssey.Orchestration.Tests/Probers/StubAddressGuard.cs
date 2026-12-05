using System.Net;
using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

internal sealed class StubAddressGuard(Func<string, CancellationToken, Task<bool>> isPublicUrl)
    : IPublicAddressGuard
{
    private readonly List<ScreeningLevel> _levels = [];

    public IReadOnlyList<ScreeningLevel> Levels
    {
        get { lock (_levels) return [.. _levels]; }
    }

    public async ValueTask<bool> SurvivesScreeningAsync(
        string url, ScreeningLevel level, CancellationToken cancellationToken)
    {
        lock (_levels)
            _levels.Add(level);

        return await isPublicUrl(url, cancellationToken);
    }

    public async ValueTask<AddressScreeningVerdict> ScreenAsync(
        string host, ScreeningLevel level, CancellationToken cancellationToken)
    {
        lock (_levels)
            _levels.Add(level);

        return await isPublicUrl(host, cancellationToken)
            ? new AddressScreeningVerdict(
                AddressScreeningOutcome.Allowed, [IPAddress.Parse("93.184.216.34")])
            : new AddressScreeningVerdict(AddressScreeningOutcome.Blocked, []);
    }
}
