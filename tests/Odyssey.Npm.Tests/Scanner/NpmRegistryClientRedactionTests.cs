using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmRegistryClientRedactionTests
{
    private const string AuthenticatedRegistry = "https://svc:s3cr3t@nexus.corp/npm/";

    [Test]
    public async Task GetFullPackumentAsync_NeverLogsTheFeedCredential()
    {
        var (client, logger) = CreateClient(
            new FakeNpmHttpHandler().AddResponse("lodash", """{"name":"lodash"}"""));

        await client.GetFullPackumentAsync(
            AuthenticatedRegistry, "lodash", AuthCredential.None, CancellationToken.None);

        await AssertNoEntryLeaks(logger);
    }

    [Test]
    public async Task GetAbbreviatedPackumentAsync_NeverLogsTheFeedCredential()
    {
        var (client, logger) = CreateClient(
            new FakeNpmHttpHandler().AddResponse("lodash", """{"name":"lodash"}"""));

        await client.GetAbbreviatedPackumentAsync(
            AuthenticatedRegistry, "lodash", AuthCredential.None, CancellationToken.None);

        await AssertNoEntryLeaks(logger);
    }

    [Test]
    public async Task GetFullPackumentAsync_WhenPackageIsMissing_NeverLogsTheFeedCredential()
    {
        var (client, logger) = CreateClient(new FakeNpmHttpHandler());

        await client.GetFullPackumentAsync(
            AuthenticatedRegistry, "missing", AuthCredential.None, CancellationToken.None);

        await AssertNoEntryLeaks(logger);
    }

    [Test]
    public async Task LogsStillNameTheFeedHost_SoTheyRemainDiagnostic()
    {
        var (client, logger) = CreateClient(
            new FakeNpmHttpHandler().AddResponse("lodash", """{"name":"lodash"}"""));

        await client.GetFullPackumentAsync(
            AuthenticatedRegistry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(logger.Entries.Select(e => e.Message).Any(m => m.Contains("nexus.corp")))
            .IsTrue();
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task GetFullPackumentAsync_RelativeSegmentPackageId_ReturnsNullAndSendsNoRequest(
        string packageId)
    {
        var handler = new FakeNpmHttpHandler();
        var (client, _) = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(
            "https://registry.npmjs.org", packageId, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull().Because("throwing would fail the whole registry source; one crafted manifest entry must only be skipped");
        await Assert.That(handler.RequestLog).IsEmpty();
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task GetAbbreviatedPackumentAsync_RelativeSegmentPackageId_ReturnsNullAndSendsNoRequest(
        string packageId)
    {
        var handler = new FakeNpmHttpHandler();
        var (client, _) = CreateClient(handler);

        var result = await client.GetAbbreviatedPackumentAsync(
            "https://registry.npmjs.org", packageId, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.RequestLog).IsEmpty();
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task GetVersionMetadataAsync_RelativeSegmentVersion_ReturnsNullAndSendsNoRequest(
        string version)
    {
        var handler = new FakeNpmHttpHandler();
        var (client, _) = CreateClient(handler);

        var result = await client.GetVersionMetadataAsync(
            "https://registry.npmjs.org", "lodash", version, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.RequestLog).IsEmpty();
    }

    private static async Task AssertNoEntryLeaks(CapturingLogger<NpmRegistryClient> logger)
    {
        foreach (var (_, message, _) in logger.Entries)
        {
            await Assert.That(message).DoesNotContain("s3cr3t");
            await Assert.That(message).DoesNotContain("svc:");
        }
    }

    private static (NpmRegistryClient Client, CapturingLogger<NpmRegistryClient> Logger) CreateClient(
        FakeNpmHttpHandler handler)
    {
        var logger = new CapturingLogger<NpmRegistryClient>();
        var client = new NpmRegistryClient(
            new HttpClient(handler), logger, Options.Create(new NpmScannerOptions()));

        return (client, logger);
    }
}
