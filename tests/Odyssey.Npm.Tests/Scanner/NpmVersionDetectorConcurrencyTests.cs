using Odyssey.Npm.Scanner.Tests.Fakes;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorConcurrencyTests
{
    [Test]
    public async Task DetectVersionsAsync_Incremental_FetchesNoMoreDocumentsAtOnceThanTheLimit()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "4.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0", "4.0.0"]);
        var fake = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"))
            .AddResponse("lodash/4.0.0", MakeVersionDocumentJson("4.0.0"));
        var handler = new InFlightCountingHandler(fake);
        var detector = CreateDetector(handler, options: new NpmScannerOptions { MaxConcurrentRequests = 1 });
        using var hangGuard = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), hangGuard.Token)).Versions;

        await Assert.That(result.Where(v => !v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["2.0.0", "3.0.0", "4.0.0"]);
        await Assert.That(handler.MaxVersionDocumentsInFlight).IsEqualTo(1);
    }

    private sealed class InFlightCountingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private readonly Lock _gate = new();
        private int _inFlight;

        public int MaxVersionDocumentsInFlight { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsoluteUri.Contains("lodash/", StringComparison.Ordinal) != true)
                return await base.SendAsync(request, cancellationToken);

            lock (_gate)
                MaxVersionDocumentsInFlight = Math.Max(MaxVersionDocumentsInFlight, ++_inFlight);
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
                return await base.SendAsync(request, cancellationToken);
            }
            finally
            {
                lock (_gate)
                    _inFlight--;
            }
        }
    }
}
