using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Advisories.Tests;

/// <summary>The OSV query span sits on the project's source, which the platform hosts export.</summary>
public sealed class OsvAdvisoryClientTelemetryTests
{
    [Test]
    public async Task QueryAsync_EmitsTheQuerySpan_OnTheOrchestrationSource()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", """{"results":[{"vulns":[]}]}""");
        var client = new OsvAdvisoryClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.osv.dev/") },
            NullLogger<OsvAdvisoryClient>.Instance,
            null);
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        using var parent = new Activity("osv.test").Start();

        await client.QueryAsync([new OsvAdvisoryQuery("npm", "lodash", "4.17.20")], CancellationToken.None);

        var span = spans.Single(a => a.ParentSpanId == parent.SpanId && a.OperationName == "osv.advisory.query");
        await Assert.That(span.GetTagItem("osv.query.count")).IsEqualTo(1);
    }
}
