using Odyssey.Abstractions.Advisories;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>Returns a fixed <see cref="AdvisoryLookup"/> and records the last query.</summary>
internal sealed class FakeSecurityAdvisoryProvider(AdvisoryLookup result, Exception? failure = null)
    : ISecurityAdvisoryProvider
{
    /// <summary>Breaks the never-throws contract.</summary>
    public static FakeSecurityAdvisoryProvider Throwing =>
        new(AdvisoryLookup.Clean, new InvalidOperationException("provider bug"));

    /// <summary>A new instance on each access, so parallel tests never share <see cref="LastQuery"/>.</summary>
    public static FakeSecurityAdvisoryProvider Clean => new(AdvisoryLookup.Clean);

    public (string Ecosystem, string Identifier, string Version)? LastQuery { get; private set; }

    public Task<AdvisoryLookup> GetAdvisoriesAsync(
        string ecosystem, string identifier, string version, Guid? integrationId, CancellationToken cancellationToken)
    {
        LastQuery = (ecosystem, identifier, version);
        return failure is null ? Task.FromResult(result) : Task.FromException<AdvisoryLookup>(failure);
    }
}
