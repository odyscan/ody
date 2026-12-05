using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner.Tests.Fakes;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorTests
{
    [Test]
    public async Task DetectVersionsAsync_WithNullPackageId_ReturnsEmptyWithoutHttpCall()
    {
        var handler = new FakeNpmHttpHandler();
        var detector = CreateDetector(handler);
        var source = new SourceDescriptor(ScanSourceType.Npm, Registry, AuthCredential.None, PackageId: null);

        var result = (await detector.DetectVersionsAsync(source, MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result).IsEmpty();
        await Assert.That(handler.RequestLog).IsEmpty();
    }

    [Test]
    public async Task DetectVersionsAsync_WithWhitespacePackageId_ReturnsEmpty()
    {
        var handler = new FakeNpmHttpHandler();
        var detector = CreateDetector(handler);
        var source = new SourceDescriptor(ScanSourceType.Npm, Registry, AuthCredential.None, PackageId: "  ");

        var result = (await detector.DetectVersionsAsync(source, MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task DetectVersionsAsync_WhenPackageNotFound_ReturnsEmpty()
    {
        var handler = new FakeNpmHttpHandler();
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource("nonexistent"), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result).IsEmpty();
    }
    [Test]
    public async Task DetectVersionsAsync_WithValidPackument_ReturnsAllVersions()
    {
        var json = MakePackumentJson(
            ("1.0.0", null, null, null),
            ("2.0.0", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(2);
    }

    [Test]
    public async Task DetectVersionsAsync_MapsVersionString()
    {
        var json = MakePackumentJson(("4.17.21", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Version).IsEqualTo("4.17.21");
    }

    [Test]
    public async Task DetectVersionsAsync_MapsPublishedAtFromTimeMap()
    {
        var json = MakePackumentJson(("4.17.21", "2021-02-20T15:42:16.891Z", null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].ReleasedAt).IsNotNull();
        await Assert.That(result[0].ReleasedAt!.Value.Year).IsEqualTo(2021);
    }

    [Test]
    [Arguments("\"repository\":\"npm/security-holder\"")]
    [Arguments("\"repository\":[\"git://github.com/x/y.git\"]")]
    [Arguments("\"keywords\":\"cli\"")]
    [Arguments("\"keywords\":[\"cli\",1]")]
    [Arguments("\"maintainers\":[\"Jane <jane@example.com>\"]")]
    [Arguments("\"dist-tags\":{\"latest\":\"1.0.0\",\"beta\":1}")]
    [Arguments("\"description\":[\"Utilities\"]")]
    [Arguments("\"homepage\":[\"https://lodash.com\"]")]
    public async Task DetectVersionsAsync_TopLevelFieldInAnOddShape_StillReadsTheVersions(string field)
    {
        var json = "{\"name\":\"lodash\"," + field + ","
            + "\"versions\":{\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\"}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Single().Version).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task DetectVersionsAsync_TimeMapWithAnUnpublishedObject_ReadsThePublishDates()
    {
        var json = "{\"name\":\"lodash\","
            + "\"time\":{\"1.0.0\":\"2021-02-20T15:42:16.891Z\",\"unpublished\":{\"time\":\"2022-01-01T00:00:00.000Z\",\"versions\":[\"0.9.0\"]}},"
            + "\"versions\":{\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\"}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Single().ReleasedAt!.Value.Year).IsEqualTo(2021);
    }
}
