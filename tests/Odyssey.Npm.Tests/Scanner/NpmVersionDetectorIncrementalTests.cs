using System.Net;
using Odyssey.Npm.Scanner.Tests.Fakes;
using Odyssey.Tests.Common;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorIncrementalTests
{
    [Test]
    public async Task DetectVersionsAsync_Incremental_UsesAbbreviatedPackumentNotFullPackument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var versionDocJson = MakeVersionDocumentJson("2.0.0");
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", versionDocJson);
        var detector = CreateDetector(handler);

        await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None);

        var hasAbbrRequest = handler.RequestLog.Any(r =>
            r.Accept?.Contains("vnd.npm.install-v1+json", StringComparison.OrdinalIgnoreCase) == true);
        await Assert.That(hasAbbrRequest).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_Incremental_FetchesDocumentsForVersionsSemverAboveTheFloor()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(FetchedVersions(handler)).IsEquivalentTo(["2.0.0", "3.0.0"]);
        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["2.0.0", "3.0.0", "1.0.0"]).Because("1.0.0 comes back thin, from the abbreviated packument");
    }

    [Test]
    public async Task DetectVersionsAsync_Incremental_PassesOnTheHomepage()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["2.0.0"]), acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", """{"name":"lodash","version":"2.0.0","homepage":"https://lodash.test/"}""");

        var result = (await CreateDetector(handler).DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single().Homepage).IsEqualTo("https://lodash.test/");
    }

    [Test]
    public async Task DetectVersionsAsync_Incremental_FetchesPerVersionMetadataForEachNewVersion()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var detector = CreateDetector(handler);

        await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None);

        var versionMetadataRequests = handler.RequestLog
            .Where(r => r.Url.Contains("lodash/") &&
                        !r.Url.EndsWith("lodash/", StringComparison.Ordinal) &&
                        (r.Accept is null || !r.Accept.Contains("vnd.npm.install-v1+json", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        await Assert.That(versionMetadataRequests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalWhenTheFloorIsNotListed_EveryVersionAboveItIsNew()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/1.0.0", MakeVersionDocumentJson("1.0.0"))
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("0.9.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(2);
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalFloorIsABackportPublishedAfterANewerMajor_EveryVersionAboveItIsNew()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "7.1.0",
            versions: ["6.3.0", "7.0.0", "7.1.0", "6.3.1"],
            time: [
                ("6.3.0", "2022-01-01T00:00:00.000Z"),
                ("7.0.0", "2023-01-01T00:00:00.000Z"),
                ("7.1.0", "2023-06-01T00:00:00.000Z"),
                ("6.3.1", "2024-01-01T00:00:00.000Z")]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/7.0.0", MakeVersionDocumentJson("7.0.0"))
            .AddResponse("lodash/7.1.0", MakeVersionDocumentJson("7.1.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("6.3.1"), CancellationToken.None)).Versions;

        await Assert.That(result.Where(v => !v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["7.0.0", "7.1.0"]).Because("a publish-time cursor dropped every release published before a late backport on an older line");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalOlderLineVersionPublishedAfterTheFloor_IsARestatementCandidate()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "4.0.1",
            versions: ["1.1.11", "4.0.1", "1.1.12"],
            time: [
                ("1.1.11", "2018-01-01T00:00:00.000Z"),
                ("4.0.1", "2024-01-01T00:00:00.000Z"),
                ("1.1.12", "2025-01-01T00:00:00.000Z")]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/1.1.12", MakeVersionDocumentJson("1.1.12"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("4.0.1"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "1.1.12").IsRestatementCandidate).IsTrue().Because("a release on an older line, published after the floor, is still below it by semver");
        await Assert.That(FetchedVersions(handler)).IsEmpty();
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalBackport_ComesBackWithItsWholeDocumentAndDate()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "4.0.1", versions: ["1.0.0", "1.1.11", "4.0.1", "1.1.12"]);
        var fullJson = MakePackumentJson(
            ("1.0.0", "2016-01-01T00:00:00.000Z", null, null),
            ("1.1.11", "2018-01-01T00:00:00.000Z", null, null),
            ("4.0.1", "2024-01-01T00:00:00.000Z", null, null),
            ("1.1.12", "2025-01-02T03:04:05.000Z", null, "MIT"));
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddFullPackument("lodash", fullJson);
        var detector = CreateDetector(handler);
        var context = MakeContext("4.0.1") with { HeldVersions = ["1.1.11", "4.0.1"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        var backport = result.Single(v => v.Version == "1.1.12");
        await Assert.That(backport.IsRestatementCandidate).IsTrue().Because("a backport is recorded as a new version is, so it needs a new version's whole document and date");
        await Assert.That(NpmVersionMetadataBag.License(Bag(backport))).IsEqualTo("MIT");
        await Assert.That(backport.ReleasedAt).IsEqualTo(new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        await Assert.That(FetchedVersions(handler)).IsEmpty();
    }

    [Test]
    public async Task DetectVersionsAsync_Incremental_NewAndAwaitedVersionsTakeTheirDatesFromTheFullPackument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "3.0.0", versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var fullJson = MakePackumentJson(
            ("1.0.0", "2020-01-01T00:00:00.000Z", null, null),
            ("2.0.0", "2021-01-01T00:00:00.000Z", null, null),
            ("3.0.0", "2022-03-04T05:06:07.000Z", null, null));
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/1.0.0", MakeVersionDocumentJson("1.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"))
            .AddFullPackument("lodash", fullJson);
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "3.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2022, 3, 4, 5, 6, 7, DateTimeKind.Utc)).Because("the abbreviated packument has no dates, so the full packument is the only place they come from");
        await Assert.That(result.Single(v => v.Version == "1.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await Assert.That(FullPackumentRequests(handler)).IsEqualTo(1);
    }

    [Test]
    public async Task DetectVersionsAsync_Incremental_ReadsEveryVersionFromTheFullPackument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "3.0.0", versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddFullPackument("lodash", MakePackumentJson(
                ("1.0.0", "2020-01-01T00:00:00.000Z", null, "MIT"),
                ("2.0.0", "2021-01-01T00:00:00.000Z", null, "ISC"),
                ("3.0.0", "2022-01-01T00:00:00.000Z", null, "Apache-2.0")));
        var detector = CreateDetector(handler);
        var context = MakeContext("1.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => $"{v.Version} {NpmVersionMetadataBag.License(Bag(v))}"))
            .IsEquivalentTo(["1.0.0 MIT", "2.0.0 ISC", "3.0.0 Apache-2.0"]);
        await Assert.That(FetchedVersions(handler)).IsEmpty()
            .Because("a package with a thousand versions must not cost a thousand requests");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalVersionTheFullPackumentLacks_FetchesOnlyThatDocument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "3.0.0", versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"))
            .AddFullPackument("lodash", MakePackumentJson(("2.0.0", "2021-01-01T00:00:00.000Z", null, null)));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Where(v => !v.IsRestatementCandidate).Select(v => v.Version)).IsEquivalentTo(["2.0.0", "3.0.0"])
            .Because("a cached copy of the full packument may be older than the abbreviated one");
        await Assert.That(FetchedVersions(handler)).IsEquivalentTo(["3.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalVersionUnreadableInTheFullPackument_FetchesItsOwnDocument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0", license: "MIT"))
            .AddFullPackument("lodash", """{"name":"lodash","time":{},"versions":{"2.0.0":"broken"}}""");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(NpmVersionMetadataBag.License(Bag(result.Single(v => v.Version == "2.0.0")))).IsEqualTo("MIT");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalAnOldVersionInALegacyShape_DoesNotCostTheDates()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        const string fullJson = """
            {"name":"lodash","time":{"1.0.0":"2012-01-01T00:00:00.000Z","2.0.0":"2021-02-03T00:00:00.000Z"},
             "versions":{
               "1.0.0":{"name":"lodash","version":"1.0.0","license":{"type":"MIT"},"engines":["node >= 0.4"]},
               "2.0.0":{"name":"lodash","version":"2.0.0"}}}
            """;
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddFullPackument("lodash", fullJson);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "2.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2021, 2, 3, 0, 0, 0, DateTimeKind.Utc)).Because("old versions carry shapes the version document model does not read, and the dates must not depend on them");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalAwaitedDocumentMissing_TheThinCandidateKeepsItsDate()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddFullPackument("lodash", """{"name":"lodash","time":{"1.0.0":"2020-01-01T00:00:00.000Z"},"versions":{}}""");
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "1.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Because("a thin candidate keeps its own date, so whoever records it need not fall back to the scan's time");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalANonStringTimeEntry_DoesNotCostTheDates()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        const string fullJson = """
            {"name":"lodash","time":{"2.0.0":"2021-02-03T00:00:00.000Z",
             "unpublished":{"time":"2022-01-01T00:00:00.000Z","versions":["3.0.0"]}}}
            """;
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddFullPackument("lodash", fullJson);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "2.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2021, 2, 3, 0, 0, 0, DateTimeKind.Utc)).Because("an unpublished package's time map holds an 'unpublished' object beside the dates");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalNothingNewAndNothingAwaited_DoesNotRequestTheFullPackument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddFullPackument("lodash", MakePackumentJson(("2.0.0", "2021-01-01T00:00:00.000Z", null, null)));
        var detector = CreateDetector(handler);

        await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None);

        await Assert.That(FullPackumentRequests(handler)).IsEqualTo(0).Because("this is the usual repeat scan, and some full packuments are tens of MB");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalFullPackumentRefusedAtItsCap_ReturnsTheNewVersionsUndatedWithOneWarning()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "3.0.0", versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"))
            .RefuseFullPackument("lodash");
        var logger = new CapturingLogger<NpmVersionDetector>();
        var detector = CreateDetector(handler, logger);

        var detection = await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None);

        var newVersions = detection.Versions.Where(v => !v.IsRestatementCandidate).ToList();
        await Assert.That(newVersions.Select(v => v.Version)).IsEquivalentTo(["2.0.0", "3.0.0"]).Because("a missing date never costs a version");
        await Assert.That(newVersions.All(v => v.ReleasedAt is null)).IsTrue();
        await Assert.That(NpmVersionMetadataBag.IsComplete(Bag(newVersions[0]))).IsTrue();
        await Assert.That(logger.Warnings.Count()).IsEqualTo(1);
        await Assert.That(logger.Warnings.Single()).Contains("lodash");
    }

    [Test]
    public async Task DetectVersionsAsync_CancelledDuringTheFullPackument_StopsTheScanWithoutAWarning()
    {
        using var cts = new CancellationTokenSource();
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .CancelDuringFullPackument("lodash", cts);
        var logger = new CapturingLogger<NpmVersionDetector>();
        var detector = CreateDetector(handler, logger);

        await Assert.That(async () => await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), cts.Token))
            .Throws<OperationCanceledException>().Because("only a failure costs the dates; the caller's cancellation stops the scan and warns of nothing");
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task DetectVersionsAsync_IncrementalFullPackumentFails_ReturnsTheNewVersionsUndatedWithOneWarning(
        HttpStatusCode status)
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .FailFullPackument("lodash", status);
        var logger = new CapturingLogger<NpmVersionDetector>();
        var detector = CreateDetector(handler, logger);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => !v.IsRestatementCandidate).Version).IsEqualTo("2.0.0").Because("mirrors and private registries may answer the full packument with nothing usable");
        await Assert.That(result.All(v => v.ReleasedAt is null)).IsTrue();
        await Assert.That(logger.Warnings.Count()).IsEqualTo(1);
    }

    [Test]
    public async Task DetectVersionsAsync_FullPackumentsFailForTwoPackages_WarnTheSameWords()
    {
        var handler = new FakeNpmHttpHandler();
        foreach (var package in new[] { "lodash", "react" })
        {
            handler
                .AddResponse(package, MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]), acceptContains: "vnd.npm.install-v1+json")
                .AddResponse($"{package}/2.0.0", MakeVersionDocumentJson("2.0.0"))
                .FailFullPackument(package, HttpStatusCode.Forbidden);
        }

        var logger = new CapturingLogger<NpmVersionDetector>();
        var detector = CreateDetector(handler, logger);

        await detector.DetectVersionsAsync(MakeSource("lodash"), MakeContext("1.0.0"), CancellationToken.None);
        await detector.DetectVersionsAsync(MakeSource("react"), MakeContext("1.0.0"), CancellationToken.None);

        await Assert.That(logger.Warnings.Distinct().Count()).IsEqualTo(1)
            .Because("an unreachable registry is one fact about one source, and the run log shows a warning it has seen once");
        await Assert.That(logger.Infos.Count(i => i.Contains("packument for 'react'"))).IsEqualTo(1).Because("the log still says which package lost its dates");
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalFullPackumentWithoutATimeMap_ReturnsTheNewVersionsUndatedWithOneWarning()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddFullPackument("lodash", """{"name":"lodash","versions":{}}""");
        var logger = new CapturingLogger<NpmVersionDetector>();
        var detector = CreateDetector(handler, logger);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "2.0.0").ReleasedAt).IsNull();
        await Assert.That(logger.Warnings.Count()).IsEqualTo(1);
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalAVersionMissingOrMisdatedInTheTimeMap_IsUndatedAndTheOthersKeepTheirs()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "4.0.0", versions: ["1.0.0", "2.0.0", "3.0.0", "4.0.0"]);
        const string fullJson = """
            {"name":"lodash","time":{"2.0.0":"2021-02-03T00:00:00.000Z","3.0.0":"not a date"}}
            """;
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"))
            .AddResponse("lodash/4.0.0", MakeVersionDocumentJson("4.0.0"))
            .AddFullPackument("lodash", fullJson);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "2.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2021, 2, 3, 0, 0, 0, DateTimeKind.Utc));
        await Assert.That(result.Single(v => v.Version == "3.0.0").ReleasedAt).IsNull();
        await Assert.That(result.Single(v => v.Version == "4.0.0").ReleasedAt).IsNull();
    }

    [Test]
    public async Task DetectVersionsAsync_IncrementalScopedPackage_TakesItsDatesFromTheFullPackument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(latest: "2.0.0", versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("@angular%2Fcore", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("@angular%2Fcore/2.0.0", MakeVersionDocumentJson("2.0.0"))
            .AddFullPackument("@angular/core", MakePackumentJson(("2.0.0", "2021-02-03T00:00:00.000Z", null, null)));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource("@angular/core"), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "2.0.0").ReleasedAt)
            .IsEqualTo(new DateTime(2021, 2, 3, 0, 0, 0, DateTimeKind.Utc));
    }
}
